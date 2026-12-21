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
const startSnap = await page.evaluate(() => window.LanternPolyGL.getSnapshot());
await page.screenshot({ path: join(shotDir, 'p01_poly_blocked_beam.png') });

// Verify intact wall blocks the Mirror Beam initially
if (!startSnap.beam?.blocked || startSnap.blobCount !== 2) {
    console.error('POLY P2 START ASSERTION FAILED:', { beam: startSnap.beam, blobCount: startSnap.blobCount });
    process.exit(1);
}

// Carve ectoplasm + shatter glass + cast Salt-Light Seal around Dustwick!
await page.evaluate(() => { window.LanternPolyGL.demoCut(); window.LanternPolyGL.castSeal(); });
await page.waitForTimeout(600);
const beamSnap = await page.evaluate(() => window.LanternPolyGL.getSnapshot());
await page.screenshot({ path: join(shotDir, 'p02_poly_carved_beam_seal.png') });

// Merge 2 soft blobs -> 1 via Clipper2.Union, show wireframe triangle proof!
await page.evaluate(() => { window.LanternPolyGL.toggleBlobs(); window.LanternPolyGL.toggleWire(); });
await page.waitForTimeout(350);
const mergedSnap = await page.evaluate(() => window.LanternPolyGL.getSnapshot());
await page.screenshot({ path: join(shotDir, 'p03_poly_merged_blob_wire.png') });
const wideTris = [];
for (let i = 0; i < mergedSnap.verts.length; i += 18) {
    const xs = [mergedSnap.verts[i], mergedSnap.verts[i+6], mergedSnap.verts[i+12]];
    const span = Math.max(...xs) - Math.min(...xs);
    const mat = Math.round(mergedSnap.verts[i+4]);
    if (span > 8 && mat !== 0) wideTris.push({ mat, span: +span.toFixed(2), xs: xs.map(x => +x.toFixed(2)) });
}
if (wideTris.length) console.log('WIDE NON-STONE TRIS:', wideTris);

// Split merged blob -> 2 via Clipper2.Difference
await page.evaluate(() => window.LanternPolyGL.toggleBlobs());
await page.waitForTimeout(250);
const splitSnap = await page.evaluate(() => window.LanternPolyGL.getSnapshot());

// Run in-browser S1 non-AOT benchmark canary
await page.evaluate(() => window.LanternPolyGL.benchS1());
await page.waitForTimeout(400);
const benchTxt = await page.locator('#or-bench').textContent();

await browser.close();
server.close();

if (problems.length) { console.error('POLY SMOKE FAILED:\n' + problems.join('\n')); process.exit(1); }
const o = splitSnap.oracle;
if (!o.cutsOk || o.cuts < 1 || !o.shatterOk || o.shards < 12 || o.flipped !== 0 || !o.finite) {
    console.error('POLY ORACLE FAILED:', o); process.exit(1);
}
if (beamSnap.beam?.blocked || !beamSnap.beam?.hitMirror || beamSnap.sealsCast < 1) {
    console.error('POLY P2 BEAM/SEAL FAILED:', { beam: beamSnap.beam, sealsCast: beamSnap.sealsCast }); process.exit(1);
}
if (mergedSnap.blobCount !== 1 || splitSnap.blobCount !== 2) {
    console.error('POLY P2 BLOB MERGE/SPLIT FAILED:', { merged: mergedSnap.blobCount, split: splitSnap.blobCount }); process.exit(1);
}
console.log(`POLY P2 SMOKE PASSED: tris=${splitSnap.triCount}, cuts=${o.cuts} (ΔA=${o.cutErr}), shards=${o.shards} (ΔA=${o.shatterErr}), beamSegs=${beamSnap.beam.segs.length} (hitMirror=${beamSnap.beam.hitMirror}, hitBoss=${beamSnap.beam.hitBoss}), seals=${beamSnap.sealsCast}, blobs=${startSnap.blobCount}->${mergedSnap.blobCount}->${splitSnap.blobCount}, flipped=${o.flipped}, blobDrift=${o.blobDrift}%, finite=${o.finite}, bench="${benchTxt}"`);
