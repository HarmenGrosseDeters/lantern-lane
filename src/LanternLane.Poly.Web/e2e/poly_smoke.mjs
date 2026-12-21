// Headless Playwright smoke test for Variant 2 Phase 3 All-In (all 3 Acts, MVC cage, VisibilityLight2d, double-bounce laser, mist subtraction, freehand Salt Seal).
import { createServer } from 'node:http';
import { readFile, mkdir } from 'node:fs/promises';
import { extname, join, normalize } from 'node:path';
import { createRequire } from 'node:module';

const require = createRequire(import.meta.url);
const { chromium } = require('playwright');

const [root, shotDir] = process.argv.slice(2);
if (!root || !shotDir) { console.error('usage: node poly_smoke.mjs <wwwroot> <shotDir>'); process.exit(2); }

const types = {
    '.html': 'text/html', '.js': 'text/javascript', '.css': 'text/css', '.json': 'application/json',
    '.wasm': 'application/wasm', '.dll': 'application/octet-stream', '.dat': 'application/octet-stream',
    '.webcil': 'application/octet-stream', '.png': 'image/png', '.jpg': 'image/jpeg'
};
const server = createServer(async (req, res) => {
    const clean = normalize(decodeURIComponent(new URL(req.url, 'http://x').pathname)).replace(/^(\.\.[/\\])+/, '');
    try {
        const file = join(root, (clean.endsWith('/') || clean.endsWith('\\')) ? clean + 'index.html' : clean);
        const body = await readFile(file);
        res.writeHead(200, { 'content-type': types[extname(file)] || 'application/octet-stream' });
        res.end(body);
    } catch { res.writeHead(404); res.end(); }
});
await new Promise((r, j) => { server.once('error', j); server.listen(0, '127.0.0.1', r); });
const port = server.address().port;
await mkdir(shotDir, { recursive: true });

const browser = await chromium.launch({ args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader'] });
const page = await browser.newPage({ viewport: { width: 1280, height: 720 }, deviceScaleFactor: 1 });
const problems = [];
page.on('console', m => { if (m.type() === 'error') problems.push('console: ' + m.text()); });
page.on('pageerror', e => problems.push('pageerror: ' + e.message));
page.on('requestfailed', r => problems.push('requestfailed: ' + r.url()));

await page.goto(`http://127.0.0.1:${port}/`, { waitUntil: 'networkidle' });
await page.waitForFunction(() => !!window.LanternPolyGL?.getSnapshot?.(), { timeout: 30000 });
await page.waitForTimeout(700);

const takeShot = async (filepath) => {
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
        await page.screenshot({ path: filepath, animations: 'disabled', timeout: 60000 });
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

// --- Act I: Dustwick (Carve + Shatter + Salt Seal + Blob Union + MVC Cage Wireframe) ---
const a1Start = await page.evaluate(() => window.LanternPolyGL.getSnapshot());
await page.evaluate(() => { window.LanternPolyGL.demoCut(); window.LanternPolyGL.castSeal(); window.LanternPolyGL.toggleBlobs(); window.LanternPolyGL.toggleWire(); });
await page.waitForTimeout(550);
const a1 = await page.evaluate(() => window.LanternPolyGL.getSnapshot());
await takeShot(join(shotDir, 'p01_act1_dustwick_light_cage.png'));
await page.evaluate(() => window.LanternPolyGL.toggleBlobs());
await page.waitForTimeout(220);
const a1Split = await page.evaluate(() => window.LanternPolyGL.getSnapshot());

// --- Act II: Hushmire (Double-mirror Z-shaped laser + Clipper2 Mist subtraction!) ---
await page.evaluate(() => { window.LanternPolyGL.toggleWire(); window.LanternPolyGL.loadAct(1); });
await page.waitForTimeout(650);
await page.evaluate(() => { window.LanternPolyGL.demoCut(); });
await page.waitForTimeout(550);
const a2 = await page.evaluate(() => window.LanternPolyGL.getSnapshot());
await takeShot(join(shotDir, 'p02_act2_hushmire_double_bounce_mist.png'));

// --- Act III: Frostbell (Freehand hand-drawn Salt Seal around boss + Belfry stained-glass shatter!) ---
await page.evaluate(() => { window.LanternPolyGL.loadAct(2); });
await page.waitForTimeout(600);
await page.evaluate(() => {
    window.LanternPolyGL.demoCut();
    const snap = window.LanternPolyGL.getSnapshot();
    // Estimate Frostbell center from MVC cage average
    const cx = snap.cage.reduce((s, p) => s + p[0], 0) / snap.cage.length;
    const cy = snap.cage.reduce((s, p) => s + p[1], 0) / snap.cage.length;
    const pts = [];
    for (let i = 0; i < 10; i++) {
        const ang = (Math.PI * 2 * i) / 10;
        const r = 2.2 + (i % 2 === 0 ? 0.2 : -0.15);
        pts.push(cx + Math.cos(ang) * r, cy + Math.sin(ang) * r);
    }
    return window.LanternPolyGL.drawSealWorld(pts);
});
await page.waitForTimeout(500);
const a3 = await page.evaluate(() => window.LanternPolyGL.getSnapshot());
await takeShot(join(shotDir, 'p03_act3_frostbell_freehand_seal.png'));

// Quick S1 non-AOT benchmark canary
await page.evaluate(() => window.LanternPolyGL.benchS1());
await page.waitForTimeout(350);
const benchTxt = await page.locator('#or-bench').textContent();

await browser.close();
server.close();

if (problems.length) { console.error('POLY P3 SMOKE FAILED:\n' + problems.join('\n')); process.exit(1); }
const checks = [
    ['Act I blocked start', a1Start.beam?.blocked === true],
    ['Act I blobs 2->1->2', a1Start.blobCount === 2 && a1.blobCount === 1 && a1Split.blobCount === 2],
    ['Act I zero flips', a1.oracle.flipped === 0 && a1.oracle.finite],
    ['Act II double bounce', a2.beam.bounces === 2 && !a2.beam.blocked && a2.beam.segs.length >= 3],
    ['Act II mist carved', a2.oracle.mistPct > 10 && a2.oracle.mistPct < 99],
    ['Act II zero flips', a2.oracle.flipped === 0 && a2.oracle.finite],
    ['Act III freehand seal', a3.sealsCast >= 1 && a3.oracle.sealCells >= 1 && a3.bossHp < a3.maxBossHp],
    ['Act III zero flips', a3.oracle.flipped === 0 && a3.oracle.finite && a3.oracle.cutsOk && a3.oracle.shatterOk],
    ['MVC cage affine canary', parseFloat(a1.oracle.mvcErr) < 1e-11]
];
const failed = checks.filter(([, ok]) => !ok);
if (failed.length) { console.error('POLY P3 CHECKS FAILED:', failed.map(([n]) => n), { a1: a1.oracle, a2: a2.oracle, a3: a3.oracle }); process.exit(1); }

console.log(`POLY P3 ALL-IN SMOKE PASSED: ActI(tris=${a1.triCount}, mvcErr=${a1.oracle.mvcErr}, blobs=2->1->2, cuts=${a1.oracle.cuts}), ActII(bounces=${a2.beam.bounces}, segs=${a2.beam.segs.length}, mist=${a2.oracle.mistPct}%), ActIII(freehandSeals=${a3.sealsCast}, cells=${a3.oracle.sealCells}, shards=${a3.oracle.shards}, hp=${a3.bossHp}/${a3.maxBossHp}), flipped=0, bench="${benchTxt}"`);
