// Headless Playwright smoke, interaction, responsiveness, and frame-time test for LanternLane.Web.
// Mirrors geometry3Sharp/demos/G3Demos/e2e/smoke.mjs (pure Canvas 2D, no external CDN dependencies).
//
//   node src/LanternLane.Web/e2e/smoke.mjs <publish>/wwwroot <screenshot dir>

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
    '.mjs': 'text/javascript',
    '.css': 'text/css',
    '.json': 'application/json',
    '.wasm': 'application/wasm',
    '.dll': 'application/octet-stream',
    '.dat': 'application/octet-stream',
    '.pdb': 'application/octet-stream',
    '.webcil': 'application/octet-stream',
    '.svg': 'image/svg+xml',
    '.jpg': 'image/jpeg',
    '.jpeg': 'image/jpeg',
    '.png': 'image/png'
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
page.on('console', m => {
    if (m.type() === 'error') problems.push('console: ' + m.text());
});
page.on('pageerror', e => problems.push('pageerror: ' + e.message));
page.on('requestfailed', r => problems.push('requestfailed: ' + r.url()));

try {
    await page.goto(`http://127.0.0.1:${port}/`, { waitUntil: 'domcontentloaded' });
    await page.waitForSelector('#game-canvas', { timeout: 60000 });
    await page.waitForTimeout(800);

    // 0. Dismiss first-run Welcome onboarding modal.
    const welcomeBtn = page.getByRole('button', { name: /Los geht's!/i });
    if (await welcomeBtn.isVisible()) {
        await welcomeBtn.click();
        await page.waitForTimeout(250);
    }

    // 1. Exercise real keyboard inputs on Free Play.
    await page.click('#game-canvas');
    await page.keyboard.down('KeyW');
    await page.waitForTimeout(250);
    await page.keyboard.up('KeyW');
    await page.keyboard.press('KeyQ'); // UV toggle
    await page.keyboard.press('Tab');  // NavMesh debug overlay
    await page.waitForTimeout(250);
    await page.keyboard.press('Tab');

    // 2. Measure frame pacing over 90 animation frames during live Canvas 2D + WASM ticks.
    const timing = await page.evaluate(() => new Promise(resolve => {
        const deltas = [];
        let last = performance.now();
        function tick(now) {
            deltas.push(now - last);
            last = now;
            if (deltas.length >= 90) {
                const sorted = deltas.slice(5).sort((a, b) => a - b);
                const median = sorted[Math.floor(sorted.length / 2)];
                const p95 = sorted[Math.floor(sorted.length * 0.95)];
                resolve({ median, p95, samples: sorted.length });
            } else {
                requestAnimationFrame(tick);
            }
        }
        requestAnimationFrame(tick);
    }));
    console.log(`frame timing: median=${timing.median.toFixed(1)}ms p95=${timing.p95.toFixed(1)}ms (${timing.samples} samples)`);

    // Pause rAF loop strictly during screenshot readback so SwiftShader captures a settled frame reliably.
    const takeShot = async (filename) => {
        await page.evaluate(() => window.LanternLaneApp.setPaused?.(true));
        await page.waitForTimeout(80);
        try {
            await page.screenshot({ path: join(shotDir, filename), animations: 'disabled', timeout: 30000 });
        } finally {
            await page.evaluate(() => window.LanternLaneApp.setPaused?.(false));
        }
    };

    // 3. Expand collapsed Szenen demo bar, then click through every showcase preset in German UI.
    await page.locator('.ll-bar-toggle').click();
    await page.waitForTimeout(150);
    const scenes = ['UV & Spiegel', 'EMF & Kälte', 'Kisten & Geheim', 'Spieluhr', 'Gefangen!'];
    for (const label of scenes) {
        await page.getByRole('button', { name: label }).click();
        await page.waitForTimeout(550);
        const toast = (await page.textContent('#hud-toast'))?.trim() || '';
        console.log(`scene [${label}]: toast="${toast}"`);
        const slug = label.toLowerCase().replace(/[^a-z0-9]+/g, '_');
        await takeShot(`scene_${slug}.png`);
    }

    // 3b. Verify HTML Victory Modal is open on Gefangen! and "Neue Jagd!" restarts cleanly.
    const victoryOpen = await page.locator('#victory-modal.open').isVisible();
    console.log(`victory modal visible on Gefangen!: ${victoryOpen}`);
    if (!victoryOpen)
        problems.push('HTML #victory-modal did not open on Gefangen! scene');
    await page.getByRole('button', { name: /Neue Jagd!/i }).click();
    await page.waitForTimeout(450);
    const afterRestart = await page.evaluate(() => window.LanternLaneApp.getDebugState());
    if (afterRestart.runStatus !== 'Playing')
        problems.push(`Neue Jagd! did not reset to Playing (got ${afterRestart.runStatus})`);

    // 3c. Verify NavMesh debug toggle, Difficulty, and split audio toggles live inside Hilfe modal.
    await page.getByRole('button', { name: 'Hilfe', exact: true }).click();
    await page.waitForTimeout(200);
    const navText = (await page.textContent('#hud-nav'))?.trim() || '';
    console.log(`nav inside Hilfe: "${navText}"`);
    if (!navText)
        problems.push('#hud-nav missing inside Hilfe modal');
    for (const sel of ['#btn-diff-cozy', '#btn-diff-det', '#btn-music-mute', '#btn-sfx-mute']) {
        if (!(await page.locator(sel).isVisible()))
            problems.push(`missing expected control ${sel} inside Hilfe modal`);
    }
    await page.getByRole('button', { name: 'Hilfe', exact: true }).click();
    await page.waitForTimeout(200);

    // 4. Verify Spieluhr scenario never auto-wins and Lighter starts free to move (not stuck in wardrobe).
    await page.getByRole('button', { name: 'Spieluhr' }).click();
    await page.waitForTimeout(400);
    const musicStart = await page.evaluate(() => window.LanternLaneApp.getDebugState());
    console.log(`music start: ${JSON.stringify(musicStart)}`);
    if (musicStart.p0Hidden)
        problems.push('Spieluhr spawned Lighter hidden inside wardrobe');
    if (musicStart.trapState === 'Armed')
        problems.push('Spieluhr pre-armed the matching trap on the Music Box');
    await page.waitForTimeout(3500);
    const musicLater = await page.evaluate(() => window.LanternLaneApp.getDebugState());
    console.log(`music after 3.5s idle: ${JSON.stringify(musicLater)}`);
    if (musicLater.runStatus === 'Caught')
        problems.push('Spieluhr auto-won while player did nothing!');

    // 5. Open Field Notebook on EMF & Kälte and verify unique match + 3 clues per ghost card.
    await page.getByRole('button', { name: 'EMF & Kälte' }).click();
    await page.waitForTimeout(450);
    await page.getByRole('button', { name: /Notizbuch/i }).click();
    await page.waitForTimeout(300);
    const uniqueCount = await page.locator('.ll-ghost-card.unique-match').count();
    const cluePillCount = await page.locator('.ll-ghost-card .ll-ghost-clue').count();
    const equipBtnCount = await page.locator('.ll-ghost-card .ll-equip-btn').count();
    console.log(`notebook EMF & Kälte: unique=${uniqueCount} cluePills=${cluePillCount} equipBtns=${equipBtnCount}`);
    if (uniqueCount !== 1)
        problems.push(`expected 1 unique-match ghost in Notebook on EMF & Kälte, got ${uniqueCount}`);
    if (cluePillCount !== 18)
        problems.push(`expected 18 clue pills (6 ghosts x 3) in Notebook, got ${cluePillCount}`);
    if (equipBtnCount !== 6)
        problems.push(`expected 6 equip trap buttons in Notebook, got ${equipBtnCount}`);
    await takeShot('notebook_emf_cold_de.png');
    await page.keyboard.press('KeyN');

    // 6. Verify Touch joystick ACTUALLY MOVES Player 0, action buttons clear .pressed, modal hides touch layer, and DE -> EN works.
    await page.getByRole('button', { name: 'Touch', exact: true }).click();
    await page.waitForTimeout(300);
    const p0Before = await page.evaluate(() => window.LanternLaneApp.getDebugState());
    const stickBox = await page.locator('#stick-p0').boundingBox();
    if (!stickBox) {
        problems.push('#stick-p0 missing in Touch L mode');
    } else {
        const cx = stickBox.x + stickBox.width * 0.5;
        const cy = stickBox.y + stickBox.height * 0.5;
        await page.mouse.move(cx, cy);
        await page.mouse.down();
        await page.mouse.move(cx + 42, cy - 18, { steps: 6 });
        await page.waitForTimeout(1200);
        await page.mouse.up();
    }
    const p0After = await page.evaluate(() => window.LanternLaneApp.getDebugState());
    const movedDist = Math.hypot(p0After.p0x - p0Before.p0x, p0After.p0y - p0Before.p0y);
    console.log(`touch stick drag displacement: ${movedDist.toFixed(2)}m (${p0Before.p0x.toFixed(2)},${p0Before.p0y.toFixed(2)} -> ${p0After.p0x.toFixed(2)},${p0After.p0y.toFixed(2)})`);
    if (movedDist < 0.35)
        problems.push(`dragging #stick-p0 barely moved Player 0 (moved ${movedDist.toFixed(2)}m)`);

    // Tap UV touch button and confirm .pressed class clears on release.
    const uvBtn = page.locator('[data-ll-act="p0uv"]');
    const uvBox = await uvBtn.boundingBox();
    if (uvBox) {
        await page.mouse.move(uvBox.x + uvBox.width * 0.5, uvBox.y + uvBox.height * 0.5);
        await page.mouse.down();
        await page.waitForTimeout(80);
        await page.mouse.up();
        await page.waitForTimeout(80);
        const stillPressed = await uvBtn.evaluate(el => el.classList.contains('pressed'));
        if (stillPressed)
            problems.push('touch action button [data-ll-act="p0uv"] remained stuck in .pressed state');
    }

    // Confirm opening Notebook hides touch layer so portrait mode never overlaps.
    await page.getByRole('button', { name: /Notizbuch/i }).click();
    await page.waitForTimeout(150);
    const touchHiddenDuringModal = await page.locator('#touch-layer').evaluate(el => el.classList.contains('ll-touch-hidden'));
    if (!touchHiddenDuringModal)
        problems.push('touch layer did not hide while Notebook modal was open');
    await page.keyboard.press('KeyN');
    await page.waitForTimeout(150);

    await page.getByRole('button', { name: /2S · iPad/i }).click();
    await page.waitForTimeout(250);
    const stickCount = await page.locator('.ll-stick-zone').count();
    if (stickCount !== 2)
        problems.push(`expected 2 virtual joysticks in 2S split mode, got ${stickCount}`);
    const p1LightVisible = await page.locator('[data-ll-act="p1l"]').isVisible();
    if (!p1LightVisible)
        problems.push('Tinkerer flashlight button [data-ll-act="p1l"] missing in 2S · iPad mode');
    await page.setViewportSize({ width: 1024, height: 768 });
    await page.waitForTimeout(250);
    await takeShot('ipad_landscape_coop_de.png');
    await page.getByRole('button', { name: 'Touch', exact: true }).click();
    await page.waitForTimeout(200);

    await page.locator('#btn-lang').click();
    await page.waitForTimeout(300);
    const enBtnVisible = await page.getByRole('button', { name: 'UV & Mirrors' }).isVisible();
    if (!enBtnVisible)
        problems.push('switching to EN did not show English scene button "UV & Mirrors"');
    await page.locator('#btn-lang').click();
    await page.waitForTimeout(250);

    // 6. Check responsive HUD overflow across desktop & iPad viewports.
    const viewports = [
        { width: 1280, height: 720 },
        { width: 1440, height: 900 },
        { width: 1920, height: 1080 },
        { width: 1024, height: 768 },
        { width: 768, height: 1024 }
    ];
    for (const vp of viewports) {
        await page.setViewportSize(vp);
        await page.waitForTimeout(200);
        const overflow = await page.evaluate(() => {
            const hud = document.querySelector('.ll-hud');
            return {
                hudOverflow: hud ? hud.scrollWidth > hud.clientWidth + 2 : false,
                docOverflow: document.documentElement.scrollWidth > window.innerWidth + 2
            };
        });
        console.log(`viewport ${vp.width}x${vp.height}: hudOverflow=${overflow.hudOverflow} docOverflow=${overflow.docOverflow}`);
        if (overflow.hudOverflow || overflow.docOverflow)
            problems.push(`HUD/page horizontal overflow at ${vp.width}x${vp.height}: ${JSON.stringify(overflow)}`);
    }

    if (problems.length > 0) {
        console.error('SMOKE FAILED:\n' + problems.join('\n'));
        process.exitCode = 1;
    } else {
        console.log('SMOKE PASSED: 0 errors, all scenes & Notebook verified.');
    }
} finally {
    await browser.close();
    server.closeAllConnections?.();
    server.close();
}
