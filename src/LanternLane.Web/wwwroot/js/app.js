window.LanternLaneApp = (() => {
    let dotNetRef = null;
    let canvas = null;
    let rafId = 0;
    let running = false;
    let lastTime = 0;
    let staticData = null;
    let lastFrame = null;
    let busy = false;

    const keys = new Set();
    let queuedP0Interact = false;
    let queuedP0Light = false;
    let queuedP1Interact = false;
    let queuedP1Light = false;
    let prevPadState = [{ a: false, b: false, back: false, start: false }, { a: false, b: false, back: false, start: false }];
    let mouseWorld = null;
    let lastPadLabel = "";

    function onKeyDown(e) {
        if (["ArrowUp", "ArrowDown", "ArrowLeft", "ArrowRight", "Tab", "Space"].includes(e.code)) {
            e.preventDefault();
        }
        window.LanternAudio.unlock();
        if (!e.repeat) {
            if (e.code === "KeyE") queuedP0Interact = true;
            if (e.code === "KeyF") queuedP0Light = true;
            if (e.code === "Enter") queuedP1Interact = true;
            if (e.code === "ShiftRight" || e.code === "ShiftLeft") queuedP1Light = true;
            if (e.code === "Tab" && dotNetRef) dotNetRef.invokeMethodAsync("ToggleNavDebug");
            if (e.code === "KeyR" && dotNetRef) dotNetRef.invokeMethodAsync("ResetGame");
        }
        keys.add(e.code);
    }

    function onKeyUp(e) {
        keys.delete(e.code);
    }

    function onMouseMove(e) {
        if (!canvas || !staticData) return;
        mouseWorld = window.LanternRenderer.screenToWorld(canvas, staticData, e.clientX, e.clientY);
    }

    function onMouseDown() {
        window.LanternAudio.unlock();
    }

    function readInputs() {
        const pads = navigator.getGamepads ? Array.from(navigator.getGamepads()).filter(Boolean) : [];
        const padLabel = pads.length === 0
            ? "No gamepads · Keyboard + Mouse ready"
            : `${pads.length} gamepad${pads.length > 1 ? "s" : ""} connected`;
        if (padLabel !== lastPadLabel) {
            lastPadLabel = padLabel;
            const el = document.getElementById("hud-pads");
            if (el) el.textContent = padLabel;
        }

        function pollPad(idx) {
            const p = pads[idx];
            if (!p) return { mx: 0, my: 0, ax: 0, ay: 0, a: false, b: false, back: false, start: false };
            const dz = 0.22;
            let mx = Math.abs(p.axes[0] || 0) > dz ? p.axes[0] : 0;
            let my = Math.abs(p.axes[1] || 0) > dz ? -(p.axes[1]) : 0;
            let ax = Math.abs(p.axes[2] || 0) > dz ? p.axes[2] : 0;
            let ay = Math.abs(p.axes[3] || 0) > dz ? -(p.axes[3]) : 0;
            const aNow = !!(p.buttons[0] && p.buttons[0].pressed);
            const bNow = !!(p.buttons[1] && p.buttons[1].pressed);
            const backNow = !!(p.buttons[8] && p.buttons[8].pressed);
            const startNow = !!(p.buttons[9] && p.buttons[9].pressed);
            const prev = prevPadState[idx];
            const res = {
                mx, my, ax, ay,
                a: aNow && !prev.a,
                b: bNow && !prev.b,
                back: backNow && !prev.back,
                start: startNow && !prev.start
            };
            prevPadState[idx] = { a: aNow, b: bNow, back: backNow, start: startNow };
            return res;
        }

        const gp0 = pollPad(0);
        const gp1 = pollPad(1);

        if ((gp0.back || gp1.back) && dotNetRef) dotNetRef.invokeMethodAsync("ToggleNavDebug");
        if ((gp0.start || gp1.start) && dotNetRef) dotNetRef.invokeMethodAsync("ResetGame");

        let p0mx = gp0.mx + (keys.has("KeyD") ? 1 : 0) - (keys.has("KeyA") ? 1 : 0);
        let p0my = gp0.my + (keys.has("KeyW") ? 1 : 0) - (keys.has("KeyS") ? 1 : 0);
        let p0ax = gp0.ax;
        let p0ay = gp0.ay;
        if (Math.hypot(p0ax, p0ay) < 0.1 && mouseWorld && lastFrame && lastFrame.players && lastFrame.players[0]) {
            const dx = mouseWorld[0] - lastFrame.players[0].x;
            const dy = mouseWorld[1] - lastFrame.players[0].y;
            const d = Math.hypot(dx, dy);
            if (d > 0.25) { p0ax = dx / d; p0ay = dy / d; }
        }

        let p1mx = gp1.mx + (keys.has("ArrowRight") ? 1 : 0) - (keys.has("ArrowLeft") ? 1 : 0);
        let p1my = gp1.my + (keys.has("ArrowUp") ? 1 : 0) - (keys.has("ArrowDown") ? 1 : 0);

        const p0i = queuedP0Interact || gp0.a;
        const p0l = queuedP0Light || gp0.b;
        const p1i = queuedP1Interact || gp1.a;
        const p1l = queuedP1Light || gp1.b;
        queuedP0Interact = queuedP0Light = queuedP1Interact = queuedP1Light = false;

        return [p0mx, p0my, p0ax, p0ay, p0i, p0l, p1mx, p1my, gp1.ax, gp1.ay, p1i, p1l];
    }

    function updateHud(frame) {
        const set = (id, txt) => { const el = document.getElementById(id); if (el) el.textContent = txt; };
        set("hud-clues", String(frame.evidenceCount));
        set("hud-nav", `v${frame.navMeshVersion} · ${frame.navMeshTriangleCount}t`);
        set("hud-resets", String(frame.scareResets));
        const pct = Math.round(frame.scareMeter * 100);
        set("hud-scare-pct", `${pct}%`);
        const fill = document.getElementById("hud-scare-fill");
        if (fill) fill.style.width = `${pct}%`;
        if (frame.eventMessage) set("hud-toast", frame.eventMessage);
        const navBtn = document.getElementById("btn-nav");
        if (navBtn) navBtn.classList.toggle("active", !!frame.showNavDebug);
    }

    async function loop(now) {
        if (!running) return;
        const dt = Math.min(0.05, Math.max(0.001, (now - lastTime) * 0.001));
        lastTime = now;

        if (!busy && dotNetRef) {
            busy = true;
            try {
                const args = readInputs();
                const json = await dotNetRef.invokeMethodAsync("StepFrame", dt, ...args);
                const frame = JSON.parse(json);
                if (frame.staticData) staticData = frame.staticData;
                lastFrame = frame;
                if (frame.eventKind) window.LanternAudio.playEvent(frame.eventKind);
                updateHud(frame);
                window.LanternRenderer.drawFrame(canvas, staticData, frame);
            } catch (err) {
                console.error("LanternLane frame error:", err);
            } finally {
                busy = false;
            }
        } else if (staticData && lastFrame) {
            window.LanternRenderer.drawFrame(canvas, staticData, lastFrame);
        }

        rafId = requestAnimationFrame(loop);
    }

    return {
        start: (ref, canvasId) => {
            dotNetRef = ref;
            canvas = document.getElementById(canvasId);
            running = true;
            lastTime = performance.now();
            window.addEventListener("keydown", onKeyDown, { passive: false });
            window.addEventListener("keyup", onKeyUp);
            canvas.addEventListener("mousemove", onMouseMove);
            canvas.addEventListener("mousedown", onMouseDown);
            rafId = requestAnimationFrame(loop);
        },
        stop: () => {
            running = false;
            if (rafId) cancelAnimationFrame(rafId);
            window.removeEventListener("keydown", onKeyDown);
            window.removeEventListener("keyup", onKeyUp);
            if (canvas) {
                canvas.removeEventListener("mousemove", onMouseMove);
                canvas.removeEventListener("mousedown", onMouseDown);
            }
        },
        reset: () => dotNetRef && dotNetRef.invokeMethodAsync("ResetGame"),
        toggleNav: () => dotNetRef && dotNetRef.invokeMethodAsync("ToggleNavDebug"),
        loadScenario: (name) => {
            mouseWorld = null;
            if (dotNetRef) dotNetRef.invokeMethodAsync("LoadScenario", name);
        },
        setMuted: (m) => window.LanternAudio.setMuted(m)
    };
})();
