// Headless Playwright smoke test for LanternLane.Platformer.Web (grey-box vertical slice).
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
await page.waitForTimeout(400);

const startSnap = await page.evaluate(() => window.LanternPlatformer.getSnapshot());
await page.screenshot({ path: join(shotDir, '01_greybox_start.png') });

// Trigger keyboard movement + jump + lantern pulse
await page.keyboard.down('KeyD');
await page.waitForTimeout(550);
await page.keyboard.press('Space');
await page.keyboard.press('KeyE');
await page.waitForTimeout(350);
await page.keyboard.up('KeyD');
const movedSnap = await page.evaluate(() => window.LanternPlatformer.getSnapshot());

// Trigger carve + shatter demo button and capture screenshot
await page.getByRole('button', { name: 'Carve + Shatter' }).click();
await page.waitForTimeout(900);
const actionSnap = await page.evaluate(() => window.LanternPlatformer.getSnapshot());
await page.screenshot({ path: join(shotDir, '02_carve_and_shatter.png') });

await browser.close();
server.close();

if (problems.length) {
    console.error('PLATFORMER SMOKE FAILED:\n' + problems.join('\n'));
    process.exit(1);
}
if (!(movedSnap.hero.x > startSnap.hero.x + 0.5)) {
    console.error('Hero did not move right:', startSnap.hero.x, '->', movedSnap.hero.x);
    process.exit(1);
}
if (!actionSnap.checks.carveOk || actionSnap.checks.carves < 1) {
    console.error('Carve check failed:', actionSnap.checks);
    process.exit(1);
}
if (!actionSnap.checks.shatterOk || !actionSnap.checks.shattered || actionSnap.checks.shardCount < 12) {
    console.error('Shatter check failed:', actionSnap.checks);
    process.exit(1);
}
if (!actionSnap.checks.bpOk) {
    console.error('Broadphase check failed:', actionSnap.checks);
    process.exit(1);
}
console.log(`PLATFORMER SMOKE PASSED: heroX=${startSnap.hero.x}->${movedSnap.hero.x}, carves=${actionSnap.checks.carves} (${actionSnap.checks.carveDelta}), shards=${actionSnap.checks.shardCount} (${actionSnap.checks.shatterDelta}), bpChecks=${actionSnap.checks.bpChecks}, hash=${actionSnap.checks.hash}`);
