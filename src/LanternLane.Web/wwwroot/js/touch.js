// Bulletproof multi-touch controller for iPad Safari (iPadOS), tablets, and touch laptops.
// Uses global delegated Pointer Events (plus Touch Events fallback) with NO reliance on setPointerCapture
// or per-element Blazor re-binding, so joysticks & buttons never lose tracking across re-renders or mode switches.
// Also supports direct drag-to-walk on the manor canvas in single-player L/T modes!
window.LanternTouch = (() => {
    const state = {
        mode: "p0", // "p0" | "p1" | "coop"
        p0mx: 0, p0my: 0, p0ax: 0, p0ay: 0, p0Sneak: false, p0Run: false,
        p1mx: 0, p1my: 0, p1ax: 0, p1ay: 0, p1Run: false,
        queue: { p0i: false, p0l: false, p0uv: false, p1i: false, p1l: false, p1salt: false, p1trap: false, p1music: false, p1drop: false }
    };

    let installed = false;
    let useTouchFallback = false;
    let ctxCanvas = null;
    let ctxStatic = null;
    let ctxFrame = null;

    // Active pointer/touch trackers: key = pointerId (or "t" + touch.identifier)
    const activeSticks = new Map(); // key -> { zone, knob, playerIdx }
    const activeHolds = new Map();  // key -> { btn, hold }
    let canvasDragKey = null;
    let canvasDragClient = null;    // { x, y }
    let canvasDragStart = null;     // { x, y, at }

    function getInitialLang() {
        try {
            const q = new URLSearchParams(window.location.search).get("lang");
            if (q === "en" || q === "de") { applyLangMeta(q); return q; }
            const stored = window.localStorage.getItem("ll_lang");
            if (stored === "en" || stored === "de") { applyLangMeta(stored); return stored; }
        } catch { /* ignore */ }
        applyLangMeta("de");
        return "de";
    }

    function applyLangMeta(code) {
        document.documentElement.lang = code;
        document.title = code === "de"
            ? "Lantern Lane Nr. 14 — Koop-Geisterjagd"
            : "Lantern Lane No. 14 — Co-op Ghost Mystery";
    }

    function setLangPref(code) {
        const norm = code === "en" ? "en" : "de";
        try { window.localStorage.setItem("ll_lang", norm); } catch { /* ignore */ }
        applyLangMeta(norm);
        return norm;
    }

    function isTouchPreferred() {
        try {
            if (window.matchMedia && window.matchMedia("(pointer: coarse)").matches) return true;
        } catch { /* ignore */ }
        if ((navigator.maxTouchPoints || 0) > 1) return true; // catches iPadOS desktop-mode Safari ("Macintosh")
        if ("ontouchstart" in window) return true;
        return /iPad|iPhone|iPod|Android/i.test(navigator.userAgent || "");
    }

    function setMode(mode) {
        state.mode = (mode === "p1" || mode === "coop") ? mode : "p0";
        clearAllInputs();
    }

    function clearAllInputs() {
        activeSticks.clear();
        activeHolds.clear();
        activePressedBtns.clear();
        canvasDragKey = null;
        canvasDragClient = null;
        state.p0mx = 0; state.p0my = 0; state.p0Run = false;
        state.p1mx = 0; state.p1my = 0; state.p1Run = false;
        document.querySelectorAll(".ll-stick-zone.active").forEach(z => z.classList.remove("active"));
        document.querySelectorAll(".ll-stick-knob").forEach(k => k.style.transform = "translate(0px, 0px)");
        document.querySelectorAll("[data-ll-hold].pressed,[data-ll-act].pressed").forEach(b => b.classList.remove("pressed"));
    }

    function updateStickVec(entry, clientX, clientY) {
        const { zone, knob, playerIdx } = entry;
        const rect = zone.getBoundingClientRect();
        const maxR = Math.max(24, rect.width * 0.40);
        const dx = clientX - (rect.left + rect.width * 0.5);
        const dy = clientY - (rect.top + rect.height * 0.5);
        const dist = Math.hypot(dx, dy);
        const clamped = Math.min(dist, maxR);
        const nx = dist > 5 ? (dx / dist) * (clamped / maxR) : 0;
        const ny = dist > 5 ? (dy / dist) * (clamped / maxR) : 0;

        if (knob) {
            const px = dist > 5 ? (dx / dist) * clamped : 0;
            const py = dist > 5 ? (dy / dist) * clamped : 0;
            knob.style.transform = `translate(${px.toFixed(1)}px, ${py.toFixed(1)}px)`;
        }

        if (playerIdx === 0) {
            state.p0mx = nx;
            state.p0my = -ny; // world +Y is up, screen +Y is down
            if (Math.hypot(nx, ny) > 0.2) { state.p0ax = nx; state.p0ay = -ny; }
        } else {
            state.p1mx = nx;
            state.p1my = -ny;
            if (Math.hypot(nx, ny) > 0.2) { state.p1ax = nx; state.p1ay = -ny; }
        }
    }

    function releaseStick(key) {
        const entry = activeSticks.get(key);
        if (!entry) return;
        activeSticks.delete(key);
        entry.zone.classList.remove("active");
        if (entry.knob) entry.knob.style.transform = "translate(0px, 0px)";
        if (entry.playerIdx === 0) { state.p0mx = 0; state.p0my = 0; }
        else { state.p1mx = 0; state.p1my = 0; }
    }

    const activePressedBtns = new Map(); // key -> btn (for [data-ll-act] visual feedback)

    function handleStart(key, target, clientX, clientY, isTouchLike, preventFn) {
        if (!target || !target.closest) return;

        // 1. Virtual joystick (accept touching anywhere on .ll-stick-wrap too for generous thumb target!)
        const stickWrap = target.closest(".ll-stick-wrap");
        const zone = stickWrap ? stickWrap.querySelector(".ll-stick-zone") : target.closest(".ll-stick-zone");
        if (zone) {
            if (preventFn) preventFn();
            window.LanternAudio?.unlock();
            const playerIdx = zone.id === "stick-p1" ? 1 : 0;
            const entry = { zone, knob: zone.querySelector(".ll-stick-knob"), playerIdx };
            activeSticks.set(key, entry);
            zone.classList.add("active");
            updateStickVec(entry, clientX, clientY);
            return;
        }

        // 2. Virtual action / hold buttons
        const btn = target.closest("[data-ll-act],[data-ll-hold]");
        if (btn) {
            if (preventFn) preventFn();
            window.LanternAudio?.unlock();
            btn.classList.add("pressed");
            activePressedBtns.set(key, btn);
            const act = btn.getAttribute("data-ll-act");
            const hold = btn.getAttribute("data-ll-hold");
            if (act === "sneak") {
                const on = toggleSneak();
                btn.classList.toggle("toggled", on);
            } else if (act === "ping") {
                window.LanternLaneApp?.dropPing?.(state.mode === "p1" ? 1 : 0);
            } else if (act) {
                press(act);
            }
            if (hold) {
                activeHolds.set(key, { btn, hold });
                setHold(hold, true);
            }
            return;
        }

        // 3. Direct touch/drag on #game-canvas: aim (always) + walk toward finger in single-player L/T mode!
        if (isTouchLike && target.id === "game-canvas") {
            if (preventFn) preventFn();
            window.LanternAudio?.unlock();
            canvasDragKey = key;
            canvasDragClient = { x: clientX, y: clientY };
            canvasDragStart = { x: clientX, y: clientY, at: performance.now() };
        }
    }

    function handleMove(key, clientX, clientY, preventFn) {
        const entry = activeSticks.get(key);
        if (entry) {
            if (preventFn) preventFn();
            updateStickVec(entry, clientX, clientY);
            return;
        }
        if (canvasDragKey === key) {
            if (preventFn) preventFn();
            canvasDragClient = { x: clientX, y: clientY };
        }
    }

    function handleEnd(key) {
        if (activeSticks.has(key)) {
            releaseStick(key);
        }
        const pressedBtn = activePressedBtns.get(key);
        if (pressedBtn) {
            pressedBtn.classList.remove("pressed");
            activePressedBtns.delete(key);
        }
        const holdEntry = activeHolds.get(key);
        if (holdEntry) {
            holdEntry.btn.classList.remove("pressed");
            setHold(holdEntry.hold, false);
            activeHolds.delete(key);
        }
        if (canvasDragKey === key) {
            if (canvasDragStart && canvasDragClient && state.mode !== "coop") {
                const moved = Math.hypot(canvasDragClient.x - canvasDragStart.x, canvasDragClient.y - canvasDragStart.y);
                const elapsed = performance.now() - canvasDragStart.at;
                if (moved < 14 && elapsed < 320) {
                    const pIdx = state.mode === "p1" ? 1 : 0;
                    window.LanternLaneApp?.handleCanvasTap?.(canvasDragClient.x, canvasDragClient.y, pIdx);
                }
            }
            canvasDragKey = null;
            canvasDragClient = null;
            canvasDragStart = null;
        }
    }

    function onPointerDown(e) {
        // Deduplicate: on touch-capable browsers (Safari/iPadOS/Android), handle touch via Touch Events only.
        if (e.pointerType === "touch" && (useTouchFallback || "ontouchstart" in window)) return;
        const isTouchLike = e.pointerType === "touch" || e.pointerType === "pen";
        handleStart("p" + e.pointerId, e.target, e.clientX, e.clientY, isTouchLike, () => e.preventDefault());
    }
    function onPointerMove(e) {
        if (e.pointerType === "touch" && (useTouchFallback || "ontouchstart" in window)) return;
        handleMove("p" + e.pointerId, e.clientX, e.clientY, () => e.preventDefault());
    }
    function onPointerUp(e) {
        handleEnd("p" + e.pointerId);
    }

    function onTouchStart(e) {
        useTouchFallback = true; // prefer native Touch Events on Safari/iOS when present
        for (const t of Array.from(e.changedTouches)) {
            handleStart("t" + t.identifier, t.target, t.clientX, t.clientY, true, () => e.preventDefault());
        }
    }
    function onTouchMove(e) {
        for (const t of Array.from(e.changedTouches)) {
            handleMove("t" + t.identifier, t.clientX, t.clientY, () => e.preventDefault());
        }
    }
    function onTouchEnd(e) {
        for (const t of Array.from(e.changedTouches)) {
            handleEnd("t" + t.identifier);
        }
    }

    function install() {
        if (installed) return;
        installed = true;
        document.addEventListener("pointerdown", onPointerDown, { passive: false });
        document.addEventListener("pointermove", onPointerMove, { passive: false });
        document.addEventListener("pointerup", onPointerUp, { passive: true });
        document.addEventListener("pointercancel", onPointerUp, { passive: true });
        document.addEventListener("touchstart", onTouchStart, { passive: false });
        document.addEventListener("touchmove", onTouchMove, { passive: false });
        document.addEventListener("touchend", onTouchEnd, { passive: true });
        document.addEventListener("touchcancel", onTouchEnd, { passive: true });
        window.addEventListener("blur", clearAllInputs);
    }

    function uninstall() {
        if (!installed) return;
        installed = false;
        clearAllInputs();
        document.removeEventListener("pointerdown", onPointerDown);
        document.removeEventListener("pointermove", onPointerMove);
        document.removeEventListener("pointerup", onPointerUp);
        document.removeEventListener("pointercancel", onPointerUp);
        document.removeEventListener("touchstart", onTouchStart);
        document.removeEventListener("touchmove", onTouchMove);
        document.removeEventListener("touchend", onTouchEnd);
        document.removeEventListener("touchcancel", onTouchEnd);
        window.removeEventListener("blur", clearAllInputs);
    }

    function setWorldContext(canvas, staticData, frame) {
        ctxCanvas = canvas;
        ctxStatic = staticData;
        ctxFrame = frame;
    }

    function press(action) {
        window.LanternAudio?.unlock();
        if (action in state.queue) state.queue[action] = true;
    }

    function setHold(name, down) {
        window.LanternAudio?.unlock();
        if (name === "p0Run") state.p0Run = !!down;
        if (name === "p1Run") state.p1Run = !!down;
    }

    function toggleSneak() {
        window.LanternAudio?.unlock();
        state.p0Sneak = !state.p0Sneak;
        return state.p0Sneak;
    }

    function consume() {
        let p0mx = state.p0mx, p0my = state.p0my, p0ax = state.p0ax, p0ay = state.p0ay;
        let p1mx = state.p1mx, p1my = state.p1my, p1ax = state.p1ax, p1ay = state.p1ay;

        // Direct touch/drag on canvas walks the active player toward the finger in L/T mode!
        if (canvasDragClient && ctxCanvas && ctxStatic && ctxFrame?.players && window.LanternRenderer) {
            const world = window.LanternRenderer.screenToWorld(ctxCanvas, ctxStatic, canvasDragClient.x, canvasDragClient.y);
            if (world) {
                const targetIdx = state.mode === "p1" ? 1 : 0;
                const pl = ctxFrame.players[targetIdx];
                if (pl) {
                    const dx = world[0] - pl.x;
                    const dy = world[1] - pl.y;
                    const d = Math.hypot(dx, dy);
                    if (d > 0.25) {
                        const ux = dx / d, uy = dy / d;
                        if (targetIdx === 0) {
                            p0ax = ux; p0ay = uy;
                            if (state.mode !== "coop" && Math.hypot(p0mx, p0my) < 0.1 && d > 0.38) {
                                const spd = Math.min(1.0, d / 1.1);
                                p0mx = ux * spd; p0my = uy * spd;
                            }
                        } else {
                            p1ax = ux; p1ay = uy;
                            if (Math.hypot(p1mx, p1my) < 0.1 && d > 0.38) {
                                const spd = Math.min(1.0, d / 1.1);
                                p1mx = ux * spd; p1my = uy * spd;
                            }
                        }
                    }
                }
            }
        }

        const q = state.queue;
        const out = {
            p0mx, p0my, p0ax, p0ay, p0Sneak: state.p0Sneak, p0Run: state.p0Run,
            p1mx, p1my, p1ax, p1ay, p1Run: state.p1Run,
            p0i: q.p0i, p0l: q.p0l, p0uv: q.p0uv,
            p1i: q.p1i, p1l: q.p1l, p1salt: q.p1salt, p1trap: q.p1trap, p1music: q.p1music, p1drop: q.p1drop
        };
        state.queue = { p0i: false, p0l: false, p0uv: false, p1i: false, p1l: false, p1salt: false, p1trap: false, p1music: false, p1drop: false };
        return out;
    }

    // Back-compat no-ops so any stale call doesn't error.
    return {
        getInitialLang,
        setLangPref,
        isTouchPreferred,
        setMode,
        install,
        uninstall,
        setWorldContext,
        clearAllInputs,
        attachStick: () => {},
        detachStick: () => {},
        detachAllSticks: clearAllInputs,
        attachCanvas: () => {},
        detachCanvas: () => {},
        bindLayer: () => {},
        unbindLayer: clearAllInputs,
        press,
        setHold,
        toggleSneak,
        consume
    };
})();
