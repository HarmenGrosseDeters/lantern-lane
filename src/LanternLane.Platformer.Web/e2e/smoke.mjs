// Headless Playwright smoke test for LanternLane.Platformer.Web (Complete 7-boss scrolling co-op edition).
import { createServer } from 'node:http';
import { readFile, mkdir } from 'node:fs/promises';
import { extname, join, normalize } from 'node:path';
import { createRequire } from 'node:module';

const require = createRequire(import.meta.url);
const { chromium } = require('playwright');

const [root, shotDir] = process.argv.slice(2);
if (!root || !shotDir) {
    console.error('usage: node smoke.mjs <publish/wwwroot> <screenshot dir>');
    process.exit(2);
}

const types = {
    '.html': 'text/html',
    '.js': 'text/javascript',
    '.css': 'text/css',
    '.json': 'application/json',
    '.wasm': 'application/wasm',
    '.dll': 'application/octet-stream',
    '.dat': 'application/octet-stream',
    '.pdb': 'application/octet-stream',
    '.webcil': 'application/octet-stream',
    '.svg': 'image/svg+xml',
    '.png': 'image/png',
    '.jpg': 'image/jpeg'
};

const server = createServer(async (req, res) => {
    const cleanPath = normalize(decodeURIComponent(new URL(req.url, 'http://x').pathname)).replace(/^(\.\.[/\\])+/, '');
    try {
        const file = join(root, (cleanPath.endsWith('/') || cleanPath.endsWith('\\')) ? cleanPath + 'index.html' : cleanPath);
        const body = await readFile(file);
        res.writeHead(200, { 'content-type': types[extname(file)] || 'application/octet-stream' });
        res.end(body);
    } catch {
        res.writeHead(404);
        res.end();
    }
});

await new Promise((resolve, reject) => {
    server.once('error', reject);
    server.listen(0, '127.0.0.1', resolve);
});
const port = server.address().port;
await mkdir(shotDir, { recursive: true });

const browser = await chromium.launch({ args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader'] });
const page = await browser.newPage({ viewport: { width: 1280, height: 720 }, deviceScaleFactor: 1 });
const problems = [];
page.on('console', msg => { if (msg.type() === 'error') problems.push('console: ' + msg.text()); });
page.on('pageerror', err => problems.push('pageerror: ' + err.message));
page.on('requestfailed', req => problems.push('requestfailed: ' + req.url()));

await page.goto(`http://127.0.0.1:${port}/`, { waitUntil: 'networkidle' });
await page.waitForFunction(() => !!window.LanternPlatformer?.getSnapshot?.(), { timeout: 30000 });
await page.waitForTimeout(800);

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

// 1. Dustwick scrolling approach (sloped ramps + wall-jump chimney + BOSS → gate)
const startSnap = await page.evaluate(() => window.LanternPlatformer.getSnapshot());
await page.keyboard.down('KeyD');
await page.waitForTimeout(650);
await page.keyboard.up('KeyD');
const runSnap = await page.evaluate(() => window.LanternPlatformer.getSnapshot());
await takeShot(join(shotDir, '01_dustwick_approach.png'));

// 2. Skip to Dustwick arena + demo carve & shatter
await page.locator('#btn-pf-skip').click();
await page.waitForTimeout(500);
await page.evaluate(() => window.LanternPlatformer.demoCarveAndShatter());
await page.waitForTimeout(900);
const dustSnap = await page.evaluate(() => window.LanternPlatformer.getSnapshot());
await takeShot(join(shotDir, '02_dustwick_arena.png'));

// 3. Frostbell Clock Tower (ConvexHull2 shield + clocktower backdrop)
await page.locator('[data-boss="frostbell"]').click();
await page.waitForTimeout(250);
await page.locator('#btn-pf-skip').click();
await page.waitForTimeout(800);
const frostSnap = await page.evaluate(() => window.LanternPlatformer.getSnapshot());
await takeShot(join(shotDir, '03_frostbell_clocktower.png'));

// 4. Hushmire Conservatory (MarchingQuads shadow-mist + conservatory backdrop)
await page.locator('[data-boss="hushmire"]').click();
await page.waitForTimeout(250);
await page.locator('#btn-pf-skip').click();
await page.waitForTimeout(800);
const hushSnap = await page.evaluate(() => window.LanternPlatformer.getSnapshot());
await takeShot(join(shotDir, '04_hushmire_conservatory.png'));

// 5. Emberwisp Boiler Cellar (valves + boiler backdrop)
await page.locator('[data-boss="emberwisp"]').click();
await page.waitForTimeout(250);
await page.locator('#btn-pf-skip').click();
await page.waitForTimeout(800);
const emberSnap = await page.evaluate(() => window.LanternPlatformer.getSnapshot());
await takeShot(join(shotDir, '05_emberwisp_boiler.png'));

// 6. The Collector Grand Belfry (finale boss combining ALL mechanics + PolygonFont2d sigil)
await page.locator('[data-boss="collector"]').click();
await page.waitForTimeout(250);
await page.locator('#btn-pf-skip').click();
await page.waitForTimeout(900);
const colSnap = await page.evaluate(() => window.LanternPlatformer.getSnapshot());
await takeShot(join(shotDir, '06_collector_belfry.png'));

await browser.close();
server.close();

if (problems.length) {
    console.error('PLATFORMER COMPLETE SMOKE FAILED:\n' + problems.join('\n'));
    process.exit(1);
}
if (!startSnap.scrolling || !startSnap.ramps?.length) {
    console.error('Scrolling approach / ramps missing:', { scrolling: startSnap.scrolling, ramps: startSnap.ramps?.length });
    process.exit(1);
}
if (!dustSnap.checks.carveOk || dustSnap.checks.carves < 1) {
    console.error('Carve check failed:', dustSnap.checks);
    process.exit(1);
}
if (!dustSnap.checks.shatterOk || !dustSnap.checks.shattered || dustSnap.checks.shardCount < 12) {
    console.error('Shatter check failed:', dustSnap.checks);
    process.exit(1);
}
const maxShardX = Math.max(...dustSnap.shards.map(s => s.x));
if (maxShardX < 30.0) {
    console.error('Shards clamped out of scrolling arena! maxShardX=' + maxShardX);
    process.exit(1);
}
if (!dustSnap.checks.bpOk || (dustSnap.checks.sigilVerts || 0) < 8) {
    console.error('Broadphase or PolygonFont2d sigil check failed:', dustSnap.checks);
    process.exit(1);
}
if (frostSnap.checks.hullVerts < 3) {
    console.error('Frostbell ConvexHull2 shield missing:', frostSnap.checks);
    process.exit(1);
}
if (hushSnap.checks.metaballSegs < 4) {
    console.error('Hushmire MarchingQuads contour missing:', hushSnap.checks);
    process.exit(1);
}
if (colSnap.checks.hullVerts < 3 || colSnap.checks.metaballSegs < 4 || (colSnap.checks.sigilVerts || 0) < 8) {
    console.error('Collector finale geometry missing:', colSnap.checks);
    process.exit(1);
}
console.log(
    `PLATFORMER COMPLETE SMOKE PASSED: ` +
    `approach(x=${startSnap.lighter.x}->${runSnap.lighter.x}, ramps=${startSnap.ramps.length}), ` +
    `dustwick(carves=${dustSnap.checks.carves}, shards=${dustSnap.checks.shardCount}, bpOk=${dustSnap.checks.bpOk}, sigil=${dustSnap.checks.sigilVerts}), ` +
    `frostbell(hull=${frostSnap.checks.hullVerts}), ` +
    `hushmire(mq=${hushSnap.checks.metaballSegs}), ` +
    `emberwisp(valves=${emberSnap.valves?.length || 0}), ` +
    `collector(hull=${colSnap.checks.hullVerts}, mq=${colSnap.checks.metaballSegs}, sigil=${colSnap.checks.sigilVerts})`
);
