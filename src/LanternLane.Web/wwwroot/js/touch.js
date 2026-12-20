// Multi-touch virtual joystick, action buttons, direct canvas touch-aim, and language preference helper.
// Designed for iPad Safari (iPadOS) & tablets: tracks pointerId independently so two players can share one screen.
window.LanternTouch = (() => {
    const state = {
        p0mx: 0, p0my: 0, p0ax: 0, p0ay: 0, p0Sneak: false, p0Run: false,
        p1mx: 0, p1my: 0, p1ax: 0, p1ay: 0, p1Run: false,
        queue: { p0i: false, p0l: false, p0uv: false, p1i: false, p1l: false, p1salt: false, p1trap: false, p1music: false }
    };

    const stickCleanups = new Map();
    let canvasCleanup = null;

    function getInitialLang() {
        try {
            const q = new URLSearchParams(window.location.search).get("lang");
            if (q === "en" || q === "de") {
                applyLangMeta(q);
                return q;
            }
            const stored = window.localStorage.getItem("ll_lang");
            if (stored === "en" || stored === "de") {
                applyLangMeta(stored);
                return stored;
            }
        } catch { /* ignore storage restrictions */ }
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
        return (navigator.maxTouchPoints || 0) > 0 || ("ontouchstart" in window);
    }

    function attachStick(elementId, playerIdx) {
        detachStick(elementId);
        const zone = document.getElementById(elementId);
        if (!zone) return;
        const knob = zone.querySelector(".ll-stick-knob");
        let activePtr = null;

        function setVec(dx, dy) {
            const rect = zone.getBoundingClientRect();
            const maxR = Math.max(24, rect.width * 0.38);
            const dist = Math.hypot(dx, dy);
            const clamped = Math.min(dist, maxR);
            const nx = dist > 4 ? (dx / dist) * (clamped / maxR) : 0;
            const ny = dist > 4 ? (dy / dist) * (clamped / maxR) : 0;

            if (knob) {
                const px = dist > 4 ? (dx / dist) * clamped : 0;
                const py = dist > 4 ? (dy / dist) * clamped : 0;
                knob.style.transform = `translate(${px.toFixed(1)}px, ${py.toFixed(1)}px)`;
            }

            if (playerIdx === 0) {
                state.p0mx = nx;
                state.p0my = -ny; // world +Y is up, screen +Y is down
                if (Math.hypot(nx, ny) > 0.25) {
                    state.p0ax = nx;
                    state.p0ay = -ny;
                }
            } else {
                state.p1mx = nx;
                state.p1my = -ny;
                if (Math.hypot(nx, ny) > 0.25) {
                    state.p1ax = nx;
                    state.p1ay = -ny;
                }
            }
        }

        function reset() {
            activePtr = null;
            zone.classList.remove("active");
            if (knob) knob.style.transform = "translate(0px, 0px)";
            if (playerIdx === 0) { state.p0mx = 0; state.p0my = 0; }
            else { state.p1mx = 0; state.p1my = 0; }
        }

        function onDown(e) {
            if (activePtr !== null) return;
            e.preventDefault();
            e.stopPropagation();
            window.LanternAudio?.unlock();
            activePtr = e.pointerId;
            zone.classList.add("active");
            try { zone.setPointerCapture(e.pointerId); } catch { /* ignore */ }
            const rect = zone.getBoundingClientRect();
            setVec(e.clientX - (rect.left + rect.width / 2), e.clientY - (rect.top + rect.height / 2));
        }

        function onMove(e) {
            if (e.pointerId !== activePtr) return;
            e.preventDefault();
            const rect = zone.getBoundingClientRect();
            setVec(e.clientX - (rect.left + rect.width / 2), e.clientY - (rect.top + rect.height / 2));
        }

        function onUp(e) {
            if (e.pointerId !== activePtr) return;
            e.preventDefault();
            reset();
        }

        zone.addEventListener("pointerdown", onDown, { passive: false });
        zone.addEventListener("pointermove", onMove, { passive: false });
        zone.addEventListener("pointerup", onUp, { passive: false });
        zone.addEventListener("pointercancel", onUp, { passive: false });
        stickCleanups.set(elementId, () => {
            zone.removeEventListener("pointerdown", onDown);
            zone.removeEventListener("pointermove", onMove);
            zone.removeEventListener("pointerup", onUp);
            zone.removeEventListener("pointercancel", onUp);
            reset();
        });
    }

    function detachStick(elementId) {
        const fn = stickCleanups.get(elementId);
        if (fn) { fn(); stickCleanups.delete(elementId); }
    }

    function detachAllSticks() {
        for (const fn of stickCleanups.values()) fn();
        stickCleanups.clear();
    }

    function attachCanvas(canvas, onWorldAim) {
        detachCanvas();
        if (!canvas) return;
        let aimPtr = null;

        function onDown(e) {
            if (e.pointerType !== "touch" && e.pointerType !== "pen") return;
            e.preventDefault();
            window.LanternAudio?.unlock();
            aimPtr = e.pointerId;
            try { canvas.setPointerCapture(e.pointerId); } catch { /* ignore */ }
            onWorldAim(e.clientX, e.clientY);
        }

        function onMove(e) {
            if (e.pointerId !== aimPtr) return;
            e.preventDefault();
            onWorldAim(e.clientX, e.clientY);
        }

        function onUp(e) {
            if (e.pointerId !== aimPtr) return;
            aimPtr = null;
        }

        canvas.addEventListener("pointerdown", onDown, { passive: false });
        canvas.addEventListener("pointermove", onMove, { passive: false });
        canvas.addEventListener("pointerup", onUp);
        canvas.addEventListener("pointercancel", onUp);
        canvasCleanup = () => {
            canvas.removeEventListener("pointerdown", onDown);
            canvas.removeEventListener("pointermove", onMove);
            canvas.removeEventListener("pointerup", onUp);
            canvas.removeEventListener("pointercancel", onUp);
        };
    }

    function detachCanvas() {
        if (canvasCleanup) { canvasCleanup(); canvasCleanup = null; }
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

    let layerCleanup = null;

    function bindLayer(elementId) {
        unbindLayer();
        const layer = document.getElementById(elementId);
        if (!layer) return;
        const activeHolds = new Map();

        function onDown(e) {
            const btn = e.target.closest?.("[data-ll-act],[data-ll-hold]");
            if (!btn) return;
            e.preventDefault();
            e.stopPropagation();
            btn.classList.add("pressed");
            const act = btn.getAttribute("data-ll-act");
            const hold = btn.getAttribute("data-ll-hold");
            if (act === "sneak") {
                const on = toggleSneak();
                btn.classList.toggle("toggled", on);
            } else if (act) {
                press(act);
            }
            if (hold) {
                activeHolds.set(e.pointerId, { btn, hold });
                setHold(hold, true);
                try { btn.setPointerCapture(e.pointerId); } catch { /* ignore */ }
            }
        }

        function onUp(e) {
            const btn = e.target.closest?.("[data-ll-act],[data-ll-hold]");
            if (btn) btn.classList.remove("pressed");
            const entry = activeHolds.get(e.pointerId);
            if (entry) {
                entry.btn.classList.remove("pressed");
                setHold(entry.hold, false);
                activeHolds.delete(e.pointerId);
            }
        }

        layer.addEventListener("pointerdown", onDown, { passive: false });
        layer.addEventListener("pointerup", onUp);
        layer.addEventListener("pointercancel", onUp);
        layerCleanup = () => {
            layer.removeEventListener("pointerdown", onDown);
            layer.removeEventListener("pointerup", onUp);
            layer.removeEventListener("pointercancel", onUp);
            for (const { hold, btn } of activeHolds.values()) {
                setHold(hold, false);
                btn.classList.remove("pressed");
            }
            activeHolds.clear();
        };
    }

    function unbindLayer() {
        if (layerCleanup) { layerCleanup(); layerCleanup = null; }
    }

    function consume() {
        const q = state.queue;
        const out = {
            p0mx: state.p0mx, p0my: state.p0my, p0ax: state.p0ax, p0ay: state.p0ay,
            p0Sneak: state.p0Sneak, p0Run: state.p0Run,
            p1mx: state.p1mx, p1my: state.p1my, p1ax: state.p1ax, p1ay: state.p1ay,
            p1Run: state.p1Run,
            p0i: q.p0i, p0l: q.p0l, p0uv: q.p0uv,
            p1i: q.p1i, p1l: q.p1l, p1salt: q.p1salt, p1trap: q.p1trap, p1music: q.p1music
        };
        state.queue = { p0i: false, p0l: false, p0uv: false, p1i: false, p1l: false, p1salt: false, p1trap: false, p1music: false };
        return out;
    }

    return {
        getInitialLang,
        setLangPref,
        isTouchPreferred,
        attachStick,
        detachStick,
        detachAllSticks,
        attachCanvas,
        detachCanvas,
        bindLayer,
        unbindLayer,
        press,
        setHold,
        toggleSneak,
        consume
    };
})();
