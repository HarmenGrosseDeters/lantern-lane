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
    let q = { p0i: false, p0l: false, p0uv: false, p1i: false, p1l: false, p1salt: false, p1trap: false, p1music: false };
    let prevPads = [
        { a: false, b: false, x: false, y: false, rb: false, back: false, start: false },
        { a: false, b: false, x: false, y: false, rb: false, back: false, start: false }
    ];
    let mouseWorld = null;
    let mouseMovedAt = 0;
    let mousePath = [];
    let mouseGoal = null;
    let mouseGoalSetAt = 0;
    let mouseDragging = false;
    let lastPathQueryAt = 0;
    let lastPadLabel = "";
    let lastNbKey = "";
    let lastScareResets = 0;
    let paused = false;
    let currentLang = "de";

    function onKeyDown(e) {
        if (["ArrowUp", "ArrowDown", "ArrowLeft", "ArrowRight", "Tab", "Space"].includes(e.code))
            e.preventDefault();
        if (e.code === "Enter" && !e.target?.closest?.(".ll-notebook-card, .ll-help-card, .ll-victory-card, input, textarea, select"))
            e.preventDefault();
        window.LanternAudio.unlock();
        if (!e.repeat) {
            if (e.code === "KeyE") q.p0i = true;
            if (e.code === "KeyF") q.p0l = true;
            if (e.code === "KeyQ") q.p0uv = true;
            if (e.code === "Enter") q.p1i = true;
            if (e.code === "ShiftRight") q.p1l = true;
            if (e.code === "KeyV") q.p1salt = true;
            if (e.code === "KeyG") q.p1trap = true;
            if (e.code === "KeyM") q.p1music = true;
            if (e.code === "Tab" && dotNetRef) dotNetRef.invokeMethodAsync("ToggleNavDebug");
            if (e.code === "KeyR" && dotNetRef) dotNetRef.invokeMethodAsync("ResetGame");
            if (e.code === "KeyN") {
                const btn = document.querySelector(".ll-note-btn");
                if (btn) btn.click();
            }
        }
        keys.add(e.code);
    }

    function onKeyUp(e) { keys.delete(e.code); }

    async function requestMousePath(wx, wy) {
        if (!dotNetRef || !staticData) return;
        const clampedX = Math.max(0.5, Math.min(staticData.width - 0.5, wx));
        const clampedY = Math.max(0.5, Math.min(staticData.height - 0.5, wy));
        mouseGoal = [clampedX, clampedY];
        mouseGoalSetAt = performance.now();
        try {
            const json = await dotNetRef.invokeMethodAsync("FindPlayerPathJson", 0, clampedX, clampedY);
            const pts = JSON.parse(json);
            if (Array.isArray(pts) && pts.length > 0 && mouseGoal) {
                mousePath = pts;
            }
        } catch {
            mousePath = [[clampedX, clampedY]];
        }
    }

    function onMouseMove(e) {
        if (!canvas || !staticData) return;
        mouseWorld = window.LanternRenderer.screenToWorld(canvas, staticData, e.clientX, e.clientY);
        mouseMovedAt = performance.now();
        if (mouseDragging && mouseWorld && performance.now() - lastPathQueryAt > 140) {
            lastPathQueryAt = performance.now();
            requestMousePath(mouseWorld[0], mouseWorld[1]);
        }
    }

    function onMouseDown(e) {
        window.LanternAudio.unlock();
        if (!canvas || !staticData) return;
        if (e.button === 2) {
            q.p0i = true; // Right-click interacts for Lighter (door, hiding, mirror, book, fuse, painting)
            return;
        }
        if (e.button !== 0) return;
        const world = window.LanternRenderer.screenToWorld(canvas, staticData, e.clientX, e.clientY);
        if (!world) return;
        mouseWorld = world;
        mouseMovedAt = performance.now();
        mouseDragging = true;
        lastPathQueryAt = performance.now();
        requestMousePath(world[0], world[1]);
    }

    function onMouseUp() { mouseDragging = false; }

    function onDblClick() {
        window.LanternAudio.unlock();
        q.p0i = true;
    }

    function onContextMenu(e) { e.preventDefault(); }

    function readInputs() {
        const pads = navigator.getGamepads ? Array.from(navigator.getGamepads()).filter(Boolean) : [];
        const touchOn = window.LanternTouch?.isTouchPreferred();
        const padLabel = pads.length === 0
            ? (currentLang === "de"
                ? (touchOn ? "Touch + Tastatur bereit" : "Keine Gamepads · Tastatur + Maus bereit")
                : (touchOn ? "Touch + Keyboard ready" : "No gamepads · Keyboard + Mouse ready"))
            : (currentLang === "de"
                ? `${pads.length} Gamepad${pads.length > 1 ? "s" : ""} verbunden`
                : `${pads.length} gamepad${pads.length > 1 ? "s" : ""} connected`);
        if (padLabel !== lastPadLabel) {
            lastPadLabel = padLabel;
            const el = document.getElementById("hud-pads");
            if (el) el.textContent = padLabel;
        }

        function pollPad(idx) {
            const p = pads[idx];
            if (!p) return { mx: 0, my: 0, ax: 0, ay: 0, a: false, b: false, x: false, y: false, rb: false, back: false, start: false };
            const dz = 0.22;
            const btn = (i) => !!(p.buttons[i] && p.buttons[i].pressed);
            const cur = { a: btn(0), b: btn(1), x: btn(2), y: btn(3), rb: btn(5), back: btn(8), start: btn(9) };
            const prev = prevPads[idx];
            prevPads[idx] = cur;
            return {
                mx: Math.abs(p.axes[0] || 0) > dz ? p.axes[0] : 0,
                my: Math.abs(p.axes[1] || 0) > dz ? -(p.axes[1]) : 0,
                ax: Math.abs(p.axes[2] || 0) > dz ? p.axes[2] : 0,
                ay: Math.abs(p.axes[3] || 0) > dz ? -(p.axes[3]) : 0,
                a: cur.a && !prev.a,
                b: cur.b && !prev.b,
                x: cur.x && !prev.x,
                y: cur.y && !prev.y,
                rb: cur.rb && !prev.rb,
                back: cur.back && !prev.back,
                start: cur.start && !prev.start
            };
        }

        const g0 = pollPad(0);
        const g1 = pollPad(1);
        const t = window.LanternTouch ? window.LanternTouch.consume() : {
            p0mx: 0, p0my: 0, p0ax: 0, p0ay: 0, p0Sneak: false, p0Run: false,
            p1mx: 0, p1my: 0, p1ax: 0, p1ay: 0, p1Run: false,
            p0i: false, p0l: false, p0uv: false, p1i: false, p1l: false, p1salt: false, p1trap: false, p1music: false
        };
        if ((g0.back || g1.back) && dotNetRef) dotNetRef.invokeMethodAsync("ToggleNavDebug");
        if ((g0.start || g1.start) && dotNetRef) dotNetRef.invokeMethodAsync("ResetGame");

        let p0mx = g0.mx + t.p0mx + (keys.has("KeyD") ? 1 : 0) - (keys.has("KeyA") ? 1 : 0);
        let p0my = g0.my + t.p0my + (keys.has("KeyW") ? 1 : 0) - (keys.has("KeyS") ? 1 : 0);
        if (Math.hypot(p0mx, p0my) > 0.05) {
            mousePath = [];
            mouseGoal = null;
        } else if (mouseGoal && lastFrame?.players?.[0]) {
            const p0 = lastFrame.players[0];
            if (performance.now() - mouseGoalSetAt > 10000) {
                mousePath = [];
                mouseGoal = null;
            } else {
                while (mousePath.length > 0 && Math.hypot(mousePath[0][0] - p0.x, mousePath[0][1] - p0.y) < 0.30) {
                    mousePath.shift();
                }
                const target = mousePath.length > 0 ? mousePath[0] : mouseGoal;
                const dx = target[0] - p0.x;
                const dy = target[1] - p0.y;
                const d = Math.hypot(dx, dy);
                if (d < 0.28 && mousePath.length === 0) {
                    mouseGoal = null;
                } else if (d > 0.05) {
                    p0mx = dx / d;
                    p0my = dy / d;
                }
            }
        }
        let p0ax = g0.ax, p0ay = g0.ay;
        if (Math.hypot(p0ax, p0ay) < 0.1 && Math.hypot(t.p0mx, t.p0my) > 0.2) {
            p0ax = t.p0ax; p0ay = t.p0ay;
        }
        const mouseFresh = mouseWorld && (performance.now() - mouseMovedAt < 3000);
        if (Math.hypot(p0ax, p0ay) < 0.1 && mouseFresh && lastFrame?.players?.[0]) {
            const dx = mouseWorld[0] - lastFrame.players[0].x;
            const dy = mouseWorld[1] - lastFrame.players[0].y;
            const d = Math.hypot(dx, dy);
            if (d > 0.25) { p0ax = dx / d; p0ay = dy / d; }
        }
        const p1mx = g1.mx + t.p1mx + (keys.has("ArrowRight") ? 1 : 0) - (keys.has("ArrowLeft") ? 1 : 0);
        const p1my = g1.my + t.p1my + (keys.has("ArrowUp") ? 1 : 0) - (keys.has("ArrowDown") ? 1 : 0);
        const p1ax = Math.hypot(g1.ax, g1.ay) > 0.1 ? g1.ax : t.p1ax;
        const p1ay = Math.hypot(g1.ax, g1.ay) > 0.1 ? g1.ay : t.p1ay;

        const out = [
            p0mx, p0my, p0ax, p0ay,
            q.p0i || g0.a || t.p0i, q.p0l || g0.b || t.p0l, q.p0uv || g0.x || t.p0uv,
            keys.has("KeyC") || t.p0Sneak, keys.has("ShiftLeft") || t.p0Run,
            p1mx, p1my, p1ax, p1ay,
            q.p1i || g1.a || t.p1i, q.p1l || g1.b || t.p1l, q.p1salt || g1.y || t.p1salt,
            q.p1trap || g1.x || t.p1trap, q.p1music || g1.rb || t.p1music, keys.has("Space") || t.p1Run
        ];
        q = { p0i: false, p0l: false, p0uv: false, p1i: false, p1l: false, p1salt: false, p1trap: false, p1music: false };
        return out;
    }

    function updateHud(frame) {
        const set = (id, txt) => { const el = document.getElementById(id); if (el) el.textContent = txt; };
        const p0 = frame.players[0], p1 = frame.players[1];
        const maxEmf = Math.max(p0.emf, p1.emf);
        const minTemp = Math.min(p0.tempC, p1.tempC);
        const minBat = Math.round(Math.min(p0.battery, p1.battery) * 100);

        set("hud-emf", String(maxEmf));
        const emfChip = document.getElementById("hud-emf")?.parentElement;
        if (emfChip) emfChip.classList.toggle("emf-hot", maxEmf >= 5);
        const emfDots = document.getElementById("hud-emf-dots");
        if (emfDots) {
            emfDots.innerHTML =
                (p0.emf >= 4 ? '<i class="ll-dot-l" title="L"></i>' : '') +
                (p1.emf >= 4 ? '<i class="ll-dot-t" title="T"></i>' : '');
        }

        set("hud-temp", `${minTemp.toFixed(1)}°C`);
        const tempChip = document.getElementById("hud-temp")?.parentElement;
        if (tempChip) tempChip.classList.toggle("cold-zone", minTemp <= 2.5);
        const tempDots = document.getElementById("hud-temp-dots");
        if (tempDots) {
            tempDots.innerHTML =
                (p0.tempC <= 3.0 ? '<i class="ll-dot-l" title="L"></i>' : '') +
                (p1.tempC <= 3.0 ? '<i class="ll-dot-t" title="T"></i>' : '');
        }

        const p1ActBtn = document.getElementById("btn-p1-act");
        if (p1ActBtn) {
            const isDe = frame.lang === "de";
            const pr = p1.prompt || "";
            const isPickup = /aufheben|pick up/i.test(pr);
            p1ActBtn.textContent = isPickup
                ? (isDe ? "Aufheb." : "Pick")
                : pr
                    ? (isDe ? "Aktion" : "Use")
                    : (isDe ? "Falle" : "Trap");
        }

        set("hud-bat", `${minBat}%`);
        set("hud-salt", String(frame.saltCharges));
        set("hud-nav", `v${frame.navMeshVersion} · ${frame.navMeshTriangleCount}t`);
        set("hud-clues", frame.difficulty === "detective"
            ? `${frame.notebook.checked.length}/3`
            : `${frame.notebook.discovered.length}/3`);
        const pct = Math.round(frame.scareMeter * 100);
        set("hud-scare-pct", `${pct}%`);
        const fill = document.getElementById("hud-scare-fill");
        if (fill) fill.style.width = `${pct}%`;
        if (frame.eventMessage) set("hud-toast", frame.eventMessage);
        const navBtn = document.getElementById("btn-nav");
        if (navBtn) navBtn.classList.toggle("active", !!frame.showNavDebug);

        // Sync Notebook DOM only when the modal is open AND its state changed (avoids 38 DOM writes/frame).
        const nbOpen = !!document.querySelector(".ll-notebook-card");
        if (!nbOpen) {
            lastNbKey = "";
        } else {
            const nbKey = [
                frame.lang,
                frame.notebook.selectedTrap,
                frame.trap.state,
                frame.notebook.discovered.join(","),
                frame.notebook.checked.join(","),
                (frame.notebook.ruledOut || []).join(","),
                frame.notebook.candidates.join(",")
            ].join("|");
            if (nbKey !== lastNbKey) {
                lastNbKey = nbKey;
                const disc = new Set(frame.notebook.discovered);
                const chkd = new Set(frame.notebook.checked);
                const ruled = new Set(frame.notebook.ruledOut || []);
                const cands = new Set(frame.notebook.candidates);
                document.querySelectorAll("[data-clue]").forEach(el => {
                    const id = el.getAttribute("data-clue");
                    el.classList.toggle("discovered", disc.has(id));
                    el.classList.toggle("checked", chkd.has(id));
                    el.classList.toggle("ruled-out", ruled.has(id));
                });
                document.querySelectorAll("[data-ghost]").forEach(el => {
                    const id = el.getAttribute("data-ghost");
                    el.classList.toggle("eliminated", !cands.has(id));
                    el.classList.toggle("unique-match", cands.size === 1 && cands.has(id));
                });
                document.querySelectorAll("[data-trap]").forEach(el => {
                    el.classList.toggle("selected-trap", el.getAttribute("data-trap") === frame.notebook.selectedTrap);
                });
                document.querySelectorAll("[data-card-clue]").forEach(el => {
                    const id = el.getAttribute("data-card-clue");
                    el.classList.toggle("discovered", disc.has(id));
                    el.classList.toggle("checked", chkd.has(id));
                    el.classList.toggle("ruled-out", ruled.has(id));
                });
                document.querySelectorAll("[data-equip-trap]").forEach(el => {
                    el.classList.toggle("equipped", el.getAttribute("data-equip-trap") === frame.notebook.selectedTrap);
                });
                const trapNote = document.getElementById("nb-trap-note");
                if (trapNote) {
                    trapNote.textContent = frame.trap.state === "Armed"
                        ? (frame.lang === "de" ? " · Erst aufheben zum Wechseln" : " · Pick up trap first to swap")
                        : "";
                }
            }
        }

        // Sync HTML Victory Modal & hide touch layer while caught
        const isCaught = frame.runStatus === "Caught";
        const stage = document.getElementById("game-stage");
        if (stage) stage.classList.toggle("victory-open", isCaught);
        const modal = document.getElementById("victory-modal");
        if (modal) {
            modal.classList.toggle("open", isCaught);
            if (isCaught) {
                const isDe = frame.lang === "de";
                set("victory-title", isDe ? `${frame.ghost.name} gefangen!` : `${frame.ghost.name} Caught!`);
                set("victory-sub", isDe
                    ? `Sitzt sicher ${frame.trap.inPhrase || frame.trap.name}!`
                    : `Safely caught ${frame.trap.inPhrase || frame.trap.name}!`);
                const secs = Math.max(0, Math.round(frame.time || 0));
                const mm = Math.floor(secs / 60);
                const ss = String(secs % 60).padStart(2, "0");
                set("vstat-time", `${mm}:${ss}`);
                set("vstat-resets", String(frame.scareResets ?? 0));
                const p = frame.puzzles || {};
                const solved = (p.fuseRepaired ? 1 : 0) + (p.paintingStraightened ? 1 : 0)
                    + (p.secretPassageOpen ? 1 : 0) + (p.uvLockRevealed ? 1 : 0);
                set("vstat-puzzles", `${solved}/4`);
            }
        }

        window.LanternAudio.tickEmf(maxEmf);
        window.LanternAudio.updateAmbience?.(frame);
    }

    async function loop(now) {
        if (!running) return;
        const dt = Math.min(0.05, Math.max(0.001, (now - lastTime) * 0.001));
        lastTime = now;

        if (!paused && !busy && dotNetRef) {
            busy = true;
            try {
                const args = readInputs();
                const json = await dotNetRef.invokeMethodAsync("StepFrame", dt, ...args);
                const frame = JSON.parse(json);
                if (frame.staticData) staticData = frame.staticData;
                if ((frame.scareResets ?? 0) > lastScareResets || frame.runStatus === "Caught") {
                    mousePath = [];
                    mouseGoal = null;
                }
                lastScareResets = frame.scareResets ?? 0;
                if (mouseGoal) frame.mouseGoal = { x: mouseGoal[0], y: mouseGoal[1] };
                lastFrame = frame;
                if (frame.eventKind) window.LanternAudio.playEvent(frame.eventKind);
                updateHud(frame);
                window.LanternTouch?.setWorldContext(canvas, staticData, frame);
                window.LanternRenderer.drawFrame(canvas, staticData, frame);
            } catch (err) {
                console.error("LanternLane frame error:", err);
            } finally {
                busy = false;
            }
        } else if (!paused && staticData && lastFrame) {
            window.LanternRenderer.drawFrame(canvas, staticData, lastFrame);
        }

        rafId = requestAnimationFrame(loop);
    }

    return {
        start: (ref, canvasId, langCode) => {
            dotNetRef = ref;
            canvas = document.getElementById(canvasId);
            currentLang = langCode === "en" ? "en" : "de";
            lastPadLabel = "";
            running = true;
            lastTime = performance.now();
            window.addEventListener("keydown", onKeyDown, { passive: false });
            window.addEventListener("keyup", onKeyUp);
            window.addEventListener("mouseup", onMouseUp);
            canvas.addEventListener("mousemove", onMouseMove);
            canvas.addEventListener("mousedown", onMouseDown);
            canvas.addEventListener("dblclick", onDblClick);
            canvas.addEventListener("contextmenu", onContextMenu);
            window.LanternTouch?.install();
            rafId = requestAnimationFrame(loop);
        },
        stop: () => {
            running = false;
            if (rafId) cancelAnimationFrame(rafId);
            window.removeEventListener("keydown", onKeyDown);
            window.removeEventListener("keyup", onKeyUp);
            window.removeEventListener("mouseup", onMouseUp);
            window.LanternTouch?.uninstall();
            if (canvas) {
                canvas.removeEventListener("mousemove", onMouseMove);
                canvas.removeEventListener("mousedown", onMouseDown);
                canvas.removeEventListener("dblclick", onDblClick);
                canvas.removeEventListener("contextmenu", onContextMenu);
            }
        },
        setLang: (code) => {
            currentLang = code === "en" ? "en" : "de";
            lastPadLabel = "";
            window.LanternTouch?.setLangPref(currentLang);
            if (dotNetRef) return dotNetRef.invokeMethodAsync("SetLanguage", currentLang);
        },
        getDebugState: () => {
            const p0 = lastFrame?.players?.[0], p1 = lastFrame?.players?.[1];
            return {
                p0x: p0?.x ?? 0, p0y: p0?.y ?? 0, p0Hidden: !!p0?.isHidden,
                p1x: p1?.x ?? 0, p1y: p1?.y ?? 0,
                runStatus: lastFrame?.runStatus ?? "",
                ghostState: lastFrame?.ghost?.state ?? "",
                trapState: lastFrame?.trap?.state ?? ""
            };
        },
        reset: () => {
            mousePath = [];
            mouseGoal = null;
            return dotNetRef && dotNetRef.invokeMethodAsync("ResetGame");
        },
        toggleNav: () => dotNetRef && dotNetRef.invokeMethodAsync("ToggleNavDebug"),
        toggleClue: (c) => dotNetRef && dotNetRef.invokeMethodAsync("ToggleClue", c),
        selectTrap: (t) => dotNetRef && dotNetRef.invokeMethodAsync("SelectTrap", t),
        setBuddyFollow: (en, leader) => dotNetRef && dotNetRef.invokeMethodAsync("SetBuddyFollow", !!en, leader ? 1 : 0),
        setDifficulty: (mode) => dotNetRef && dotNetRef.invokeMethodAsync("SetDifficulty", mode),
        setPaused: (p) => { paused = !!p; lastTime = performance.now(); },
        isWelcomeSeen: () => {
            try { return localStorage.getItem("ll_welcomed") === "1"; } catch { return true; }
        },
        markWelcomeSeen: () => {
            try { localStorage.setItem("ll_welcomed", "1"); } catch { }
        },
        loadScenario: (name) => {
            mouseWorld = null;
            mousePath = [];
            mouseGoal = null;
            if (dotNetRef) dotNetRef.invokeMethodAsync("LoadScenario", name);
        },
        setMuted: (m) => window.LanternAudio.setMuted(m),
        setMusicMuted: (m) => window.LanternAudio.setMusicMuted?.(m),
        setSfxMuted: (m) => window.LanternAudio.setSfxMuted?.(m)
    };
})();
