import http from "node:http";
import fs from "node:fs";
import path from "node:path";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const { chromium } = require("playwright");

const wwwroot = path.resolve(process.argv[2] || "out-hunt/wwwroot");
const outDir = path.resolve(process.argv[3] || "screenshots/hunt");
fs.mkdirSync(outDir, { recursive: true });

const mime = {
    ".html": "text/html; charset=utf-8",
    ".js": "text/javascript; charset=utf-8",
    ".mjs": "text/javascript; charset=utf-8",
    ".css": "text/css; charset=utf-8",
    ".wasm": "application/wasm",
    ".webcil": "application/octet-stream",
    ".json": "application/json",
    ".jpg": "image/jpeg",
    ".png": "image/png",
    ".dat": "application/octet-stream",
    ".dll": "application/octet-stream",
    ".pdb": "application/octet-stream",
    ".blat": "application/octet-stream"
};

const server = http.createServer((req, res) => {
    const urlPath = (req.url || "/").split("?")[0];
    let filePath = path.join(wwwroot, urlPath === "/" ? "index.html" : urlPath);
    if (!fs.existsSync(filePath) || fs.statSync(filePath).isDirectory()) {
        filePath = path.join(wwwroot, "index.html");
    }
    const ext = path.extname(filePath).toLowerCase();
    res.writeHead(200, { "Content-Type": mime[ext] || "application/octet-stream" });
    fs.createReadStream(filePath).pipe(res);
});

await new Promise((r) => server.listen(0, "127.0.0.1", r));
const port = server.address().port;
const baseUrl = `http://127.0.0.1:${port}/`;

const browser = await chromium.launch({
    args: ["--use-gl=angle", "--use-angle=swiftshader", "--enable-unsafe-swiftshader", "--ignore-gpu-blocklist"]
});

const takeShot = async (page, filepath) => {
    await page.evaluate(() => {
        if (window.__smokeOrigRaf) return;
        window.__smokeOrigRaf = window.requestAnimationFrame.bind(window);
        window.__smokeOrigCaf = window.cancelAnimationFrame.bind(window);
        const queued = new Map();
        let nextId = 1;
        window.__smokeRafQueue = queued;
        window.requestAnimationFrame = (cb) => {
            const id = nextId++;
            queued.set(id, cb);
            return -id;
        };
        window.cancelAnimationFrame = (id) => {
            if (id < 0) queued.delete(-id);
            else window.__smokeOrigCaf(id);
        };
    });
    await page.waitForTimeout(80);
    try {
        await page.screenshot({ path: filepath, animations: "disabled", timeout: 60000 });
    } finally {
        await page.evaluate(() => {
            const origRaf = window.__smokeOrigRaf;
            const origCaf = window.__smokeOrigCaf;
            const queued = window.__smokeRafQueue;
            if (!origRaf) return;
            window.requestAnimationFrame = origRaf;
            window.cancelAnimationFrame = origCaf;
            window.__smokeOrigRaf = null;
            window.__smokeOrigCaf = null;
            window.__smokeRafQueue = null;
            for (const cb of queued.values()) origRaf(cb);
        });
    }
};

function assertInside(name, pt, w, h, maxY) {
    if (!(pt.x >= 0 && pt.x <= w && pt.y >= 0 && pt.y <= maxY)) {
        throw new Error(`${name} out of visible bounds at ${JSON.stringify(pt)} for ${w}x${h} (maxY=${maxY})`);
    }
}

const errors = [];
try {
    // 1. Picture test at Desktop (1280x720), iPad Landscape (1024x768), iPad Portrait (768x1024) — NO diagnostics!
    const sizes = [
        { name: "desktop", w: 1280, h: 720, hasTouch: false, file: "hunt_desktop.png" },
        { name: "ipad_land", w: 1024, h: 768, hasTouch: true, file: "hunt_ipad_land.png" },
        { name: "ipad_port", w: 768, h: 1024, hasTouch: true, file: "hunt_ipad_port.png" }
    ];

    for (const s of sizes) {
        const ctx = await browser.newContext({ viewport: { width: s.w, height: s.h }, hasTouch: s.hasTouch });
        const page = await ctx.newPage();
        page.on("pageerror", (e) => errors.push(`${s.name} pageerror: ${e.message}`));
        page.on("console", (m) => { if (m.type() === "error") errors.push(`${s.name} console.error: ${m.text()}`); });

        await page.goto(`${baseUrl}?seed=3`, { waitUntil: "domcontentloaded" });
        await page.waitForSelector("#hunt-stage canvas", { timeout: 30000 });
        await page.waitForFunction(() => !!window.__huntTest?.getState?.(), { timeout: 30000 });
        await page.waitForTimeout(600);

        const dbgCount = await page.locator("#hunt-debug").count();
        if (dbgCount !== 0) throw new Error(`[${s.name}] Expected zero diagnostics without ?debug=1, got ${dbgCount}`);

        const check = await page.evaluate(() => {
            const st = window.__huntTest.getState();
            const sheet = st.sheets[st.hiddenSheetId];
            return {
                lighter: window.__huntTest.worldToClient(st.lighter.x, st.lighter.y + 0.6),
                tinkerer: window.__huntTest.worldToClient(st.tinkerer.x, st.tinkerer.y + 0.6),
                sheet: window.__huntTest.worldToClient(sheet.x + sheet.w * 0.5, sheet.y + sheet.h * 0.5),
                touchUiShown: st.viewport.touchUiShown,
                sheetsLen: st.sheets.length,
                lampsLen: st.lamps.length
            };
        });

        const maxY = check.touchUiShown ? s.h - 120 : s.h;
        assertInside(`${s.name}.lighter`, check.lighter, s.w, s.h, maxY);
        assertInside(`${s.name}.tinkerer`, check.tinkerer, s.w, s.h, maxY);
        assertInside(`${s.name}.ghostSheet`, check.sheet, s.w, s.h, maxY);
        if (check.sheetsLen !== 5 || check.lampsLen !== 3) {
            throw new Error(`[${s.name}] Expected 5 sheets and 3 lamps, got ${check.sheetsLen}/${check.lampsLen}`);
        }

        await takeShot(page, path.join(outDir, s.file));
        console.log(`PICTURE TEST OK [${s.name}]: L=(${check.lighter.x.toFixed(0)},${check.lighter.y.toFixed(0)}) T=(${check.tinkerer.x.toFixed(0)},${check.tinkerer.y.toFixed(0)}) Sheet=(${check.sheet.x.toFixed(0)},${check.sheet.y.toFixed(0)})`);
        await ctx.close();
    }

    // 2. Debug mode (?debug=1): verify required labels & live stats.
    const ctxDbg = await browser.newContext({ viewport: { width: 1280, height: 720 } });
    const pDbg = await ctxDbg.newPage();
    pDbg.on("pageerror", (e) => errors.push(`debug pageerror: ${e.message}`));
    pDbg.on("console", (m) => { if (m.type() === "error") errors.push(`debug console.error: ${m.text()}`); });
    await pDbg.goto(`${baseUrl}?debug=1&seed=3`, { waitUntil: "domcontentloaded" });
    await pDbg.waitForSelector("#hunt-debug", { timeout: 30000 });
    await pDbg.waitForTimeout(700);

    await pDbg.mouse.move(640, 360);
    await pDbg.mouse.down();
    await pDbg.mouse.move(760, 300);
    await pDbg.waitForTimeout(120);
    await pDbg.mouse.up();
    await pDbg.waitForTimeout(700);

    const debugText = await pDbg.locator("#hunt-debug").textContent();
    const stats = await pDbg.evaluate(() => window.__huntStats);
    if (!debugText?.includes("touch to draw call") || !debugText.includes("Pauses >1s") || !debugText.includes("Frames >50ms")) {
        throw new Error(`Debug overlay missing required Step 1 labels:\n${debugText}`);
    }
    if (!stats || stats.byteLength < 96 || stats.samples < 2) {
        throw new Error(`Invalid hunt stats: ${JSON.stringify(stats)}`);
    }
    await takeShot(pDbg, path.join(outDir, "hunt_debug.png"));
    await ctxDbg.close();

    if (errors.length > 0) throw new Error(`Browser errors:\n${errors.join("\n")}`);
    console.log("HUNT STEP 1 SMOKE + PICTURE TEST PASSED");
    console.log(debugText);
} finally {
    await browser.close();
    server.close();
}
