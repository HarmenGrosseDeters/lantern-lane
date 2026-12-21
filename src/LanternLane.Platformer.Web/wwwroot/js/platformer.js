window.LanternPlatformer = (() => {
    let bridge = null;
    let running = false;
    let rafId = 0;
    let lastTime = 0;
    let latestFrame = null;

    const held = { left: false, right: false, jump: false };
    const queued = { jump: false, dash: false, pulse: false };
    let prevJump = false;

    function onKeyDown(e) {
        if (["ArrowLeft", "ArrowRight", "ArrowUp", "ArrowDown", "Space", "Tab"].includes(e.code))
            e.preventDefault();

        if (e.code === "KeyA" || e.code === "ArrowLeft") held.left = true;
        if (e.code === "KeyD" || e.code === "ArrowRight") held.right = true;
        if (e.code === "KeyW" || e.code === "ArrowUp" || e.code === "Space") {
            if (!prevJump) queued.jump = true;
            held.jump = true;
            prevJump = true;
        }
        if ((e.code === "ShiftLeft" || e.code === "ShiftRight" || e.code === "KeyK" || e.code === "KeyX") && !e.repeat)
            queued.dash = true;
        if ((e.code === "KeyE" || e.code === "KeyJ" || e.code === "KeyZ") && !e.repeat)
            queued.pulse = true;
        if (e.code === "KeyR" && !e.repeat) restart();
        if (e.code === "Tab" && !e.repeat) toggleDebug();
    }

    function onKeyUp(e) {
        if (e.code === "KeyA" || e.code === "ArrowLeft") held.left = false;
        if (e.code === "KeyD" || e.code === "ArrowRight") held.right = false;
        if (e.code === "KeyW" || e.code === "ArrowUp" || e.code === "Space") {
            held.jump = false;
            prevJump = false;
        }
    }

    function bindTouchControls() {
        document.querySelectorAll("[data-pf-hold]").forEach(btn => {
            const key = btn.getAttribute("data-pf-hold");
            const down = (e) => {
                e.preventDefault();
                if (key === "jump" && !held.jump) queued.jump = true;
                held[key] = true;
            };
            const up = (e) => {
                e.preventDefault();
                held[key] = false;
            };
            btn.addEventListener("pointerdown", down);
            btn.addEventListener("pointerup", up);
            btn.addEventListener("pointercancel", up);
            btn.addEventListener("pointerleave", up);
        });
        document.querySelectorAll("[data-pf-act]").forEach(btn => {
            const key = btn.getAttribute("data-pf-act");
            btn.addEventListener("pointerdown", (e) => {
                e.preventDefault();
                queued[key] = true;
            });
        });
    }

    function bindCanvasClick() {
        const canvas = document.getElementById("pf-canvas");
        if (!canvas) return;
        canvas.addEventListener("pointerdown", (e) => {
            if (e.pointerType === "mouse") queued.pulse = true;
        });
    }

    function drawParallax(ctx, vw, vh, camX, time) {
        // Layer 0: Deep moonlit sky + glowing full moon + drifting clouds
        const sky = ctx.createLinearGradient(0, 0, 0, vh);
        sky.addColorStop(0, "#0b1026");
        sky.addColorStop(0.65, "#192244");
        sky.addColorStop(1, "#232a47");
        ctx.fillStyle = sky;
        ctx.fillRect(0, 0, vw, vh);

        const moonX = vw * 0.72 - camX * 0.04;
        const moonY = vh * 0.22;
        const mg = ctx.createRadialGradient(moonX, moonY, 8, moonX, moonY, 120);
        mg.addColorStop(0, "rgba(255,244,210,0.45)");
        mg.addColorStop(1, "rgba(255,244,210,0)");
        ctx.fillStyle = mg;
        ctx.beginPath(); ctx.arc(moonX, moonY, 120, 0, Math.PI * 2); ctx.fill();
        ctx.fillStyle = "#fff4d2";
        ctx.beginPath(); ctx.arc(moonX, moonY, 34, 0, Math.PI * 2); ctx.fill();

        // Layer 1: Distant Victorian gabled rooftops & chimneys
        ctx.fillStyle = "#12172f";
        const roofShift = -((camX * 0.14) % 240);
        for (let x = roofShift - 240; x < vw + 240; x += 240) {
            ctx.fillRect(x, vh * 0.56, 110, vh * 0.44);
            ctx.beginPath();
            ctx.moveTo(x - 10, vh * 0.56);
            ctx.lineTo(x + 55, vh * 0.44);
            ctx.lineTo(x + 120, vh * 0.56);
            ctx.closePath();
            ctx.fill();
            ctx.fillRect(x + 130, vh * 0.48, 86, vh * 0.52);
            ctx.fillRect(x + 190, vh * 0.41, 14, 48); // chimney
        }

        // Layer 2: Midground courtyard gothic arches & hanging lantern silhouettes
        ctx.fillStyle = "#1b223f";
        const archShift = -((camX * 0.30) % 220);
        for (let x = archShift - 220; x < vw + 220; x += 220) {
            ctx.fillRect(x, vh * 0.30, 18, vh * 0.70);
            ctx.strokeStyle = "#263056";
            ctx.lineWidth = 6;
            ctx.beginPath();
            ctx.arc(x + 110, vh * 0.42, 92, Math.PI, 0, false);
            ctx.stroke();

            // Gentle swaying silhouette lantern
            const sw = Math.sin(time * 1.4 + x * 0.02) * 5;
            ctx.strokeStyle = "rgba(148,163,184,0.35)";
            ctx.lineWidth = 1.5;
            ctx.beginPath(); ctx.moveTo(x + 110, vh * 0.33); ctx.lineTo(x + 110 + sw, vh * 0.44); ctx.stroke();
            ctx.fillStyle = "rgba(251,191,36,0.45)";
            ctx.beginPath(); ctx.arc(x + 110 + sw, vh * 0.45, 5, 0, Math.PI * 2); ctx.fill();
            ctx.fillStyle = "#1b223f";
        }
    }

    function drawFrame(canvas, f) {
        const dpr = Math.min(window.devicePixelRatio || 1, 2);
        const rect = canvas.getBoundingClientRect();
        const cw = Math.max(320, Math.round(rect.width * dpr));
        const ch = Math.max(200, Math.round(rect.height * dpr));
        if (canvas.width !== cw || canvas.height !== ch) {
            canvas.width = cw;
            canvas.height = ch;
        }

        const ctx = canvas.getContext("2d");
        ctx.save();
        ctx.scale(dpr, dpr);
        const vw = rect.width;
        const vh = rect.height;
        const t = performance.now() * 0.001;

        const scale = Math.min(vw / f.worldW, vh / f.worldH);
        const ox = (vw - f.worldW * scale) * 0.5;
        const oy = (vh - f.worldH * scale) * 0.5;
        const shakeX = f.shake > 0 ? Math.sin(t * 90) * f.shake * 8 : 0;
        const shakeY = f.shake > 0 ? Math.cos(t * 77) * f.shake * 6 : 0;

        const toPx = (wx, wy) => [ox + wx * scale + shakeX, oy + (f.worldH - wy) * scale + shakeY];

        // 3 parallax layers driven by hero X
        drawParallax(ctx, vw, vh, (f.hero.x - f.worldW * 0.5) * 4.5, t);

        // Soft ambient darkness framing the arena edges
        ctx.strokeStyle = "rgba(148,163,184,0.18)";
        ctx.lineWidth = 2;
        ctx.strokeRect(ox, oy, f.worldW * scale, f.worldH * scale);

        // Intact stained-glass gothic window OR CDT shattered physics triangles!
        const [gx0, gy0] = toPx(f.pane.minX, f.pane.maxY);
        const gw = (f.pane.maxX - f.pane.minX) * scale;
        const gh = (f.pane.maxY - f.pane.minY) * scale;
        if (!f.pane.shattered) {
            const wg = ctx.createLinearGradient(gx0, gy0, gx0, gy0 + gh);
            wg.addColorStop(0, "rgba(125,211,252,0.42)");
            wg.addColorStop(0.5, "rgba(192,132,252,0.34)");
            wg.addColorStop(1, "rgba(251,191,36,0.32)");
            ctx.fillStyle = wg;
            ctx.fillRect(gx0, gy0, gw, gh);
            ctx.strokeStyle = "#e0f2fe";
            ctx.lineWidth = 3;
            ctx.strokeRect(gx0, gy0, gw, gh);
            // Lead diamond mullion lines
            ctx.strokeStyle = "rgba(20,26,48,0.65)";
            ctx.lineWidth = 2;
            ctx.beginPath();
            ctx.moveTo(gx0 + gw * 0.5, gy0); ctx.lineTo(gx0 + gw * 0.5, gy0 + gh);
            ctx.moveTo(gx0, gy0 + gh * 0.5); ctx.lineTo(gx0 + gw, gy0 + gh * 0.5);
            ctx.moveTo(gx0, gy0); ctx.lineTo(gx0 + gw, gy0 + gh);
            ctx.moveTo(gx0 + gw, gy0); ctx.lineTo(gx0, gy0 + gh);
            ctx.stroke();
        } else {
            ctx.strokeStyle = "rgba(148,163,184,0.38)";
            ctx.lineWidth = 2;
            ctx.setLineDash([6, 4]);
            ctx.strokeRect(gx0, gy0, gw, gh);
            ctx.setLineDash([]);
        }

        // Solid courtyard grey-box platforms & walls
        for (const pl of f.platforms) {
            const [x0, y0] = toPx(pl.minX, pl.maxY);
            const pw = (pl.maxX - pl.minX) * scale;
            const ph = (pl.maxY - pl.minY) * scale;
            ctx.fillStyle = pl.kind === "ledge" ? "#475569" : "#27304d";
            ctx.fillRect(x0, y0, pw, ph);
            ctx.fillStyle = pl.kind === "ledge" ? "#94a3b8" : "#4b5985";
            ctx.fillRect(x0, y0, pw, Math.min(4, ph));
            ctx.strokeStyle = "#161b2e";
            ctx.lineWidth = 1.5;
            ctx.strokeRect(x0, y0, pw, ph);
        }

        // Carvable ectoplasm barrier (Clipper2 outer + holes via evenodd!)
        if (f.barrier && f.barrier.length > 0) {
            ctx.save();
            ctx.beginPath();
            for (const gp of f.barrier) {
                const trace = (pts) => {
                    if (!pts || pts.length < 3) return;
                    const [sx, sy] = toPx(pts[0][0], pts[0][1]);
                    ctx.moveTo(sx, sy);
                    for (let i = 1; i < pts.length; i++) {
                        const [px, py] = toPx(pts[i][0], pts[i][1]);
                        ctx.lineTo(px, py);
                    }
                    ctx.closePath();
                };
                trace(gp.outer);
                for (const h of gp.holes || []) trace(h);
            }
            ctx.fillStyle = f.barrierCleared ? "rgba(45,212,191,0.22)" : "rgba(45,212,191,0.58)";
            ctx.fill("evenodd");
            ctx.strokeStyle = "#99f6e4";
            ctx.lineWidth = 2.2;
            ctx.stroke();
            ctx.restore();
        }

        // Tumbling CDT stained-glass shard triangles!
        for (const sh of f.shards || []) {
            const [sx, sy] = toPx(sh.x, sh.y);
            ctx.save();
            ctx.translate(sx, sy);
            ctx.rotate(-sh.a);
            ctx.beginPath();
            ctx.moveTo(sh.v[0][0] * scale, -sh.v[0][1] * scale);
            ctx.lineTo(sh.v[1][0] * scale, -sh.v[1][1] * scale);
            ctx.lineTo(sh.v[2][0] * scale, -sh.v[2][1] * scale);
            ctx.closePath();
            ctx.fillStyle = "rgba(165,243,252,0.58)";
            ctx.fill();
            ctx.strokeStyle = "#e0f2fe";
            ctx.lineWidth = 1.2;
            ctx.stroke();
            ctx.restore();
        }

        // Dustwick flour trail ribbon
        if (f.boss.trail && f.boss.trail.length > 1) {
            ctx.save();
            for (let i = 0; i < f.boss.trail.length; i++) {
                const [tx, ty] = toPx(f.boss.trail[i][0], f.boss.trail[i][1]);
                const frac = i / f.boss.trail.length;
                ctx.fillStyle = f.boss.phase === 2
                    ? `rgba(251,146,60,${frac * 0.28})`
                    : `rgba(254,243,199,${frac * 0.26})`;
                ctx.beginPath(); ctx.arc(tx, ty, (0.2 + frac * 0.45) * scale, 0, Math.PI * 2); ctx.fill();
            }
            ctx.restore();
        }

        // Phase 2 horizontal charge telegraph warning line
        if (f.boss.chargeTelegraph) {
            const [, cy] = toPx(0, f.boss.chargeY);
            ctx.save();
            ctx.strokeStyle = Math.sin(t * 28) > 0 ? "rgba(251,113,133,0.92)" : "rgba(253,224,71,0.75)";
            ctx.lineWidth = 3;
            ctx.setLineDash([10, 6]);
            ctx.beginPath(); ctx.moveTo(ox, cy); ctx.lineTo(ox + f.worldW * scale, cy); ctx.stroke();
            ctx.restore();
        }

        // Boss: Dustwick grey-box silhouette
        const [bx, by] = toPx(f.boss.x, f.boss.y);
        const br = f.boss.r * scale;
        ctx.save();
        ctx.translate(bx, by);
        const bg = ctx.createRadialGradient(0, 0, br * 0.2, 0, 0, br * 2.1);
        bg.addColorStop(0, f.boss.hitFlash ? "rgba(255,255,255,0.65)" : f.boss.phase === 2 ? "rgba(251,113,133,0.42)" : "rgba(253,224,71,0.34)");
        bg.addColorStop(1, "rgba(0,0,0,0)");
        ctx.fillStyle = bg; ctx.beginPath(); ctx.arc(0, 0, br * 2.1, 0, Math.PI * 2); ctx.fill();
        ctx.fillStyle = f.boss.hitFlash ? "#ffffff" : f.boss.phase === 2 ? "#fecdd3" : "#fef3c7";
        ctx.strokeStyle = f.boss.phase === 2 ? "#fb7185" : "#f59e0b";
        ctx.lineWidth = 3;
        ctx.beginPath(); ctx.arc(0, 0, br, 0, Math.PI * 2); ctx.fill(); ctx.stroke();
        // Eyes
        const look = f.hero.x < f.boss.x ? -1 : 1;
        ctx.fillStyle = "#14182a";
        ctx.beginPath(); ctx.arc(look * br * 0.24 - br * 0.16, -br * 0.10, br * 0.12, 0, Math.PI * 2); ctx.fill();
        ctx.beginPath(); ctx.arc(look * br * 0.24 + br * 0.16, -br * 0.10, br * 0.12, 0, Math.PI * 2); ctx.fill();
        ctx.restore();

        // Hero: Lighter grey-box silhouette
        const [hx, hy] = toPx(f.hero.x, f.hero.y);
        const hw = f.hero.hw * 2 * scale;
        const hh = f.hero.hh * 2 * scale;
        ctx.save();
        ctx.translate(hx, hy);
        if (f.hero.invuln && Math.floor(t * 16) % 2 === 0) ctx.globalAlpha = 0.55;
        if (f.hero.dashing) {
            ctx.fillStyle = "rgba(253,224,71,0.32)";
            ctx.fillRect(-f.hero.facing * hw * 0.9 - hw * 0.5, -hh * 0.5, hw, hh);
        }
        ctx.fillStyle = "#d97706";
        ctx.strokeStyle = "#fff8e7";
        ctx.lineWidth = 2;
        ctx.fillRect(-hw * 0.5, -hh * 0.5, hw, hh);
        ctx.strokeRect(-hw * 0.5, -hh * 0.5, hw, hh);
        // Facing lantern dot
        ctx.fillStyle = "#fef08a";
        ctx.beginPath(); ctx.arc(f.hero.facing * hw * 0.58, -hh * 0.08, Math.max(4, hw * 0.20), 0, Math.PI * 2); ctx.fill();
        ctx.restore();

        // Projectiles
        for (const p of f.projectiles || []) {
            const [px, py] = toPx(p.x, p.y);
            ctx.fillStyle = p.player ? "#fde047" : "#fb7185";
            ctx.strokeStyle = p.player ? "#fffbeb" : "#fecdd3";
            ctx.lineWidth = 1.6;
            ctx.beginPath(); ctx.arc(px, py, Math.max(4, p.r * scale), 0, Math.PI * 2); ctx.fill(); ctx.stroke();
        }

        ctx.restore();
    }

    function syncHud(f) {
        const set = (id, text, bad = false) => {
            const el = document.getElementById(id);
            if (!el) return;
            el.textContent = text;
            if (el.tagName === "STRONG") el.classList.toggle("bad", bad);
        };
        set("hud-hearts", "♥".repeat(Math.max(0, f.hero.hearts)) + "♡".repeat(Math.max(0, f.hero.maxHearts - f.hero.hearts)));
        set("hud-boss", `Dustwick P${f.boss.phase} · ${f.boss.hp}/${f.boss.maxHp}`);
        set("hud-event", f.lastEvent || "");

        const panel = document.getElementById("pf-checks");
        if (panel) panel.classList.toggle("hidden", !f.showDebug);
        const c = f.checks;
        set("chk-carve", `${c.carves} (${c.carveDelta} ${c.carveOk ? "ok" : "FAIL"})`, !c.carveOk);
        set("chk-shatter", c.shattered ? `${c.shardCount} tris (${c.shatterDelta} ${c.shatterOk ? "ok" : "FAIL"})` : "intact", c.shattered && !c.shatterOk);
        set("chk-bp", `${c.bpChecks} (${c.bpOk ? "ok" : "FAIL"})`, !c.bpOk);
        set("chk-hash", c.hash);

        const vm = document.getElementById("pf-victory");
        if (vm) {
            vm.classList.toggle("open", f.status === "Victory");
            if (f.status === "Victory") {
                set("pf-victory-stats", `Ticks: ${f.tick} · Checkpoint resets: ${f.hero.resets} · Carves: ${c.carves} · Shards: ${c.shardCount}`);
            }
        }
    }

    async function loop(now) {
        if (!running) return;
        const dt = Math.min(0.05, Math.max(0.001, (now - lastTime) * 0.001));
        lastTime = now;

        const moveX = (held.right ? 1 : 0) - (held.left ? 1 : 0);
        const jp = queued.jump, dp = queued.dash, pp = queued.pulse;
        queued.jump = false; queued.dash = false; queued.pulse = false;

        try {
            const json = await bridge.invokeMethodAsync("StepFrame", dt, moveX, held.jump, jp, dp, pp);
            latestFrame = JSON.parse(json);
            const canvas = document.getElementById("pf-canvas");
            if (canvas) drawFrame(canvas, latestFrame);
            syncHud(latestFrame);
        } catch (err) {
            console.error("Platformer loop error:", err);
        }

        rafId = requestAnimationFrame(loop);
    }

    function start(ref) {
        bridge = ref;
        running = true;
        lastTime = performance.now();
        window.addEventListener("keydown", onKeyDown);
        window.addEventListener("keyup", onKeyUp);
        bindTouchControls();
        bindCanvasClick();
        rafId = requestAnimationFrame(loop);
    }

    function stop() {
        running = false;
        if (rafId) cancelAnimationFrame(rafId);
        window.removeEventListener("keydown", onKeyDown);
        window.removeEventListener("keyup", onKeyUp);
    }

    function restart() {
        if (bridge) bridge.invokeMethodAsync("ResetRun");
    }

    function toggleDebug() {
        if (bridge) bridge.invokeMethodAsync("ToggleDebug");
    }

    function demoCarveAndShatter() {
        if (bridge) bridge.invokeMethodAsync("DemoCarveAndShatter");
    }

    return {
        start,
        stop,
        restart,
        toggleDebug,
        demoCarveAndShatter,
        getSnapshot: () => latestFrame
    };
})();
