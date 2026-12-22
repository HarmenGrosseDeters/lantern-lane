(() => {
    "use strict";

    const FIXED_DT = 1 / 60;
    const WINDOW_MS = 300_000; // 5 minutes
    const DEBUG_ENABLED = new URLSearchParams(window.location.search).get("debug") === "1";
    const SEED_PARAM = parseInt(new URLSearchParams(window.location.search).get("seed") || "1", 10);
    const INITIAL_SEED = Number.isFinite(SEED_PARAM) ? SEED_PARAM : 1;

    // Reusable binary frame buffer (zero JSON, zero per-frame allocations after warmup).
    let rawBuf = new ArrayBuffer(16384);
    let rawU8 = new Uint8Array(rawBuf);
    let rawF32 = new Float32Array(rawBuf);
    let lastByteLength = 0;
    let hasFrame = false;

    // Latest parsed room metadata for coordinate transforms & automated picture test.
    let worldW = 28, worldH = 14;
    let activeChildIdx = 0;
    let lastCsMs = 0;
    let lastVisVerts = 0;
    let lastEventMask = 0;
    let prevEventMask = 0;

    // Multi-touch state keyed strictly by pointerId (supports 2 sticks + buttons simultaneously!).
    const leftStick = { pointerId: null, dx: 0, dy: 0, cx: 0, cy: 0, maxR: 48, el: null, knob: null };
    const rightStick = { pointerId: null, dx: 0, dy: 0, cx: 0, cy: 0, maxR: 48, active: false, el: null, knob: null };
    const btnJumpPointers = new Set();
    const btnActionPointers = new Set();
    let queuedJumpPress = false;
    let queuedActionPress = false;
    let queuedSwapPress = false;

    // Desktop keyboard & mouse aim fallback.
    const keys = new Set();
    let mouseDragging = false;
    let mouseWorldX = 0, mouseWorldY = 0, mouseHasAim = false;
    let pendingInputTs = -1;
    let player2Joined = false;
    let touchUiShown = false;

    // Simple placeholder Web Audio blips (optional, unlocked on first gesture).
    let audioCtx = null;
    function unlockAudio() {
        try {
            if (!audioCtx) audioCtx = new (window.AudioContext || window.webkitAudioContext)();
            if (audioCtx.state === "suspended") audioCtx.resume();
        } catch (_) { }
    }
    function playBlip(freq, dur, vol = 0.08) {
        if (!audioCtx || audioCtx.state !== "running") return;
        try {
            const o = audioCtx.createOscillator();
            const g = audioCtx.createGain();
            o.type = "triangle";
            o.frequency.value = freq;
            g.gain.setValueAtTime(vol, audioCtx.currentTime);
            g.gain.exponentialRampToValueAtTime(0.001, audioCtx.currentTime + dur);
            o.connect(g); g.connect(audioCtx.destination);
            o.start(); o.stop(audioCtx.currentTime + dur);
        } catch (_) { }
    }

    // Rolling 5-minute diagnostics (active ONLY when ?debug=1).
    function makeRollingStats() {
        return { ts: [], val: [], sum: 0, head: 0 };
    }
    function pushSample(stats, now, v) {
        stats.ts.push(now); stats.val.push(v); stats.sum += v;
        const cutoff = now - WINDOW_MS;
        while (stats.head < stats.ts.length && stats.ts[stats.head] < cutoff) {
            stats.sum -= stats.val[stats.head];
            stats.head++;
        }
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
        for (let i = stats.head; i < stats.ts.length; i++) if (stats.val[i] > worst) worst = stats.val[i];
        return {
            count,
            avg: stats.sum / count,
            worst,
            spanSec: Math.min(300, (stats.ts[stats.ts.length - 1] - stats.ts[stats.head]) / 1000)
        };
    }

    const frameStats = makeRollingStats();
    const csStats = makeRollingStats();
    const touchStats = makeRollingStats();
    let lastTouchMs = 0;
    let pausesOver1s = 0;
    let framesOver50ms = 0;
    let lastHitchText = "-";
    let debugEl = null;
    let lastDebugPaint = 0;

    function markInputTs(ts) {
        const now = performance.now();
        const t = (typeof ts === "number" && ts > 0 && ts <= now + 1 && now - ts < 5000) ? ts : now;
        if (pendingInputTs < 0 || t < pendingInputTs) pendingInputTs = t;
    }

    // Called directly by C# [JSImport("globalThis.huntReceiveFrame")] with WASM MemoryView (zero JSON).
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

    function createRadialTex(r0, g0, b0, size = 192) {
        const c = document.createElement("canvas");
        c.width = size; c.height = size;
        const ctx = c.getContext("2d");
        const r = size / 2;
        const grad = ctx.createRadialGradient(r, r, 0, r, r, r);
        grad.addColorStop(0.0, `rgba(${r0},${g0},${b0},0.92)`);
        grad.addColorStop(0.35, `rgba(${r0},${g0},${b0},0.36)`);
        grad.addColorStop(1.0, `rgba(${r0},${g0},${b0},0.0)`);
        ctx.fillStyle = grad;
        ctx.fillRect(0, 0, size, size);
        return PIXI.Texture.from(c);
    }

    function buildTouchControls() {
        const wrap = document.createElement("div");
        wrap.id = "hunt-controls";

        const lEl = document.createElement("div");
        lEl.className = "hc-stick hc-stick-left";
        const lKnob = document.createElement("div");
        lKnob.className = "hc-knob";
        lEl.appendChild(lKnob);
        wrap.appendChild(lEl);
        leftStick.el = lEl; leftStick.knob = lKnob;

        const rEl = document.createElement("div");
        rEl.className = "hc-stick hc-stick-right";
        const rKnob = document.createElement("div");
        rKnob.className = "hc-knob";
        rEl.appendChild(rKnob);
        wrap.appendChild(rEl);
        rightStick.el = rEl; rightStick.knob = rKnob;

        const btnJump = document.createElement("button");
        btnJump.type = "button";
        btnJump.className = "hc-btn hc-btn-jump";
        btnJump.setAttribute("aria-label", "Jump");
        btnJump.textContent = "↑";
        wrap.appendChild(btnJump);

        const btnAct = document.createElement("button");
        btnAct.type = "button";
        btnAct.className = "hc-btn hc-btn-action";
        btnAct.setAttribute("aria-label", "Action");
        btnAct.textContent = "◎";
        wrap.appendChild(btnAct);

        const btnSwap = document.createElement("button");
        btnSwap.type = "button";
        btnSwap.className = "hc-btn hc-btn-swap";
        btnSwap.setAttribute("aria-label", "Swap");
        btnSwap.textContent = "⇄";
        wrap.appendChild(btnSwap);

        function bindStick(stick, isRight) {
            const updateStick = (clientX, clientY) => {
                const dx = clientX - stick.cx;
                const dy = clientY - stick.cy;
                const d = Math.hypot(dx, dy);
                const maxR = stick.maxR;
                const cl = d > maxR ? maxR / d : 1;
                const ox = dx * cl;
                const oy = dy * cl;
                stick.dx = ox / maxR;
                stick.dy = oy / maxR;
                stick.knob.style.transform = `translate(${ox}px, ${oy}px)`;
                if (isRight) stick.active = d > 6;
            };
            const resetStick = () => {
                stick.pointerId = null;
                stick.dx = 0; stick.dy = 0;
                if (isRight) stick.active = false;
                stick.knob.style.transform = "translate(0px, 0px)";
            };
            stick.el.addEventListener("pointerdown", (e) => {
                if (stick.pointerId !== null) return;
                unlockAudio();
                const rect = stick.el.getBoundingClientRect();
                stick.cx = rect.left + rect.width * 0.5;
                stick.cy = rect.top + rect.height * 0.5;
                stick.maxR = rect.width * 0.42;
                stick.pointerId = e.pointerId;
                try { stick.el.setPointerCapture(e.pointerId); } catch (_) { }
                updateStick(e.clientX, e.clientY);
                markInputTs(e.timeStamp);
                e.preventDefault();
            }, { passive: false });
            stick.el.addEventListener("pointermove", (e) => {
                if (e.pointerId !== stick.pointerId) return;
                updateStick(e.clientX, e.clientY);
                markInputTs(e.timeStamp);
                e.preventDefault();
            }, { passive: false });
            const end = (e) => { if (e.pointerId === stick.pointerId) resetStick(); };
            stick.el.addEventListener("pointerup", end);
            stick.el.addEventListener("pointercancel", end);
        }

        bindStick(leftStick, false);
        bindStick(rightStick, true);

        btnJump.addEventListener("pointerdown", (e) => {
            unlockAudio();
            btnJumpPointers.add(e.pointerId);
            queuedJumpPress = true;
            btnJump.classList.add("active");
            try { btnJump.setPointerCapture(e.pointerId); } catch (_) { }
            markInputTs(e.timeStamp);
            e.preventDefault();
        }, { passive: false });
        const endJump = (e) => { btnJumpPointers.delete(e.pointerId); if (btnJumpPointers.size === 0) btnJump.classList.remove("active"); };
        btnJump.addEventListener("pointerup", endJump);
        btnJump.addEventListener("pointercancel", endJump);

        btnAct.addEventListener("pointerdown", (e) => {
            unlockAudio();
            btnActionPointers.add(e.pointerId);
            queuedActionPress = true;
            btnAct.classList.add("active");
            try { btnAct.setPointerCapture(e.pointerId); } catch (_) { }
            markInputTs(e.timeStamp);
            e.preventDefault();
        }, { passive: false });
        const endAct = (e) => { btnActionPointers.delete(e.pointerId); if (btnActionPointers.size === 0) btnAct.classList.remove("active"); };
        btnAct.addEventListener("pointerup", endAct);
        btnAct.addEventListener("pointercancel", endAct);

        btnSwap.addEventListener("pointerdown", (e) => {
            unlockAudio();
            queuedSwapPress = true;
            btnSwap.classList.add("active");
            setTimeout(() => btnSwap.classList.remove("active"), 140);
            markInputTs(e.timeStamp);
            e.preventDefault();
        }, { passive: false });

        // Show touch controls on touch devices or portrait/tablet screens, always symbol-only.
        const isTouchLike = ("ontouchstart" in window) || navigator.maxTouchPoints > 0 || window.innerWidth <= 1100;
        touchUiShown = isTouchLike;
        wrap.style.display = isTouchLike ? "block" : "none";
        document.body.appendChild(wrap);
        return wrap;
    }

    function readGamepad(gp) {
        if (!gp) return null;
        const dead = 0.16;
        const lx = Math.abs(gp.axes[0] || 0) > dead ? gp.axes[0] : 0;
        const rx = gp.axes[2] || 0;
        const ry = gp.axes[3] || 0;
        const hasRight = Math.hypot(rx, ry) > 0.22;
        const jump = !!(gp.buttons[0]?.pressed || gp.buttons[12]?.pressed);
        const action = !!(gp.buttons[2]?.pressed || gp.buttons[1]?.pressed || gp.buttons[5]?.pressed);
        const focus = !!(gp.buttons[6]?.pressed || gp.buttons[7]?.pressed || hasRight);
        const anyInput = Math.abs(lx) > dead || hasRight || jump || action || gp.buttons.some(b => b?.pressed);
        return { moveX: lx, jump, action, focus, rx, ry, hasRight, anyInput };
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
            backgroundColor: 0x101319,
            antialias: true,
            autoStart: false,
            resolution: Math.min(window.devicePixelRatio || 1, 2),
            autoDensity: true,
            preference: "webgl"
        });
        stageHost.appendChild(app.canvas);

        const controlsWrap = buildTouchControls();

        // Layer hierarchy (plain grey shapes, warm light, cold ghost glow — zero art!).
        const world = new PIXI.Container();
        app.stage.addChild(world);

        const roomBg = new PIXI.Graphics();
        const lightLayer = new PIXI.Container();
        const lightMask = new PIXI.Graphics();
        lightLayer.mask = lightMask;
        const beamGfx = new PIXI.Graphics();
        const lampGlowSprites = [0, 1, 2].map(() => {
            const s = new PIXI.Sprite(createRadialTex(255, 206, 112, 192));
            s.anchor.set(0.5);
            s.blendMode = "add";
            return s;
        });
        lightLayer.addChild(beamGfx);
        for (const lg of lampGlowSprites) lightLayer.addChild(lg);
        const ghostGlow = new PIXI.Sprite(createRadialTex(116, 232, 255, 192));
        ghostGlow.anchor.set(0.5);
        ghostGlow.blendMode = "add";
        const platformGfx = new PIXI.Graphics();
        const sheetGfx = new PIXI.Graphics();
        const doorGfx = new PIXI.Graphics();
        const lampGfx = new PIXI.Graphics();
        const ghostGfx = new PIXI.Graphics();
        const hookGfx = new PIXI.Graphics();
        const childGfx = new PIXI.Graphics();

        world.addChild(roomBg);
        world.addChild(lightLayer);
        world.addChild(lightMask);
        world.addChild(platformGfx);
        world.addChild(doorGfx);
        world.addChild(ghostGlow);
        world.addChild(ghostGfx);
        world.addChild(sheetGfx);
        world.addChild(lampGfx);
        world.addChild(hookGfx);
        world.addChild(childGfx);

        let scale = 1, offX = 0, offY = 0;
        function fitWorld() {
            const w = stageHost.clientWidth || window.innerWidth;
            const h = stageHost.clientHeight || window.innerHeight;
            const showTouch = ("ontouchstart" in window) || navigator.maxTouchPoints > 0 || w <= 1100;
            touchUiShown = showTouch;
            controlsWrap.style.display = showTouch ? "block" : "none";
            const bottomPad = showTouch ? Math.min(138, h * 0.22) : 12;
            const topPad = showTouch ? 48 : 12;
            const availH = Math.max(200, h - bottomPad - topPad);
            const availW = Math.max(240, w - 16);
            scale = Math.min(availW / worldW, availH / worldH);
            offX = (w - worldW * scale) * 0.5;
            offY = topPad + (availH - worldH * scale) * 0.5;
            // World Y-up mapped directly into screen Y-down!
            world.position.set(offX, offY + worldH * scale);
            world.scale.set(scale, -scale);
        }
        fitWorld();
        window.addEventListener("resize", fitWorld);

        // Mouse drag fallback on canvas (desktop testing / hybrid devices).
        const canvas = app.canvas;
        const canvasToWorld = (clientX, clientY) => {
            const rect = canvas.getBoundingClientRect();
            const px = clientX - rect.left;
            const py = clientY - rect.top;
            return { x: (px - offX) / scale, y: worldH - (py - offY) / scale };
        };
        canvas.addEventListener("pointerdown", (e) => {
            if (e.pointerType === "touch") return;
            unlockAudio();
            mouseDragging = true;
            const p = canvasToWorld(e.clientX, e.clientY);
            mouseWorldX = p.x; mouseWorldY = p.y; mouseHasAim = true;
            markInputTs(e.timeStamp);
            e.preventDefault();
        }, { passive: false });
        canvas.addEventListener("pointermove", (e) => {
            if (e.pointerType === "touch" || !mouseDragging) return;
            const p = canvasToWorld(e.clientX, e.clientY);
            mouseWorldX = p.x; mouseWorldY = p.y; mouseHasAim = true;
            markInputTs(e.timeStamp);
            e.preventDefault();
        }, { passive: false });
        const endMouse = () => { mouseDragging = false; };
        canvas.addEventListener("pointerup", endMouse);
        canvas.addEventListener("pointercancel", endMouse);

        // Keyboard controls.
        const kbJumpPrev = { l: false, t: false };
        const kbActPrev = { l: false, t: false };
        let kbSwapPrev = false;
        window.addEventListener("keydown", (e) => {
            unlockAudio();
            if (["ArrowLeft", "ArrowRight", "ArrowUp", "ArrowDown", "Space", "Tab", "Enter"].includes(e.code)) e.preventDefault();
            keys.add(e.code);
            markInputTs(e.timeStamp);
        });
        window.addEventListener("keyup", (e) => { keys.delete(e.code); });

        // Diagnostics overlay strictly when ?debug=1.
        if (DEBUG_ENABLED) {
            debugEl = document.createElement("div");
            debugEl.id = "hunt-debug";
            debugEl.textContent = "Measuring…";
            document.body.appendChild(debugEl);
        }

        // Bind native WASM [JSExport] (zero JSON).
        const runtime = globalThis.getDotnetRuntime(0);
        const exports = await runtime.getAssemblyExports("LanternLane.Hunt.Web.dll");
        const stepFixedAndPush = exports.LanternLane.Hunt.Web.HuntBridge.StepFixedAndPush;
        const resetBridge = exports.LanternLane.Hunt.Web.HuntBridge.Reset;
        resetBridge(INITIAL_SEED);

        // Expose minimal automation hook for CI picture test & replay recording (zero visual output).
        globalThis.__huntTest = {
            reset: (seed) => resetBridge(seed),
            stepRaw: (args) => { stepFixedAndPush(...args); applyBinaryFrame(); app.renderer.render(app.stage); },
            getState: () => {
                if (!hasFrame) return null;
                const f = rawF32;
                const sheets = [];
                let sk = 24 + 16 + 4;
                const sc = f[20] | 0;
                for (let i = 0; i < sc; i++) {
                    sheets.push({ id: i, x: f[sk], y: f[sk + 1], w: f[sk + 2], h: f[sk + 3], pulled: f[sk + 4], breath: f[sk + 5], lit: f[sk + 6] });
                    sk += 7;
                }
                const lamps = [];
                const lc = f[21] | 0;
                for (let i = 0; i < lc; i++) {
                    lamps.push({ id: i, x: f[sk], y: f[sk + 1], lit: f[sk + 2], r: f[sk + 3] });
                    sk += 4;
                }
                return {
                    tick: f[1], worldW: f[2], worldH: f[3], activeChild: f[4],
                    ghostPhase: f[6], ghostX: f[7], ghostY: f[8], hiddenSheetId: f[10] | 0,
                    tiredness: f[11], burstState: f[12], doorClosed: f[15] > 0.5,
                    hookState: f[16] | 0,
                    lighter: { x: f[24], y: f[25], aim: f[27], focus: f[28] > 0.5, hold: f[30] > 0.5 },
                    tinkerer: { x: f[32], y: f[33], aim: f[35], hold: f[38] > 0.5 },
                    door: { x: f[40], y: f[41], w: f[42], h: f[43] },
                    sheets, lamps,
                    viewport: { scale, offX, offY, w: canvas.clientWidth, h: canvas.clientHeight, touchUiShown }
                };
            },
            worldToClient: (wx, wy) => ({
                x: offX + wx * scale,
                y: offY + (worldH - wy) * scale
            })
        };

        let visPts = [];
        let acc = 0;
        let lastFrameTs = performance.now();
        let gpPrev = { lJ: false, lA: false, tJ: false, tA: false };

        function applyBinaryFrame() {
            if (!hasFrame || lastByteLength < 24 * 4) return;
            const f = rawF32;
            if (f[0] !== 2.0) return;

            worldW = f[2]; worldH = f[3];
            activeChildIdx = f[4] | 0;
            const ghostPhase = f[6] | 0;
            const ghostX = f[7], ghostY = f[8], ghostR = f[9];
            const tiredness = f[11];
            const burstState = f[12] | 0;
            const ghostBeamOn = f[13] > 0.5;
            const doorClosed = f[15] > 0.5;
            const hookState = f[16] | 0;
            const hookTipX = f[17], hookTipY = f[18];
            lastCsMs = f[19];
            const sheetCount = f[20] | 0;
            const lampCount = f[21] | 0;
            const visCount = f[22] | 0;
            lastEventMask = f[23] | 0;
            lastVisVerts = visCount;

            // Simple placeholder Web Audio blips on state events.
            const rising = lastEventMask & ~prevEventMask;
            prevEventMask = lastEventMask;
            if (rising & (1 << 0)) playBlip(310, 0.08, 0.06);
            if (rising & (1 << 1)) playBlip(190, 0.12, 0.07);
            if (rising & (1 << 2)) playBlip(587, 0.18, 0.07);
            if (rising & (1 << 3)) playBlip(440, 0.14, 0.07);
            if (rising & (1 << 4)) playBlip(740, 0.35, 0.09);
            if (rising & (1 << 5)) playBlip(260, 0.09, 0.05);
            if (rising & (1 << 6)) playBlip(520, 0.22, 0.08);

            let k = 24;
            const l = { x: f[k], y: f[k + 1], facing: f[k + 2], aim: f[k + 3], focus: f[k + 4] > 0.5, grounded: f[k + 5] > 0.5, hold: f[k + 6] > 0.5 };
            k += 8;
            const t = { x: f[k], y: f[k + 1], facing: f[k + 2], aim: f[k + 3], focus: f[k + 4] > 0.5, grounded: f[k + 5] > 0.5, hold: f[k + 6] > 0.5 };
            k += 8;
            const door = { x: f[k], y: f[k + 1], w: f[k + 2], h: f[k + 3] };
            k += 4;

            // Background & walls (plain grey).
            roomBg.clear();
            roomBg.rect(0, 0, worldW, worldH).fill({ color: 0x1b1f28 });
            roomBg.rect(0, 0, 0.4, worldH).fill({ color: 0x3b414e });
            roomBg.rect(worldW - 0.4, 0, 0.4, worldH).fill({ color: 0x3b414e });
            roomBg.rect(0, worldH - 0.35, worldW, 0.35).fill({ color: 0x3b414e });
            lightMask.clear();
            lightMask.rect(0.4, 0, worldW - 0.8, worldH - 0.35).fill({ color: 0xffffff });

            // Sheets.
            sheetGfx.clear();
            for (let i = 0; i < sheetCount; i++) {
                const sx = f[k++], sy = f[k++], sw = f[k++], sh = f[k++], pulled = f[k++], breath = f[k++], lit = f[k++] > 0.5;
                const lift = pulled * sh * 0.72;
                const drawH = sh * (1.0 - pulled * 0.65) + breath;
                const col = lit ? 0xe5ddc4 : 0xadb5c4;
                sheetGfx.roundRect(sx, sy + lift, sw, drawH, 0.25).fill({ color: col, alpha: pulled > 0.2 ? 0.55 : 0.92 });
                sheetGfx.roundRect(sx, sy + lift, sw, drawH, 0.25).stroke({ width: 0.05, color: lit ? 0xffe096 : 0x737d90 });
            }

            // Lamps (warm amber glow when lit!).
            lampGfx.clear();
            for (let i = 0; i < lampCount; i++) {
                const lx = f[k++], ly = f[k++], lit = f[k++] > 0.5, rad = f[k++];
                lampGfx.rect(lx - 0.08, ly + 0.2, 0.16, 0.8).fill({ color: 0x4b5262 });
                lampGfx.circle(lx, ly, 0.34).fill({ color: lit ? 0xffd573 : 0x5c6475 });
                lampGfx.circle(lx, ly, 0.34).stroke({ width: 0.06, color: lit ? 0xfff3c8 : 0x333945 });
                const sprite = lampGlowSprites[i];
                if (sprite) {
                    sprite.visible = lit;
                    sprite.position.set(lx, ly);
                    sprite.width = rad * 2.1;
                    sprite.height = rad * 2.1;
                }
            }

            // Platforms.
            const platCount = f[k++] | 0;
            platformGfx.clear();
            for (let i = 0; i < platCount; i++) {
                const px = f[k++], py = f[k++], pw = f[k++], ph = f[k++];
                platformGfx.rect(px, py, pw, ph).fill({ color: py < 0 ? 0x424957 : 0x565f70 });
                platformGfx.rect(px, py + ph - 0.08, pw, 0.08).fill({ color: 0x737d91 });
            }

            // Barred door (closed blocks the ghost!).
            doorGfx.clear();
            if (doorClosed) {
                doorGfx.rect(door.x, door.y, door.w, door.h).stroke({ width: 0.08, color: 0x9aa4b8 });
                for (let by = 0.6; by < door.h; by += 0.85) {
                    doorGfx.moveTo(door.x, by).lineTo(door.x + door.w, by).stroke({ width: 0.06, color: 0x808a9e });
                }
                doorGfx.rect(door.x + door.w * 0.4, door.y, 0.08, door.h).fill({ color: 0x9aa4b8 });
            } else {
                doorGfx.rect(door.x, door.y + door.h - 0.6, door.w, 0.6).fill({ color: 0x4f5869 });
            }

            // Visibility polygon warm beam!
            if (visPts.length !== visCount * 2) visPts = new Array(visCount * 2);
            for (let v = 0; v < visCount; v++) {
                visPts[v * 2] = f[k++];
                visPts[v * 2 + 1] = f[k++];
            }
            beamGfx.clear();
            if (visCount >= 3) {
                beamGfx.poly(visPts).fill({ color: 0xffc966, alpha: l.focus ? 0.34 : 0.16 });
                beamGfx.poly(visPts).stroke({ width: 0.04, color: 0xffe29c, alpha: l.focus ? 0.45 : 0.14 });
            }

            // Cold ghost glow + warning burst ring (0.4 s before burst!).
            const ghostVisible = ghostPhase >= 1 && ghostPhase <= 5;
            ghostGlow.visible = ghostVisible;
            ghostGfx.clear();
            if (ghostVisible) {
                const alpha = ghostPhase === 5 ? 0.42 : (ghostPhase === 4 ? 0.72 : 0.94);
                ghostGlow.position.set(ghostX, ghostY);
                ghostGlow.width = ghostR * (burstState === 2 ? 6.4 : 5.0);
                ghostGlow.height = ghostGlow.width;
                ghostGlow.alpha = ghostPhase === 5 ? 0.25 : (burstState === 1 ? 0.95 : 0.68);

                if (burstState === 1) {
                    ghostGfx.circle(ghostX, ghostY, ghostR * 1.95).stroke({ width: 0.14, color: 0xdff8ff, alpha: 0.92 });
                } else if (burstState === 2) {
                    ghostGfx.circle(ghostX, ghostY, ghostR * 1.65).stroke({ width: 0.16, color: 0x74e8ff, alpha: 0.95 });
                }

                // Struggle / tiredness arc while cornered or tired.
                if (ghostPhase === 3 || ghostPhase === 4) {
                    const ang = Math.PI * 2 * Math.min(1, tiredness);
                    ghostGfx.arc(ghostX, ghostY, ghostR + 0.35, -Math.PI * 0.5, -Math.PI * 0.5 + ang).stroke({
                        width: 0.12,
                        color: ghostPhase === 4 ? 0xffe08a : (ghostBeamOn ? 0x8beeff : 0x5c6880)
                    });
                }

                // Plain teardrop ghost body.
                ghostGfx.circle(ghostX, ghostY + 0.12, ghostR * 0.85).fill({ color: 0x99f0ff, alpha });
                ghostGfx.roundRect(ghostX - ghostR * 0.85, ghostY - ghostR * 0.78, ghostR * 1.7, ghostR * 0.95, 0.22).fill({ color: 0x7be4ff, alpha });
            }

            // Tinkerer hook on a line!
            hookGfx.clear();
            if (hookState !== 0) {
                const hx = t.x, hy = t.y + 0.84;
                hookGfx.moveTo(hx, hy).lineTo(hookTipX, hookTipY).stroke({ width: 0.07, color: 0xaadfe6 });
                hookGfx.circle(hookTipX, hookTipY, 0.18).fill({ color: 0x7fd1d8 });
            }

            // Two children (plain grey silhouettes with warm/cool tool dot).
            childGfx.clear();
            const drawChild = (c, isLighter, active) => {
                const w = 0.72, h = 1.35;
                childGfx.roundRect(c.x - w * 0.5, c.y, w, h, 0.22).fill({ color: isLighter ? 0x9a9fa8 : 0x7d8898 });
                childGfx.roundRect(c.x - w * 0.5, c.y, w, h, 0.22).stroke({
                    width: active ? 0.08 : 0.04,
                    color: active ? 0xffffff : 0x454c5a
                });
                const dotX = c.x + Math.cos(c.aim) * 0.45;
                const dotY = c.y + h * 0.62 + Math.sin(c.aim) * 0.35;
                childGfx.circle(dotX, dotY, 0.18).fill({ color: isLighter ? 0xffd272 : 0x7fd1d8 });
                if (c.hold) {
                    childGfx.circle(c.x, c.y + h + 0.22, 0.11).fill({ color: 0xffffff });
                }
            };
            drawChild(l, true, activeChildIdx === 0);
            drawChild(t, false, activeChildIdx === 1);
        }

        function buildStepArgs() {
            const gps = navigator.getGamepads ? Array.from(navigator.getGamepads()).filter(Boolean) : [];
            const gp0 = readGamepad(gps[0]);
            const gp1 = readGamepad(gps[1]);
            if (gp1 && gp1.anyInput) player2Joined = true;

            const lkbJump = keys.has("Space") || keys.has("KeyW");
            const lkbAct = keys.has("KeyF");
            const tkbJump = keys.has("ArrowUp") || keys.has("Enter");
            const tkbAct = keys.has("Slash") || keys.has("ShiftRight");
            const kbSwap = keys.has("Tab");

            const touchJump = btnJumpPointers.size > 0;
            const touchAct = btnActionPointers.size > 0;

            const swapPressed = queuedSwapPress || (kbSwap && !kbSwapPrev);
            queuedSwapPress = false;
            kbSwapPrev = kbSwap;

            let lMoveX = (keys.has("KeyD") ? 1 : 0) - (keys.has("KeyA") ? 1 : 0);
            let lJumpHeld = lkbJump;
            let lJumpPress = (lkbJump && !kbJumpPrev.l);
            let lActPress = (lkbAct && !kbActPrev.l);
            let lFocus = keys.has("ShiftLeft") || keys.has("KeyE") || mouseDragging;
            let lAimX = mouseWorldX, lAimY = mouseWorldY, lHasAim = mouseHasAim;

            let tMoveX = (keys.has("ArrowRight") ? 1 : 0) - (keys.has("ArrowLeft") ? 1 : 0);
            let tJumpHeld = tkbJump;
            let tJumpPress = (tkbJump && !kbJumpPrev.t);
            let tActPress = (tkbAct && !kbActPrev.t);
            let tAimX = mouseWorldX, tAimY = mouseWorldY, tHasAim = mouseHasAim;

            kbJumpPrev.l = lkbJump; kbActPrev.l = lkbAct;
            kbJumpPrev.t = tkbJump; kbActPrev.t = tkbAct;

            if (gp0) {
                if (Math.abs(gp0.moveX) > 0) lMoveX = gp0.moveX;
                lJumpHeld = lJumpHeld || gp0.jump;
                lJumpPress = lJumpPress || (gp0.jump && !gpPrev.lJ);
                lActPress = lActPress || (gp0.action && !gpPrev.lA);
                lFocus = lFocus || gp0.focus;
                if (gp0.hasRight && hasFrame) {
                    lAimX = rawF32[24] + gp0.rx * 5.0;
                    lAimY = rawF32[25] + 0.85 - gp0.ry * 5.0;
                    lHasAim = true;
                }
                gpPrev.lJ = gp0.jump; gpPrev.lA = gp0.action;
            }
            if (gp1 && player2Joined) {
                if (Math.abs(gp1.moveX) > 0) tMoveX = gp1.moveX;
                tJumpHeld = tJumpHeld || gp1.jump;
                tJumpPress = tJumpPress || (gp1.jump && !gpPrev.tJ);
                tActPress = tActPress || (gp1.action && !gpPrev.tA);
                if (gp1.hasRight && hasFrame) {
                    tAimX = rawF32[32] + gp1.rx * 5.0;
                    tAimY = rawF32[33] + 0.85 - gp1.ry * 5.0;
                    tHasAim = true;
                }
                gpPrev.tJ = gp1.jump; gpPrev.tA = gp1.action;
            }

            // Route iPad multi-touch sticks & buttons to the active child when solo (or Lighter when 2P).
            const touchMoveX = leftStick.dx;
            const touchJumpPress = queuedJumpPress;
            const touchActPress = queuedActionPress;
            queuedJumpPress = false;
            queuedActionPress = false;

            const activeToTinkerer = !player2Joined && activeChildIdx === 1;
            if (activeToTinkerer) {
                if (Math.abs(touchMoveX) > 0.05) tMoveX = touchMoveX;
                tJumpHeld = tJumpHeld || touchJump;
                tJumpPress = tJumpPress || touchJumpPress;
                tActPress = tActPress || touchActPress;
                if (rightStick.active && hasFrame) {
                    tAimX = rawF32[32] + rightStick.dx * 5.0;
                    tAimY = rawF32[33] + 0.85 - rightStick.dy * 5.0;
                    tHasAim = true;
                }
            } else {
                if (Math.abs(touchMoveX) > 0.05) lMoveX = touchMoveX;
                lJumpHeld = lJumpHeld || touchJump;
                lJumpPress = lJumpPress || touchJumpPress;
                lActPress = lActPress || touchActPress;
                if (rightStick.active && hasFrame) {
                    lAimX = rawF32[24] + rightStick.dx * 5.0;
                    lAimY = rawF32[25] + 0.85 - rightStick.dy * 5.0;
                    lHasAim = true;
                    lFocus = true; // Right stick aims AND focuses!
                }
            }

            return [
                lMoveX, lJumpPress, lJumpHeld, lAimX, lAimY, lHasAim, lFocus, lActPress,
                tMoveX, tJumpPress, tJumpHeld, tAimX, tAimY, tHasAim, tActPress,
                swapPressed, player2Joined
            ];
        }

        function tick(now) {
            const frameDtMs = now - lastFrameTs;
            lastFrameTs = now;

            if (DEBUG_ENABLED) {
                if (frameDtMs > 1000) pausesOver1s++;
                if (frameDtMs > 50) {
                    framesOver50ms++;
                    lastHitchText = `${frameDtMs.toFixed(1)} ms (C# ${lastCsMs.toFixed(2)} ms)`;
                    console.log(`[hunt >50ms] t=${now.toFixed(0)}ms frame=${frameDtMs.toFixed(2)}ms csharp=${lastCsMs.toFixed(3)}ms`);
                }
            }

            acc = Math.min(acc + Math.max(0, frameDtMs / 1000), 0.1);
            let stepped = false;
            while (acc >= FIXED_DT) {
                acc -= FIXED_DT;
                const args = buildStepArgs();
                stepFixedAndPush(...args);
                stepped = true;
            }
            if (stepped) applyBinaryFrame();

            app.renderer.render(app.stage);
            const afterRender = performance.now();

            if (pendingInputTs >= 0) {
                lastTouchMs = Math.max(0, afterRender - pendingInputTs);
                pendingInputTs = -1;
                if (DEBUG_ENABLED) pushSample(touchStats, afterRender, lastTouchMs);
            }

            if (DEBUG_ENABLED) {
                if (frameDtMs > 0 && frameDtMs < 5000) pushSample(frameStats, afterRender, frameDtMs);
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
                        `touch to draw call:     ${lastTouchMs.toFixed(2)} ms (avg ${ts.avg.toFixed(2)} / worst ${ts.worst.toFixed(2)})\n` +
                        `Pauses >1s: ${pausesOver1s}  ·  Frames >50ms: ${framesOver50ms}  (last: ${lastHitchText})\n` +
                        `Binary: ${lastByteLength} B · ${lastVisVerts} vis verts · 2P: ${player2Joined ? "yes" : "no"}`;
                    window.__huntStats = {
                        fps, frameAvgMs: fs.avg, frameWorstMs: fs.worst,
                        csAvgMs: cs.avg, csWorstMs: cs.worst,
                        touchLastMs: lastTouchMs, touchAvgMs: ts.avg, touchWorstMs: ts.worst,
                        pausesOver1s, framesOver50ms,
                        byteLength: lastByteLength, visVerts: lastVisVerts, samples: fs.count
                    };
                }
            }

            requestAnimationFrame(tick);
        }

        // Prime first frame cleanly before starting rAF loop.
        applyBinaryFrame();
        app.renderer.render(app.stage);
        lastFrameTs = performance.now();
        requestAnimationFrame(tick);
    };
})();
