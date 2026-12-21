// Headless Playwright smoke test for Variant 2 (LanternLane.Poly.Web — WebGL2 polygonal platformer).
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
await page.waitForTimeout(800);
await page.screenshot({ path: join(shotDir, 'p01_poly_start.png') });

// Cut ectoplasm + shatter glass + show wireframe triangle proof!
await page.evaluate(() => window.LanternPolyGL.demoCut());
await page.waitForTimeout(700);
const cutSnap = await page.evaluate(() => window.LanternPolyGL.getSnapshot());
await page.screenshot({ path: join(shotDir, 'p02_poly_cut_shatter.png') });

await page.evaluate(() => window.LanternPolyGL.toggleWire());
await page.waitForTimeout(300);
await page.screenshot({ path: join(shotDir, 'p03_poly_wireframe.png') });

// Run in-browser S1 non-AOT benchmark canary
await page.evaluate(() => window.LanternPolyGL.benchS1());
await page.waitForTimeout(400);
const benchTxt = await page.locator('#or-bench').textContent();

await browser.close();
server.close();

if (problems.length) { console.error('POLY SMOKE FAILED:\n' + problems.join('\n')); process.exit(1); }
const o = cutSnap.oracle;
if (!o.cutsOk || o.cuts < 1 || !o.shatterOk || o.shards < 12 || o.flipped !== 0 || !o.finite) {
    console.error('POLY ORACLE FAILED:', o); process.exit(1);
}
console.log(`POLY SMOKE PASSED: tris=${cutSnap.triCount}, cuts=${o.cuts} (ΔA=${o.cutErr}), shards=${o.shards} (ΔA=${o.shatterErr}), flipped=${o.flipped}, blobDrift=${o.blobDrift}%, finite=${o.finite}, bench="${benchTxt}"`);
