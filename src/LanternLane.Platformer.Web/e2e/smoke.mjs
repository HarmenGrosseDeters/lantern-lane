// Headless Playwright smoke test for LanternLane.Platformer.Web (Full 6-boss co-op edition).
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

// 1. Dustwick courtyard (both heroes + chandeliers + moonlit rooftops!)
const startSnap = await page.evaluate(() => window.LanternPlatformer.getSnapshot());
await page.screenshot({ path: join(shotDir, '01_dustwick_courtyard.png') });

// Move Lighter right + demo carve + shatter
await page.keyboard.down('KeyD');
await page.waitForTimeout(450);
await page.keyboard.up('KeyD');
await page.evaluate(() => window.LanternPlatformer.demoCarveAndShatter());
await page.waitForTimeout(900);
const dustSnap = await page.evaluate(() => window.LanternPlatformer.getSnapshot());
await page.screenshot({ path: join(shotDir, '02_dustwick_carve_shatter.png') });

// 2. Frostbell Clock Tower (frozen brass bells + ConvexHull2 shield!)
await page.locator('[data-boss="frostbell"]').click();
await page.waitForTimeout(900);
const frostSnap = await page.evaluate(() => window.LanternPlatformer.getSnapshot());
await page.screenshot({ path: join(shotDir, '03_frostbell_tower.png') });

// 3. Hushmire Conservatory (MarchingQuads shadow-mist contours!)
await page.locator('[data-boss="hushmire"]').click();
await page.waitForTimeout(900);
const hushSnap = await page.evaluate(() => window.LanternPlatformer.getSnapshot());
await page.screenshot({ path: join(shotDir, '04_hushmire_conservatory.png') });

// 4. Inkwell Tower Library (moving spellbook platforms + MarchingQuads ink!)
await page.locator('[data-boss="inkwell"]').click();
await page.waitForTimeout(900);
const inkSnap = await page.evaluate(() => window.LanternPlatformer.getSnapshot());
await page.screenshot({ path: join(shotDir, '05_inkwell_library.png') });

await browser.close();
server.close();

if (problems.length) {
    console.error('PLATFORMER FULL SMOKE FAILED:\n' + problems.join('\n'));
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
if (frostSnap.checks.hullVerts < 3) {
    console.error('Frostbell ConvexHull2 shield missing:', frostSnap.checks);
    process.exit(1);
}
if (hushSnap.checks.metaballSegs < 4 || inkSnap.checks.metaballSegs < 4) {
    console.error('MarchingQuads contour missing:', hushSnap.checks, inkSnap.checks);
    process.exit(1);
}
console.log(`PLATFORMER FULL SMOKE PASSED: dustwick(carves=${dustSnap.checks.carves}, shards=${dustSnap.checks.shardCount}), frostbell(hull=${frostSnap.checks.hullVerts}), hushmire(mq=${hushSnap.checks.metaballSegs}), inkwell(mq=${inkSnap.checks.metaballSegs}), bpOk=${dustSnap.checks.bpOk}, startX=${startSnap.lighter.x}->${dustSnap.lighter.x}`);
