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

const errors = [];
try {
    // 1. Clean mode (NO ?debug=1): verify zero diagnostics visible.
    const ctxClean = await browser.newContext({ viewport: { width: 1280, height: 720 } });
    const pClean = await ctxClean.newPage();
    pClean.on("pageerror", (e) => errors.push(`clean pageerror: ${e.message}`));
    pClean.on("console", (m) => { if (m.type() === "error") errors.push(`clean console.error: ${m.text()}`); });
    await pClean.goto(baseUrl, { waitUntil: "domcontentloaded" });
    await pClean.waitForSelector("#hunt-stage canvas", { timeout: 30000 });
    await pClean.waitForTimeout(1200);
    const debugInClean = await pClean.locator("#hunt-debug").count();
    if (debugInClean !== 0) throw new Error(`Expected no #hunt-debug without ?debug=1, found ${debugInClean}`);
    await takeShot(pClean, path.join(outDir, "hunt_clean.png"));
    await ctxClean.close();

    // 2. Debug mode (?debug=1): drag to aim lantern beam across furniture and capture metrics.
    const ctxDbg = await browser.newContext({ viewport: { width: 1280, height: 720 } });
    const pDbg = await ctxDbg.newPage();
    pDbg.on("pageerror", (e) => errors.push(`debug pageerror: ${e.message}`));
    pDbg.on("console", (m) => { if (m.type() === "error") errors.push(`debug console.error: ${m.text()}`); });
    await pDbg.goto(`${baseUrl}?debug=1`, { waitUntil: "domcontentloaded" });
    await pDbg.waitForSelector("#hunt-debug", { timeout: 30000 });
    await pDbg.waitForTimeout(800);

    // Drag beam up-right and then across center bookcase to generate real touch->frame samples.
    await pDbg.mouse.move(760, 440);
    await pDbg.mouse.down();
    for (let i = 0; i < 8; i++) {
        await pDbg.mouse.move(760 + i * 24, 440 - i * 10);
        await pDbg.waitForTimeout(60);
    }
    await pDbg.mouse.up();
    await pDbg.waitForTimeout(1200);

    const stats = await pDbg.evaluate(() => window.__huntStats);
    const debugText = await pDbg.locator("#hunt-debug").textContent();
    await takeShot(pDbg, path.join(outDir, "hunt_debug.png"));
    await ctxDbg.close();

    if (!stats || stats.byteLength <= 52 || stats.visVerts < 6 || stats.samples < 3) {
        throw new Error(`Invalid hunt stats: ${JSON.stringify(stats)}`);
    }
    if (errors.length > 0) throw new Error(`Browser errors:\n${errors.join("\n")}`);

    console.log("HUNT SMOKE PASSED");
    console.log(debugText);
    console.log("STATS_JSON=" + JSON.stringify(stats));
} finally {
    await browser.close();
    server.close();
}
