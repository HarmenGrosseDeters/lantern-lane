(() => {
    "use strict";

    const WORLD_W = 1280;
    const WORLD_H = 720;
    const WINDOW_MS = 300_000; // 5 minutes
    const DEBUG_ENABLED = new URLSearchParams(window.location.search).get("debug") === "1";

    // Reusable binary frame buffer (zero JSON, zero per-frame allocations after warmup).
    let rawBuf = new ArrayBuffer(16384);
    let rawU8 = new Uint8Array(rawBuf);
    let rawF32 = new Float32Array(rawBuf);
    let lastByteLength = 0;
    let hasFrame = false;

    // Pointer / touch drag aiming state.
    let dragging = false;
    let pendingAimX = 0;
    let pendingAimY = 0;
    let hasPendingAim = false;
    let pendingInputTs = -1;

    // Rolling 5-minute window statistics (used only when ?debug=1).
    function makeRollingStats() {
        return {
            ts: [],
            val: [],
            sum: 0,
            head: 0
        };
    }

    function pushSample(stats, now, v) {
        stats.ts.push(now);
        stats.val.push(v);
        stats.sum += v;
        const cutoff = now - WINDOW_MS;
        while (stats.head < stats.ts.length && stats.ts[stats.head] < cutoff) {
            stats.sum -= stats.val[stats.head];
            stats.head++;
        }
        // Compact periodically so arrays stay tiny over 5+ minutes (~18k frames @ 60 Hz).
        if (stats.head > 4096 && stats.head * 2 > stats.ts.length) {
            stats.ts = stats.ts.slice(stats.head);
            stats.val = stats.val.slice(stats.head);
            stats.head = 0;
        }
    }

    function summarize(stats) {
        const count = stats.ts.length - stats.head;
        if (count <= 0) return { count: 0, avg: 0, worst: 0, spanSec: 0 };
        let worst = 0;
        for (let i = stats.head; i < stats.ts.length; i++) {
            const v = stats.val[i];
            if (v > worst) worst = v;
        }
        const spanSec = Math.min(300, (stats.ts[stats.ts.length - 1] - stats.ts[stats.head]) / 1000);
        return { count, avg: stats.sum / count, worst, spanSec };
    }

    const frameStats = makeRollingStats();
    const csStats = makeRollingStats();
    const touchStats = makeRollingStats();
    let lastTouchMs = 0;
    let lastVisVerts = 0;
    let lastCsMs = 0;
    let debugEl = null;
    let lastDebugPaint = 0;

    // Called directly by C# [JSImport("globalThis.huntReceiveFrame")] with a WASM MemoryView.
    globalThis.huntReceiveFrame = function (memoryView) {
        const byteLen = memoryView.byteLength;
        if (byteLen > rawBuf.byteLength) {
            let cap = rawBuf.byteLength;
            while (cap < byteLen) cap *= 2;
            rawBuf = new ArrayBuffer(cap);
            rawU8 = new Uint8Array(rawBuf);
            rawF32 = new Float32Array(rawBuf);
        }
        memoryView.copyTo(rawU8.subarray(0, byteLen));
        lastByteLength = byteLen;
        hasFrame = true;
    };

    function createLanternGlowTexture(size = 256) {
        const c = document.createElement("canvas");
        c.width = size;
        c.height = size;
        const ctx = c.getContext("2d");
        const r = size / 2;
        const g = ctx.createRadialGradient(r, r, 0, r, r, r);
        g.addColorStop(0.0, "rgba(255, 244, 198, 1.0)");
        g.addColorStop(0.22, "rgba(255, 210, 110, 0.78)");
        g.addColorStop(0.55, "rgba(255, 168, 52, 0.22)");
        g.addColorStop(1.0, "rgba(255, 140, 30, 0.0)");
        ctx.fillStyle = g;
        ctx.fillRect(0, 0, size, size);
        return PIXI.Texture.from(c);
    }

    let started = false;
    globalThis.huntStart = async function () {
        if (started) return;
        started = true;

        const stageHost = document.getElementById("hunt-stage");
        if (!stageHost) throw new Error("#hunt-stage missing");

        const app = new PIXI.Application();
        await app.init({
            resizeTo: stageHost,
            backgroundColor: 0x05070e,
            antialias: true,
            autoStart: false,
            resolution: Math.min(window.devicePixelRatio || 1, 2),
            autoDensity: true,
            preference: "webgl"
        });
        stageHost.appendChild(app.canvas);

        // Load room backdrop and ghost sprite.
        const [bgTex, ghostTex] = await Promise.all([
            PIXI.Assets.load("img/shared/bg_library.jpg"),
            PIXI.Assets.load("img/shared/ghost_dustwick.png")
        ]);

        // Letterboxed 1280x720 world container matching HuntScene coordinates.
        const world = new PIXI.Container();
        app.stage.addChild(world);

        function fitWorld() {
            const w = stageHost.clientWidth || window.innerWidth;
            const h = stageHost.clientHeight || window.innerHeight;
            const scale = Math.min(w / WORLD_W, h / WORLD_H);
            world.scale.set(scale);
            world.position.set((w - WORLD_W * scale) * 0.5, (h - WORLD_H * scale) * 0.5);
        }
        fitWorld();
        window.addEventListener("resize", fitWorld);

        // 1. Dark library background.
        const darkBg = new PIXI.Sprite(bgTex);
        darkBg.width = WORLD_W;
        darkBg.height = WORLD_H;
        darkBg.tint = 0x20263a;
        world.addChild(darkBg);

        // 2. Lit library background revealed strictly inside the VisibilityPolygon2d beam mask.
        const litBg = new PIXI.Sprite(bgTex);
        litBg.width = WORLD_W;
        litBg.height = WORLD_H;

        const beamMask = new PIXI.Graphics();
        litBg.mask = beamMask;
        world.addChild(litBg);
        world.addChild(beamMask);

        // 3. Subtle warm amber additive lantern tint inside the visibility polygon.
        const beamWash = new PIXI.Graphics();
        beamWash.blendMode = "add";
        beamWash.alpha = 0.24;
        world.addChild(beamWash);

        // 4. Three furniture occluder silhouettes.
        const furnitureGfx = new PIXI.Graphics();
        world.addChild(furnitureGfx);

        // 5. Moving ghost sprite (lit softly even in shadow, brighter inside the beam).
        const ghost = new PIXI.Sprite(ghostTex);
        ghost.anchor.set(0.5, 0.5);
        ghost.width = 112;
        ghost.height = 128;
        world.addChild(ghost);

        // 6. Lantern fixture glow.
        const lanternGlow = new PIXI.Sprite(createLanternGlowTexture(256));
        lanternGlow.anchor.set(0.5, 0.5);
        lanternGlow.blendMode = "add";
        lanternGlow.width = 150;
        lanternGlow.height = 150;
        world.addChild(lanternGlow);

        const lanternCore = new PIXI.Graphics();
        world.addChild(lanternCore);

        // Input mapping: client coords -> 1280x720 world coords.
        function queueAim(clientX, clientY, inputTs) {
            const rect = app.canvas.getBoundingClientRect();
            const scale = world.scale.x || 1;
            const wx = (clientX - rect.left - world.position.x) / scale;
            const wy = (clientY - rect.top - world.position.y) / scale;
            pendingAimX = wx;
            pendingAimY = wy;
            hasPendingAim = true;
            // Keep the earliest undrawn input timestamp so worst-case latency is truthful.
            const now = performance.now();
            const ts = (typeof inputTs === "number" && inputTs > 0 && inputTs <= now + 1 && now - inputTs < 5000)
                ? inputTs
                : now;
            if (pendingInputTs < 0 || ts < pendingInputTs) pendingInputTs = ts;
        }

        const c = app.canvas;
        c.addEventListener("pointerdown", (e) => {
            dragging = true;
            try { c.setPointerCapture(e.pointerId); } catch (_) { }
            queueAim(e.clientX, e.clientY, e.timeStamp);
            e.preventDefault();
        }, { passive: false });

        c.addEventListener("pointermove", (e) => {
            if (!dragging && e.pointerType !== "mouse") return;
            if (!dragging && e.buttons === 0) return;
            queueAim(e.clientX, e.clientY, e.timeStamp);
            e.preventDefault();
        }, { passive: false });

        const endDrag = () => { dragging = false; };
        c.addEventListener("pointerup", endDrag);
        c.addEventListener("pointercancel", endDrag);
        c.addEventListener("touchstart", (e) => {
            if (e.touches.length > 0) queueAim(e.touches[0].clientX, e.touches[0].clientY, e.timeStamp);
            e.preventDefault();
        }, { passive: false });
        c.addEventListener("touchmove", (e) => {
            if (e.touches.length > 0) queueAim(e.touches[0].clientX, e.touches[0].clientY, e.timeStamp);
            e.preventDefault();
        }, { passive: false });

        // Diagnostic overlay ONLY when ?debug=1.
        if (DEBUG_ENABLED) {
            debugEl = document.createElement("div");
            debugEl.id = "hunt-debug";
            debugEl.textContent = "Measuring…";
            document.body.appendChild(debugEl);
        }

        // Bind native WASM [JSExport] (bypasses JSON completely).
        const runtime = globalThis.getDotnetRuntime(0);
        const exports = await runtime.getAssemblyExports("LanternLane.Hunt.Web.dll");
        const stepAndPush = exports.LanternLane.Hunt.Web.HuntBridge.StepAndPush;

        // Pre-allocated flat vertex buffer for PIXI Graphics.poly().
        let visPts = [];
        let lastFrameTs = performance.now();

        function applyBinaryFrame() {
            if (!hasFrame || lastByteLength < 13 * 4) return;
            const f = rawF32;
            if (f[0] !== 1.0) return;

            const lanternX = f[4];
            const lanternY = f[5];
            const ghostX = f[7];
            const ghostY = f[8];
            const ghostFacing = f[9];
            lastCsMs = f[10];
            const furnCount = f[11] | 0;
            const visCount = f[12] | 0;
            lastVisVerts = visCount;

            let k = 13;
            furnitureGfx.clear();
            for (let i = 0; i < furnCount; i++) {
                const vc = f[k++] | 0;
                const poly = new Array(vc * 2);
                for (let v = 0; v < vc; v++) {
                    poly[v * 2] = f[k++];
                    poly[v * 2 + 1] = f[k++];
                }
                if (vc >= 3) {
                    furnitureGfx.poly(poly).fill({ color: 0x0b0d16, alpha: 0.96 });
                    furnitureGfx.poly(poly).stroke({ width: 2, color: 0x2a3148, alpha: 0.85 });
                }
            }

            if (visPts.length !== visCount * 2) visPts = new Array(visCount * 2);
            for (let v = 0; v < visCount; v++) {
                visPts[v * 2] = f[k++];
                visPts[v * 2 + 1] = f[k++];
            }

            beamMask.clear();
            beamWash.clear();
            if (visCount >= 3) {
                beamMask.poly(visPts).fill({ color: 0xffffff });
                beamWash.poly(visPts).fill({ color: 0xffc65a });
            }

            ghost.position.set(ghostX, ghostY);
            ghost.scale.x = (Math.abs(ghost.scale.x) || 1) * (ghostFacing >= 0 ? 1 : -1);

            lanternGlow.position.set(lanternX, lanternY);
            lanternCore.clear();
            lanternCore.circle(lanternX, lanternY, 9).fill({ color: 0xfff3b8 });
            lanternCore.circle(lanternX, lanternY, 13).stroke({ width: 2, color: 0xd99b38 });
        }

        function tick(now) {
            const frameDtMs = now - lastFrameTs;
            lastFrameTs = now;
            const dtSec = Math.min(0.05, Math.max(0.0, frameDtMs / 1000));

            const useAim = hasPendingAim;
            const ax = pendingAimX;
            const ay = pendingAimY;
            hasPendingAim = false;

            stepAndPush(dtSec, ax, ay, useAim);
            applyBinaryFrame();
            app.renderer.render(app.stage);

            const afterRender = performance.now();
            if (pendingInputTs >= 0) {
                lastTouchMs = Math.max(0, afterRender - pendingInputTs);
                pendingInputTs = -1;
                if (DEBUG_ENABLED) pushSample(touchStats, afterRender, lastTouchMs);
            }

            if (DEBUG_ENABLED) {
                if (frameDtMs > 0 && frameDtMs < 1000) pushSample(frameStats, afterRender, frameDtMs);
                pushSample(csStats, afterRender, lastCsMs);

                if (afterRender - lastDebugPaint >= 120) {
                    lastDebugPaint = afterRender;
                    const fs = summarize(frameStats);
                    const cs = summarize(csStats);
                    const ts = summarize(touchStats);
                    const fps = fs.avg > 0 ? (1000 / fs.avg) : 0;
                    debugEl.textContent =
                        `FPS: ${fps.toFixed(1)}  (${fs.spanSec.toFixed(0)}s / 300s, n=${fs.count})\n` +
                        `Frame avg / worst (5m): ${fs.avg.toFixed(2)} / ${fs.worst.toFixed(2)} ms\n` +
                        `C# step avg / worst:    ${cs.avg.toFixed(3)} / ${cs.worst.toFixed(3)} ms\n` +
                        `Touch -> frame:         ${lastTouchMs.toFixed(2)} ms (avg ${ts.avg.toFixed(2)} / worst ${ts.worst.toFixed(2)})\n` +
                        `Binary block:           ${lastByteLength} B · ${lastVisVerts} vis verts`;
                    window.__huntStats = {
                        fps,
                        frameAvgMs: fs.avg,
                        frameWorstMs: fs.worst,
                        csAvgMs: cs.avg,
                        csWorstMs: cs.worst,
                        touchLastMs: lastTouchMs,
                        touchAvgMs: ts.avg,
                        touchWorstMs: ts.worst,
                        byteLength: lastByteLength,
                        visVerts: lastVisVerts,
                        samples: fs.count
                    };
                }
            }

            requestAnimationFrame(tick);
        }

        // Prime first frame immediately.
        stepAndPush(1 / 60, 0, 0, false);
        applyBinaryFrame();
        app.renderer.render(app.stage);
        lastFrameTs = performance.now();
        requestAnimationFrame(tick);
    };
})();
