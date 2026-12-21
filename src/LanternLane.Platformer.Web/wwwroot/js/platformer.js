window.LanternPlatformer = (() => {
    let bridge = null;
    let running = false;
    let rafId = 0;
    let lastTime = 0;
    let latestFrame = null;
    let activeSolo = 0;
    let camWorldX = 0;
    let lastVictoryBoss = null;

    const images = {};
    const floorPatterns = {};
    const particles = [];

    const artMap = {
        "bg_rooftops.jpg": "img/bg_rooftops.jpg?v=3",
        "bg_clocktower.jpg": "img/bg_clocktower.jpg?v=3",
        "bg_kitchen.jpg": "img/bg_kitchen.jpg?v=3",
        "bg_conservatory.jpg": "img/bg_conservatory.jpg?v=3",
        "bg_library.jpg": "img/bg_library.jpg?v=3",
        "bg_boiler.jpg": "img/bg_boiler.jpg?v=3",
        "bg_belfry.jpg": "img/bg_belfry.jpg?v=3",
        lighterIdle: "img/hero_lighter_idle.png?v=3",
        lighterRun: "img/hero_lighter_run.png?v=3",
        lighterAct: "img/hero_lighter_action.png?v=3",
        tinkererIdle: "img/hero_tinkerer_idle.png?v=3",
        tinkererRun: "img/hero_tinkerer_run.png?v=3",
        tinkererAct: "img/hero_tinkerer_action.png?v=3",
        bell: "img/prop_bell.png?v=3",
        chandelier: "img/prop_chandelier.png?v=3",
        musicbox: "img/shared/prop_musicbox.png",
        battery: "img/shared/prop_battery.png",
        bookRuby: "img/shared/prop_book_ruby.png",
        bookMoss: "img/shared/prop_book_moss.png",
        bookAmber: "img/shared/prop_book_amber.png",
        trapBellNet: "img/shared/trap_bellnet.png",
        trapPrism: "img/shared/trap_prism.png",
        trapChimeJar: "img/shared/trap_chimejar.png",
        ghost_dustwick: "img/shared/ghost_dustwick.png",
        ghost_frostbell: "img/shared/ghost_frostbell.png",
        ghost_clatterkin: "img/shared/ghost_clatterkin.png",
        ghost_hushmire: "img/shared/ghost_hushmire.png",
        ghost_inkwell: "img/shared/ghost_inkwell.png",
        ghost_emberwisp: "img/shared/ghost_emberwisp.png",
        ghost_collector: "img/ghost_collector.png?v=3",
        "floor_stone.jpg": "img/shared/floor_stone.jpg",
        "floor_kitchen.jpg": "img/shared/floor_kitchen.jpg",
        "floor_conservatory.jpg": "img/shared/floor_conservatory.jpg",
        "floor_library.jpg": "img/shared/floor_library.jpg",
        "floor_wood.jpg": "img/shared/floor_wood.jpg"
    };

    function loadArt() {
        for (const [k, src] of Object.entries(artMap)) {
            if (images[k]) continue;
            const img = new Image();
            img.onload = () => { if (k.startsWith("floor_")) delete floorPatterns[k]; };
            img.src = src;
            images[k] = img;
        }
    }

    function ready(key) {
        const im = images[key];
        return !!(im && im.complete && im.naturalWidth > 0);
    }

    function bossImgSrc(id) {
        return id === "collector" ? "img/ghost_collector.png?v=3" : `img/shared/ghost_${id}.png`;
    }

    function getFloorPattern(ctx, texKey) {
        if (floorPatterns[texKey]) return floorPatterns[texKey];
        if (!ready(texKey)) return null;
        const c = document.createElement("canvas");
        c.width = 96; c.height = 96;
        const g = c.getContext("2d");
        g.drawImage(images[texKey], 0, 0, 96, 96);
        g.fillStyle = "rgba(18, 22, 38, 0.34)";
        g.fillRect(0, 0, 96, 96);
        floorPatterns[texKey] = ctx.createPattern(c, "repeat");
        return floorPatterns[texKey];
    }

    function trapKey(kind) {
        return kind === "PrismLight" ? "trapPrism" : kind === "ChimeJar" ? "trapChimeJar" : "trapBellNet";
    }

    function drawFitted(ctx, key, cx, cy, maxW, maxH, flipX = false, rot = 0, alpha = 1.0) {
        if (!ready(key)) return false;
        const im = images[key];
        const s = Math.min(maxW / im.naturalWidth, maxH / im.naturalHeight);
        const dw = im.naturalWidth * s, dh = im.naturalHeight * s;
        ctx.save();
        ctx.globalAlpha = alpha;
        ctx.translate(cx, cy);
        if (rot) ctx.rotate(rot);
        if (flipX) ctx.scale(-1, 1);
        ctx.drawImage(im, -dw * 0.5, -dh * 0.5, dw, dh);
        ctx.restore();
        return true;
    }

    function spawnBurst(x, y, color, count = 8) {
        for (let i = 0; i < count; i++) {
            const a = Math.random() * Math.PI * 2;
            const sp = 1.2 + Math.random() * 4.5;
            particles.push({ x, y, vx: Math.cos(a) * sp, vy: Math.sin(a) * sp + 1.5, life: 0.4 + Math.random() * 0.4, max: 0.8, color, sz: 2 + Math.random() * 3 });
        }
    }

    const p0Held = { left: false, right: false, jump: false, parry: false };
    const p0Q = { jump: false, dash: false, pulse: false, seal: false };
    const p1Held = { left: false, right: false, jump: false };
    const p1Q = { jump: false, dash: false, pulse: false, grapple: false, trap: false, music: false, seal: false };
    const touchHeld = { left: false, right: false, jump: false };
    const prevPadBtn = [{}, {}];

    function unlockAudio() { window.PlatformerAudio?.unlock?.(); }

    function pollGamepads() {
        const pads = navigator.getGamepads ? navigator.getGamepads() : [];
        let connected = 0;
        const read = (idx, held, q, isP0) => {
            const gp = pads[idx];
            if (!gp || !gp.connected) return { mx: 0, jumpHeld: false, parryHeld: false };
            connected++;
            const ax = gp.axes[0] || 0;
            const mx = Math.abs(ax) > 0.22 ? ax : 0;
            const b = (i) => !!gp.buttons[i]?.pressed;
            const edge = (i) => {
                const now = b(i);
                const hit = now && !prevPadBtn[idx][i];
                prevPadBtn[idx][i] = now;
                return hit;
            };
            if (edge(0)) q.jump = true;
            if (edge(1)) q.dash = true;
            if (edge(2)) q.pulse = true;
            if (isP0) {
                if (edge(6) || edge(7)) q.seal = true;
            } else {
                if (edge(3)) q.grapple = true;
                if (edge(4)) q.trap = true;
                if (edge(5)) q.music = true;
                if (edge(6) || edge(7)) q.seal = true;
            }
            if (edge(9)) restart();
            if (edge(8)) toggleDebug();
            return { mx, jumpHeld: b(0), parryHeld: isP0 && b(3) };
        };
        const g0 = read(0, p0Held, p0Q, true);
        const g1 = read(1, p1Held, p1Q, false);
        const padEl = document.getElementById("pf-pads");
        if (padEl) padEl.textContent = connected > 0 ? `🎮 ${connected}` : "";
        return { g0, g1 };
    }

    function onKeyDown(e) {
        unlockAudio();
        if (["ArrowLeft", "ArrowRight", "ArrowUp", "ArrowDown", "Space", "Tab", "Enter"].includes(e.code))
            e.preventDefault();

        if (e.code === "KeyA") p0Held.left = true;
        if (e.code === "KeyD") p0Held.right = true;
        if (e.code === "KeyW" || e.code === "Space") { if (!p0Held.jump) p0Q.jump = true; p0Held.jump = true; }
        if (e.code === "ShiftLeft" && !e.repeat) p0Q.dash = true;
        if ((e.code === "KeyE" || e.code === "KeyF" || e.code === "KeyJ") && !e.repeat) p0Q.pulse = true;
        if (e.code === "KeyQ") p0Held.parry = true;
        if (e.code === "KeyB" && !e.repeat) p0Q.seal = true;

        if (e.code === "ArrowLeft") p1Held.left = true;
        if (e.code === "ArrowRight") p1Held.right = true;
        if (e.code === "ArrowUp") { if (!p1Held.jump) p1Q.jump = true; p1Held.jump = true; }
        if ((e.code === "ShiftRight" || e.code === "KeyK") && !e.repeat) p1Q.dash = true;
        if (e.code === "Enter" && !e.repeat) p1Q.pulse = true;
        if (e.code === "KeyO" && !e.repeat) p1Q.grapple = true;
        if (e.code === "KeyT" && !e.repeat) p1Q.trap = true;
        if (e.code === "KeyM" && !e.repeat) p1Q.music = true;

        if (e.code === "Digit1") setActiveSolo(0);
        if (e.code === "Digit2") setActiveSolo(1);
        if (e.code === "KeyR" && !e.repeat) restart();
        if (e.code === "Tab" && !e.repeat) toggleDebug();
    }

    function onKeyUp(e) {
        if (e.code === "KeyA") p0Held.left = false;
        if (e.code === "KeyD") p0Held.right = false;
        if (e.code === "KeyW" || e.code === "Space") p0Held.jump = false;
        if (e.code === "KeyQ") p0Held.parry = false;

        if (e.code === "ArrowLeft") p1Held.left = false;
        if (e.code === "ArrowRight") p1Held.right = false;
        if (e.code === "ArrowUp") p1Held.jump = false;
    }

    function bindTouch() {
        document.querySelectorAll("[data-pf-hold]").forEach(btn => {
            const k = btn.getAttribute("data-pf-hold");
            btn.addEventListener("pointerdown", (e) => {
                e.preventDefault(); unlockAudio();
                if (k === "jump" && !touchHeld.jump) (activeSolo === 0 ? p0Q : p1Q).jump = true;
                touchHeld[k] = true;
            });
            const end = (e) => { e.preventDefault(); touchHeld[k] = false; };
            btn.addEventListener("pointerup", end);
            btn.addEventListener("pointercancel", end);
            btn.addEventListener("pointerleave", end);
        });
        document.querySelectorAll("[data-pf-act]").forEach(btn => {
            const k = btn.getAttribute("data-pf-act");
            btn.addEventListener("pointerdown", (e) => {
                e.preventDefault(); unlockAudio();
                const q = activeSolo === 0 ? p0Q : p1Q;
                if (k === "pulse") q.pulse = true;
                else if (k === "dash") q.dash = true;
                else if (k === "seal") q.seal = true;
                else if (k === "special") {
                    if (activeSolo === 0) { p0Held.parry = true; setTimeout(() => { p0Held.parry = false; }, 350); }
                    else p1Q.grapple = true;
                }
            });
        });
    }

    function formatTime(sec) {
        const s = Math.max(0, sec || 0);
        const mm = Math.floor(s / 60);
        const rem = s - mm * 60;
        return `${String(mm).padStart(2, "0")}:${rem.toFixed(1).padStart(4, "0")}`;
    }

    function drawParallax(ctx, vw, vh, camPx, time, spec) {
        const sky = ctx.createLinearGradient(0, 0, 0, vh);
        sky.addColorStop(0, spec.skyTop || "#0b1026");
        sky.addColorStop(1, spec.skyBottom || "#1e2749");
        ctx.fillStyle = sky; ctx.fillRect(0, 0, vw, vh);

        // Layer 1: UNIQUE painted Nano Banana backdrop per wing!
        const bgKey = ready(spec.backdrop) ? spec.backdrop : "bg_rooftops.jpg";
        if (ready(bgKey)) {
            const im = images[bgKey];
            const scale = Math.max((vw + 220) / im.naturalWidth, vh / im.naturalHeight);
            const dw = im.naturalWidth * scale, dh = im.naturalHeight * scale;
            const px = Math.max(vw - dw, Math.min(0, (vw - dw) * 0.5 - camPx * 0.14));
            const py = vh - dh;
            ctx.save();
            ctx.globalAlpha = 0.86;
            ctx.drawImage(im, px, py, dw, dh);
            ctx.restore();
            // Gentle atmospheric darken so platforms, heroes, traps & shards pop crisply!
            ctx.fillStyle = "rgba(8, 12, 24, 0.24)";
            ctx.fillRect(0, 0, vw, vh);
        }

        // Layer 2: Soft angled moonlight shafts
        ctx.save();
        ctx.fillStyle = "rgba(255,244,210,0.04)";
        for (let i = 0; i < 3; i++) {
            const sx = vw * (0.20 + i * 0.28) - (camPx * 0.18 % 220);
            ctx.beginPath();
            ctx.moveTo(sx, 0); ctx.lineTo(sx + 80, 0);
            ctx.lineTo(sx - 40, vh); ctx.lineTo(sx - 150, vh);
            ctx.closePath(); ctx.fill();
        }
        ctx.restore();

        // Layer 3: Subtle gothic pillars / arches scrolling slightly faster
        ctx.save();
        const archShift = -((camPx * 0.34) % 280);
        for (let x = archShift - 280; x < vw + 280; x += 280) {
            ctx.fillStyle = "rgba(12, 16, 30, 0.26)";
            ctx.fillRect(x, 0, 14, vh);
        }
        ctx.restore();

        // Layer 4: Drifting ambient particles matching the wing theme
        ctx.save();
        const moteCol = spec.id === "emberwisp" ? "rgba(251,146,60,0.62)"
            : spec.id === "frostbell" ? "rgba(186,230,253,0.62)"
            : spec.id === "hushmire" ? "rgba(216,180,254,0.50)"
            : "rgba(255,235,170,0.44)";
        ctx.fillStyle = moteCol;
        for (let i = 0; i < 24; i++) {
            const mx = ((i * 97.3 + time * (spec.id === "emberwisp" ? 18 : 12)) % (vw + 40)) - 20;
            const my = ((i * 53.7 + (spec.id === "emberwisp" ? -time * 28 : Math.sin(time + i) * 18)) % vh + vh) % vh;
            ctx.beginPath(); ctx.arc(mx, my, 1.5 + (i % 3) * 0.8, 0, Math.PI * 2); ctx.fill();
        }
        ctx.restore();
    }

    function drawHero(ctx, h, isLighter, toPx, scale, time) {
        const [hx, hy] = toPx(h.x, h.y);
        const hh = h.hh * 2 * scale;
        const moving = Math.abs(h.vx) > 0.65;
        const runFrame = moving && Math.floor(time * 9.5) % 2 === 1;
        const spriteKey = isLighter
            ? (h.dashing || h.gliding || !h.onGround ? "lighterAct" : runFrame ? "lighterRun" : "lighterIdle")
            : (h.grappling || h.dashing || !h.onGround ? "tinkererAct" : runFrame ? "tinkererRun" : "tinkererIdle");

        // Flowing BezierCurve2 cape/scarf ribbon behind hero!
        if (h.cape?.length >= 2) {
            ctx.save();
            ctx.strokeStyle = isLighter ? "rgba(245,158,11,0.55)" : "rgba(94,234,212,0.50)";
            ctx.lineWidth = isLighter ? 7 : 5;
            ctx.lineCap = "round";
            ctx.beginPath();
            const [c0x, c0y] = toPx(h.cape[0][0], h.cape[0][1]);
            ctx.moveTo(c0x, c0y);
            for (let i = 1; i < h.cape.length; i++) {
                const [cx, cy] = toPx(h.cape[i][0], h.cape[i][1]);
                ctx.lineTo(cx, cy);
            }
            ctx.stroke();
            ctx.restore();
        }

        ctx.save();
        ctx.translate(hx, hy);
        if (h.needsRevive) {
            ctx.fillStyle = isLighter ? "rgba(253,224,71,0.28)" : "rgba(94,234,212,0.28)";
            ctx.beginPath(); ctx.arc(0, 0, hh * 0.58 + Math.sin(time * 6) * 4, 0, Math.PI * 2); ctx.fill();
            ctx.strokeStyle = isLighter ? "#fde68a" : "#5eead4"; ctx.lineWidth = 2; ctx.setLineDash([5, 4]);
            ctx.beginPath(); ctx.arc(0, 0, hh * 0.52, 0, Math.PI * 2); ctx.stroke(); ctx.setLineDash([]);
        }
        if (h.invuln && Math.floor(time * 16) % 2 === 0) ctx.globalAlpha = 0.52;
        if (h.wallSlide) {
            ctx.strokeStyle = "rgba(226,232,240,0.65)"; ctx.lineWidth = 2;
            ctx.beginPath(); ctx.moveTo(h.wallSlide * hh * 0.34, -hh * 0.3); ctx.lineTo(h.wallSlide * hh * 0.34, hh * 0.3); ctx.stroke();
        }
        ctx.fillStyle = "rgba(0,0,0,0.34)";
        ctx.beginPath(); ctx.ellipse(0, hh * 0.48, hh * 0.34, hh * 0.11, 0, 0, Math.PI * 2); ctx.fill();

        const targetH = hh * 1.48;
        const bob = h.onGround && moving ? Math.abs(Math.sin(time * 14)) * -3.5 : 0;
        if (!drawFitted(ctx, spriteKey, 0, bob - hh * 0.10, targetH * 1.12, targetH, h.facing < 0, 0, h.needsRevive ? 0.65 : 1.0)) {
            ctx.fillStyle = isLighter ? "#d97706" : "#0f766e";
            ctx.fillRect(-hh * 0.3, -hh * 0.5, hh * 0.6, hh);
        }

        if (h.parrying) {
            ctx.strokeStyle = "#fef08a"; ctx.lineWidth = 4;
            ctx.beginPath();
            ctx.arc(h.facing * hh * 0.18, -hh * 0.08, hh * 0.66, h.facing > 0 ? -1.1 : Math.PI - 1.1, h.facing > 0 ? 1.1 : Math.PI + 1.1);
            ctx.stroke();
        }
        ctx.fillStyle = isLighter ? "#b45309" : "#0f766e";
        ctx.strokeStyle = "#fff8e7"; ctx.lineWidth = 1.4;
        ctx.beginPath(); ctx.arc(0, -hh * 0.92, 8, 0, Math.PI * 2); ctx.fill(); ctx.stroke();
        ctx.fillStyle = "#fffbeb"; ctx.font = "bold 9px system-ui, sans-serif"; ctx.textAlign = "center";
        ctx.fillText(isLighter ? "L" : "T", 0, -hh * 0.92 + 3);
        ctx.textAlign = "left";
        ctx.restore();
    }

    function drawFrame(canvas, f) {
        const dpr = Math.min(window.devicePixelRatio || 1, 2);
        const rect = canvas.getBoundingClientRect();
        const cw = Math.max(320, Math.round(rect.width * dpr));
        const ch = Math.max(200, Math.round(rect.height * dpr));
        if (canvas.width !== cw || canvas.height !== ch) { canvas.width = cw; canvas.height = ch; }

        const ctx = canvas.getContext("2d");
        ctx.save(); ctx.scale(dpr, dpr);
        const vw = rect.width, vh = rect.height;
        const t = performance.now() * 0.001;

        // Scale to fit vertical height (14 units) cleanly so scrolling levels pan smoothly horizontally!
        const viewWorldH = f.worldH;
        const scale = vh / viewWorldH;
        const viewWorldW = vw / scale;
        const maxCamX = Math.max(0, f.worldW - viewWorldW);
        const leader = activeSolo === 1 ? f.tinkerer : f.lighter;
        const targetCamX = f.bossEngaged && f.scrolling
            ? Math.max(0, Math.min(maxCamX, f.arenaOffsetX - 0.2))
            : Math.max(0, Math.min(maxCamX, leader.x - viewWorldW * 0.42));
        camWorldX += (targetCamX - camWorldX) * 0.14;

        const ox = maxCamX === 0 ? (vw - f.worldW * scale) * 0.5 : -camWorldX * scale;
        const shakeX = f.shake > 0 ? Math.sin(t * 90) * f.shake * 8 : 0;
        const shakeY = f.shake > 0 ? Math.cos(t * 77) * f.shake * 6 : 0;
        const toPx = (wx, wy) => [ox + wx * scale + shakeX, (viewWorldH - wy) * scale + shakeY];

        drawParallax(ctx, vw, vh, camWorldX * scale, t, f.spec);

        // Golden Boss Arena Gate marker when in scrolling level mode!
        if (f.scrolling) {
            const [gx, gyBot] = toPx(f.arenaOffsetX, 1.4);
            const [, gyTop] = toPx(f.arenaOffsetX, 7.6);
            ctx.save();
            ctx.strokeStyle = f.bossEngaged ? "rgba(253,224,71,0.35)" : "rgba(253,224,71,0.85)";
            ctx.lineWidth = 4; ctx.setLineDash([10, 6]);
            ctx.beginPath(); ctx.moveTo(gx, gyBot); ctx.lineTo(gx, gyTop); ctx.stroke();
            ctx.setLineDash([]);
            if (!f.bossEngaged) {
                ctx.fillStyle = "#fef08a"; ctx.font = "bold 11px system-ui"; ctx.textAlign = "center";
                ctx.fillText("BOSS →", gx, gyTop - 8); ctx.textAlign = "left";
            }
            ctx.restore();
        }

        // Chandelier / Hanging Bell grapple hooks
        for (const hk of f.hooks || []) {
            const [hx, hy] = toPx(hk.x, hk.y);
            ctx.save();
            ctx.strokeStyle = "rgba(186,198,224,0.5)"; ctx.lineWidth = 2;
            ctx.beginPath(); ctx.moveTo(hx, 0); ctx.lineTo(hx, hy - 14); ctx.stroke();
            const sz = hk.isBell ? Math.max(44, 1.85 * scale) : Math.max(54, 2.2 * scale);
            drawFitted(ctx, hk.isBell ? "bell" : "chandelier", hx, hy, sz, sz, false, hk.swing || 0);
            if (hk.isBell && hk.frozen) {
                ctx.fillStyle = "rgba(103,232,249,0.42)"; ctx.strokeStyle = "#e0f2fe"; ctx.lineWidth = 2;
                ctx.beginPath(); ctx.arc(hx, hy, sz * 0.44, 0, Math.PI * 2); ctx.fill(); ctx.stroke();
            }
            ctx.restore();
        }

        // Shatterable stained-glass window
        if (f.spec.hasPane) {
            const [gx0, gy0] = toPx(f.pane.minX, f.pane.maxY);
            const gw = (f.pane.maxX - f.pane.minX) * scale, gh = (f.pane.maxY - f.pane.minY) * scale;
            if (!f.pane.shattered) {
                const wg = ctx.createLinearGradient(gx0, gy0, gx0, gy0 + gh);
                wg.addColorStop(0, "rgba(125,211,252,0.36)"); wg.addColorStop(0.5, f.spec.accent + "55"); wg.addColorStop(1, "rgba(251,191,36,0.28)");
                ctx.fillStyle = wg; ctx.fillRect(gx0, gy0, gw, gh);
                ctx.strokeStyle = "#e0f2fe"; ctx.lineWidth = 3; ctx.strokeRect(gx0, gy0, gw, gh);
                ctx.strokeStyle = "rgba(15,20,38,0.62)"; ctx.lineWidth = 2;
                ctx.beginPath();
                ctx.moveTo(gx0 + gw * 0.5, gy0); ctx.lineTo(gx0 + gw * 0.5, gy0 + gh);
                ctx.moveTo(gx0, gy0 + gh * 0.5); ctx.lineTo(gx0 + gw, gy0 + gh * 0.5);
                ctx.moveTo(gx0, gy0); ctx.lineTo(gx0 + gw, gy0 + gh);
                ctx.moveTo(gx0 + gw, gy0); ctx.lineTo(gx0, gy0 + gh);
                ctx.stroke();
            } else {
                ctx.strokeStyle = "rgba(148,163,184,0.36)"; ctx.lineWidth = 2; ctx.setLineDash([6, 4]);
                ctx.strokeRect(gx0, gy0, gw, gh); ctx.setLineDash([]);
            }
        }

        // Textured solid platforms
        const floorPat = getFloorPattern(ctx, f.spec.floorTex);
        for (const pl of f.platforms) {
            const [x0, y0] = toPx(pl.minX, pl.maxY);
            const pw = (pl.maxX - pl.minX) * scale, ph = (pl.maxY - pl.minY) * scale;
            ctx.fillStyle = floorPat || (pl.kind === "ledge" ? "#475569" : "#27304d");
            ctx.fillRect(x0, y0, pw, ph);
            ctx.fillStyle = f.spec.slippery && pl.kind !== "wall" ? "rgba(103,232,249,0.58)" : f.spec.accent + "88";
            ctx.fillRect(x0, y0, pw, Math.min(4, ph));
            ctx.strokeStyle = "#0e1324"; ctx.lineWidth = 1.6; ctx.strokeRect(x0, y0, pw, ph);
        }

        // Sloped stone/wood ramps (DistLine2Segment2!)
        for (const rm of f.ramps || []) {
            const [ax, ay] = toPx(rm.ax, rm.ay);
            const [bx, by] = toPx(rm.bx, rm.by);
            ctx.save();
            ctx.beginPath();
            ctx.moveTo(ax, ay); ctx.lineTo(bx, by);
            ctx.lineTo(bx, by + 18); ctx.lineTo(ax, ay + 18);
            ctx.closePath();
            ctx.fillStyle = floorPat || "#3b476b"; ctx.fill();
            ctx.strokeStyle = f.spec.accent; ctx.lineWidth = 3;
            ctx.beginPath(); ctx.moveTo(ax, ay); ctx.lineTo(bx, by); ctx.stroke();
            ctx.restore();
        }

        // Moving floating spellbook platforms
        for (const mb of f.movingBooks || []) {
            const [mx, my] = toPx(mb.x, mb.y);
            const mw = mb.w * scale, mh = mb.h * scale;
            const bk = mb.color === "Ruby" ? "bookRuby" : mb.color === "Moss" ? "bookMoss" : "bookAmber";
            ctx.fillStyle = "rgba(129,140,248,0.20)"; ctx.fillRect(mx - mw * 0.5, my - mh * 0.5, mw, mh);
            ctx.strokeStyle = "#c7d2fe"; ctx.lineWidth = 2; ctx.strokeRect(mx - mw * 0.5, my - mh * 0.5, mw, mh);
            drawFitted(ctx, bk, mx, my, mw * 0.45, mh * 1.6, false, Math.PI * 0.5);
        }

        // Steam valves
        for (const v of f.valves || []) {
            const [vx, vy] = toPx(v.x, v.y);
            ctx.fillStyle = v.on ? "#34d399" : "#f97316"; ctx.strokeStyle = "#fff7ed"; ctx.lineWidth = 2.2;
            ctx.beginPath(); ctx.arc(vx, vy, 13, 0, Math.PI * 2); ctx.fill(); ctx.stroke();
            ctx.fillStyle = "#111827"; ctx.font = "bold 11px system-ui"; ctx.textAlign = "center";
            ctx.fillText(v.on ? "✓" : "⚙", vx, vy + 4); ctx.textAlign = "left";
        }

        // Bonus Clue Lanterns
        for (const cl of f.clueLanterns || []) {
            const [cx, cy] = toPx(cl.x, cl.y + Math.sin(t * 3.5 + cl.x) * 0.16);
            const g = ctx.createRadialGradient(cx, cy, 2, cx, cy, 26);
            g.addColorStop(0, "rgba(253,224,71,0.55)"); g.addColorStop(1, "rgba(253,224,71,0)");
            ctx.fillStyle = g; ctx.beginPath(); ctx.arc(cx, cy, 26, 0, Math.PI * 2); ctx.fill();
            drawFitted(ctx, "battery", cx, cy, 26, 26);
        }

        // Carvable ectoplasm barrier
        if (f.barrier && f.barrier.length > 0) {
            ctx.save(); ctx.beginPath();
            for (const gp of f.barrier) {
                const trace = (pts) => {
                    if (!pts || pts.length < 3) return;
                    const [sx, sy] = toPx(pts[0][0], pts[0][1]); ctx.moveTo(sx, sy);
                    for (let i = 1; i < pts.length; i++) { const [px, py] = toPx(pts[i][0], pts[i][1]); ctx.lineTo(px, py); }
                    ctx.closePath();
                };
                trace(gp.outer); for (const h of gp.holes || []) trace(h);
            }
            ctx.fillStyle = f.barrierCleared ? "rgba(45,212,191,0.20)" : "rgba(45,212,191,0.56)";
            ctx.fill("evenodd");
            ctx.strokeStyle = "#99f6e4"; ctx.lineWidth = 2.2; ctx.stroke();
            ctx.restore();
        }

        // Shattered CDT shards
        for (const sh of f.shards || []) {
            const [sx, sy] = toPx(sh.x, sh.y);
            ctx.save(); ctx.translate(sx, sy); ctx.rotate(-sh.a);
            ctx.beginPath();
            ctx.moveTo(sh.v[0][0] * scale, -sh.v[0][1] * scale);
            ctx.lineTo(sh.v[1][0] * scale, -sh.v[1][1] * scale);
            ctx.lineTo(sh.v[2][0] * scale, -sh.v[2][1] * scale);
            ctx.closePath();
            ctx.fillStyle = "rgba(165,243,252,0.56)"; ctx.fill();
            ctx.strokeStyle = "#e0f2fe"; ctx.lineWidth = 1.2; ctx.stroke();
            ctx.restore();
        }

        // Salt Wall, Trap, Music Box, Seal, Grapple Rope
        if (f.saltWall?.active) {
            const [sx, sy] = toPx(f.saltWall.x, f.saltWall.y);
            const sw = f.saltWall.hw * 2 * scale, sh = f.saltWall.hh * 2 * scale;
            ctx.fillStyle = "rgba(248,250,252,0.72)"; ctx.strokeStyle = "#5eead4"; ctx.lineWidth = 2;
            ctx.fillRect(sx - sw * 0.5, sy - sh * 0.5, sw, sh); ctx.strokeRect(sx - sw * 0.5, sy - sh * 0.5, sw, sh);
        }
        if (f.armedTrap?.armed || f.armedTrap?.trig) {
            const [tx, ty] = toPx(f.armedTrap.x, f.armedTrap.y);
            const tr = f.armedTrap.r * scale;
            ctx.strokeStyle = f.armedTrap.trig ? "#6ee7b7" : f.spec.accent;
            ctx.setLineDash([7, 5]); ctx.lineWidth = 2.4;
            ctx.beginPath(); ctx.arc(tx, ty, tr, t, t + Math.PI * 2); ctx.stroke(); ctx.setLineDash([]);
            drawFitted(ctx, trapKey(f.armedTrap.kind), tx, ty, tr * 1.15, tr * 1.15, false, t * 0.25);
        }
        if (f.musicBox?.active) {
            const [mx, my] = toPx(f.musicBox.x, f.musicBox.y);
            drawFitted(ctx, "musicbox", mx, my, 38, 38);
            ctx.fillStyle = "#fde047"; ctx.font = "bold 14px system-ui";
            for (let n = 0; n < 2; n++) {
                const ph = (t * 0.9 + n * 0.5) % 1;
                ctx.globalAlpha = 1 - ph;
                ctx.fillText(n === 0 ? "♪" : "♫", mx - 6 + n * 12, my - 18 - ph * 18);
            }
            ctx.globalAlpha = 1;
        }
        if (f.activeSeal?.active && f.activeSeal.verts?.length >= 3) {
            ctx.save(); ctx.globalAlpha = Math.min(1, f.activeSeal.alpha);
            ctx.beginPath();
            const [s0x, s0y] = toPx(f.activeSeal.verts[0][0], f.activeSeal.verts[0][1]);
            ctx.moveTo(s0x, s0y);
            for (let i = 1; i < f.activeSeal.verts.length; i++) {
                const [px, py] = toPx(f.activeSeal.verts[i][0], f.activeSeal.verts[i][1]); ctx.lineTo(px, py);
            }
            ctx.closePath();
            ctx.fillStyle = "rgba(192,132,252,0.28)"; ctx.fill();
            ctx.strokeStyle = "#fde047"; ctx.lineWidth = 4; ctx.stroke(); ctx.restore();
        }
        if (f.grappleRope && f.grappleRope.length >= 2) {
            ctx.save(); ctx.strokeStyle = "#fde68a"; ctx.lineWidth = 3;
            ctx.beginPath();
            const [r0x, r0y] = toPx(f.grappleRope[0][0], f.grappleRope[0][1]); ctx.moveTo(r0x, r0y);
            for (let i = 1; i < f.grappleRope.length; i++) {
                const [rx, ry] = toPx(f.grappleRope[i][0], f.grappleRope[i][1]); ctx.lineTo(rx, ry);
            }
            ctx.stroke(); ctx.restore();
        }

        // Boss Sigil (PolygonFont2d vector crest behind boss!)
        const [bx, by] = toPx(f.boss.x, f.boss.y + Math.sin(t * 3.6) * 0.14);
        const br = f.boss.r * scale;
        if (f.boss.sigil?.length >= 3) {
            ctx.save();
            ctx.translate(bx, by); ctx.rotate(t * 0.45);
            const sigS = br * (f.boss.phase === 2 ? 3.2 : 2.3);
            ctx.beginPath();
            ctx.moveTo(f.boss.sigil[0][0] * sigS, f.boss.sigil[0][1] * sigS);
            for (let i = 1; i < f.boss.sigil.length; i++)
                ctx.lineTo(f.boss.sigil[i][0] * sigS, f.boss.sigil[i][1] * sigS);
            ctx.closePath();
            ctx.strokeStyle = f.spec.accent + (f.boss.phase === 2 ? "66" : "30");
            ctx.lineWidth = 2; ctx.stroke();
            ctx.restore();
        }

        // MarchingQuads contours & ConvexHull2 shield hull
        if (f.boss.metaballs?.length) {
            ctx.save(); ctx.strokeStyle = f.spec.accent + "bb"; ctx.lineWidth = 2.4;
            ctx.beginPath();
            for (const seg of f.boss.metaballs) {
                const [ax, ay] = toPx(seg[0], seg[1]); const [bxx, byy] = toPx(seg[2], seg[3]);
                ctx.moveTo(ax, ay); ctx.lineTo(bxx, byy);
            }
            ctx.stroke(); ctx.restore();
        }
        if (f.boss.shieldHull?.length >= 3) {
            ctx.save(); ctx.beginPath();
            const [h0x, h0y] = toPx(f.boss.shieldHull[0][0], f.boss.shieldHull[0][1]); ctx.moveTo(h0x, h0y);
            for (let i = 1; i < f.boss.shieldHull.length; i++) {
                const [hx, hy] = toPx(f.boss.shieldHull[i][0], f.boss.shieldHull[i][1]); ctx.lineTo(hx, hy);
            }
            ctx.closePath(); ctx.fillStyle = f.spec.accent + "22"; ctx.fill();
            ctx.strokeStyle = f.spec.accent; ctx.lineWidth = 2.4; ctx.stroke(); ctx.restore();
        }
        for (const dc of f.boss.decoys || []) {
            const [dx, dy] = toPx(dc.x, dc.y);
            drawFitted(ctx, "ghost_" + f.boss.id, dx, dy, dc.r * 2.5 * scale, dc.r * 2.5 * scale, false, 0, 0.36);
        }
        if (f.boss.chargeTelegraph) {
            const [, cy] = toPx(0, f.boss.chargeY);
            ctx.strokeStyle = Math.sin(t * 28) > 0 ? "rgba(251,113,133,0.92)" : "rgba(253,224,71,0.75)";
            ctx.lineWidth = 3; ctx.setLineDash([10, 6]);
            ctx.beginPath(); ctx.moveTo(0, cy); ctx.lineTo(vw, cy); ctx.stroke(); ctx.setLineDash([]);
        }

        // Boss sprite
        const bGlow = ctx.createRadialGradient(bx, by, br * 0.2, bx, by, br * 2.2);
        bGlow.addColorStop(0, f.boss.hitFlash ? "rgba(255,255,255,0.7)" : f.spec.accent + "55");
        bGlow.addColorStop(1, "rgba(0,0,0,0)");
        ctx.fillStyle = bGlow; ctx.beginPath(); ctx.arc(bx, by, br * 2.2, 0, Math.PI * 2); ctx.fill();
        drawFitted(ctx, "ghost_" + f.boss.id, bx, by, br * 2.9, br * 2.9, f.lighter.x < f.boss.x, f.boss.staggered ? Math.sin(t * 12) * 0.18 : Math.sin(t * 2.2) * 0.05, f.boss.invisible ? 0.16 : 1.0);
        if (f.boss.staggered || f.boss.lured) {
            ctx.fillStyle = "#fde047"; ctx.font = "bold 16px system-ui"; ctx.textAlign = "center";
            ctx.fillText(f.boss.lured ? "♪" : "✦ STUN ✦", bx, by - br * 1.45); ctx.textAlign = "left";
        }

        drawHero(ctx, f.tinkerer, false, toPx, scale, t);
        drawHero(ctx, f.lighter, true, toPx, scale, t);

        for (const p of f.projectiles || []) {
            const [px, py] = toPx(p.x, p.y);
            ctx.fillStyle = p.reflected ? "#ffffff" : p.salt ? "#e2e8f0" : p.player ? "#fde047" : p.icicle ? "#67e8f9" : p.ember ? "#fb923c" : p.debris ? "#a16207" : "#fb7185";
            ctx.strokeStyle = p.reflected ? "#fde047" : p.player ? "#fffbeb" : "#1e1b2e";
            ctx.lineWidth = p.reflected ? 3 : 1.6;
            ctx.beginPath(); ctx.arc(px, py, Math.max(4, p.r * scale), 0, Math.PI * 2); ctx.fill(); ctx.stroke();
        }
        for (let i = particles.length - 1; i >= 0; i--) {
            const pt = particles[i]; pt.life -= 0.016;
            if (pt.life <= 0) { particles.splice(i, 1); continue; }
            pt.x += pt.vx * 0.016; pt.y += pt.vy * 0.016; pt.vy -= 9.5 * 0.016;
            const [px, py] = toPx(pt.x, pt.y);
            ctx.globalAlpha = pt.life / pt.max; ctx.fillStyle = pt.color;
            ctx.beginPath(); ctx.arc(px, py, pt.sz, 0, Math.PI * 2); ctx.fill();
        }
        ctx.globalAlpha = 1;
        ctx.restore();
    }

    function syncHud(f) {
        const isDe = f.lang === "de";
        const set = (id, text, bad = false) => {
            const el = document.getElementById(id);
            if (!el) return;
            el.textContent = text;
            if (el.tagName === "STRONG") el.classList.toggle("bad", bad);
        };
        set("hud-arena", f.spec.arena);
        set("hud-lhearts", f.lighter.needsRevive ? "L ✦" : "L " + "♥".repeat(Math.max(0, f.lighter.hearts)) + "♡".repeat(Math.max(0, f.lighter.maxHearts - f.lighter.hearts)));
        set("hud-thearts", f.tinkerer.needsRevive ? "T ✦" : "T " + "♥".repeat(Math.max(0, f.tinkerer.hearts)) + "♡".repeat(Math.max(0, f.tinkerer.maxHearts - f.tinkerer.hearts)));
        set("hud-boss-txt", `${f.spec.name} P${f.boss.phase} · ${f.boss.hp}/${f.boss.maxHp}${f.boss.shield ? " 🛡" : ""}`);
        set("hud-timer", formatTime(f.speedrun));
        const bi = document.getElementById("hud-boss-img");
        const bSrc = bossImgSrc(f.boss.id);
        if (bi && bi.getAttribute("src") !== bSrc) bi.setAttribute("src", bSrc);
        const deEvents = {
            "Blast the ectoplasm barrier & catch Dustwick!": "Ektoplasma durchbrechen & Staubwicht fangen!",
            "Carved ectoplasm barrier!": "Loch in die Ektoplasma-Barriere gegraben!",
            "Ectoplasm barrier blasted open!": "Ektoplasma-Barriere aufgebrochen!",
            "Stained-glass window shattered!": "Buntglasfenster zersplittert!",
            "Frostbell — Clock Tower!": "Frostglock — Uhrturm!",
            "Clatterkin — Great Kitchen!": "Klapperknirps — Große Küche!",
            "Hushmire — Glass Conservatory!": "Stillmoor — Wintergarten!",
            "Inkwell — Tower Library!": "Tintenfeder — Turmbibliothek!",
            "Emberwisp — Boiler Cellar!": "Glutfunke — Heizkeller!",
            "Dustwick — Moonlit Courtyard!": "Staubwicht — Mondhof!",
            "The Collector — Grand Belfry!": "Der Sammler — Großer Glockenturm!",
            "MIRROR PARRY! Reflected straight back!": "SPIEGEL-PARADE! Direkt zurückgeworfen!",
            "Music Box playing — luring the boss!": "Spieluhr läuft — lockt den Boss!",
            "SALT-LIGHT SEAL! Massive 3× banish hit!": "SALZ-LICHT-SIEGEL! 3× Schaden!",
            "Salt Shield stopped the charge! Stunned!": "Salz-Schild blockt! Boss betäubt!"
        };
        set("hud-event", (isDe && deEvents[f.lastEvent]) ? deEvents[f.lastEvent] : (f.lastEvent || ""));

        const panel = document.getElementById("pf-checks");
        if (panel) panel.classList.toggle("hidden", !f.showDebug);
        const c = f.checks;
        set("chk-carve", f.spec.hasBarrier ? `${c.carves} (${c.carveDelta} ${c.carveOk ? "ok" : "FAIL"})` : "n/a", f.spec.hasBarrier && !c.carveOk);
        set("chk-shatter", !f.spec.hasPane ? "n/a" : c.shattered ? `${c.shardCount} tris (${c.shatterDelta} ${c.shatterOk ? "ok" : "FAIL"})` : "intact", f.spec.hasPane && c.shattered && !c.shatterOk);
        set("chk-bp", `${c.bpChecks} (${c.bpOk ? "ok" : "FAIL"})`, !c.bpOk);
        set("chk-mq", String(c.metaballSegs));
        set("chk-hull", String(c.hullVerts));
        set("chk-sigil", String(c.sigilVerts || 0));
        set("chk-seals", String(c.seals));
        set("chk-hash", c.hash);

        const vm = document.getElementById("pf-victory");
        if (vm) {
            vm.classList.toggle("open", f.status === "Victory");
            if (f.status === "Victory") {
                const vi = document.getElementById("pf-victory-img");
                if (vi && vi.getAttribute("src") !== bSrc) vi.setAttribute("src", bSrc);
                set("pf-victory-title", isDe ? `${f.spec.name} gefangen!` : `${f.spec.name} Caught!`);
                set("pf-victory-stats", `${formatTime(f.speedrun)} · ${isDe ? "Hinweise" : "Clues"}: ${f.clues}/2 · ${isDe ? "Paraden" : "Parries"}: ${f.parries} · ${isDe ? "Siegel" : "Seals"}: ${f.seals}`);
                const bestKey = `ll_pf_best_${f.boss.id}_${f.difficulty}`;
                if (lastVictoryBoss !== bestKey) {
                    lastVictoryBoss = bestKey;
                    try {
                        const prev = parseFloat(localStorage.getItem(bestKey) || "99999");
                        if (f.speedrun < prev) localStorage.setItem(bestKey, String(f.speedrun));
                    } catch { }
                }
                let bestTxt = "";
                try {
                    const b = parseFloat(localStorage.getItem(bestKey) || "0");
                    if (b > 0) bestTxt = `${isDe ? "Bestzeit" : "Best"} (${f.difficulty}): ${formatTime(b)}`;
                } catch { }
                set("pf-victory-best", bestTxt);
            } else {
                lastVictoryBoss = null;
            }
        }
    }

    async function loop(now) {
        if (!running) return;
        const dt = Math.min(0.05, Math.max(0.001, (now - lastTime) * 0.001));
        lastTime = now;

        const { g0, g1 } = pollGamepads();
        const tMove = (touchHeld.right ? 1 : 0) - (touchHeld.left ? 1 : 0);
        const p0Move = ((p0Held.right ? 1 : 0) - (p0Held.left ? 1 : 0)) || g0.mx || (activeSolo === 0 ? tMove : 0);
        const p1Move = ((p1Held.right ? 1 : 0) - (p1Held.left ? 1 : 0)) || g1.mx || (activeSolo === 1 ? tMove : 0);

        const i0j = p0Q.jump, i0d = p0Q.dash, i0p = p0Q.pulse, i0s = p0Q.seal;
        const i1j = p1Q.jump, i1d = p1Q.dash, i1p = p1Q.pulse, i1g = p1Q.grapple, i1t = p1Q.trap, i1m = p1Q.music, i1s = p1Q.seal;
        p0Q.jump = p0Q.dash = p0Q.pulse = p0Q.seal = false;
        p1Q.jump = p1Q.dash = p1Q.pulse = p1Q.grapple = p1Q.trap = p1Q.music = p1Q.seal = false;

        try {
            const json = await bridge.invokeMethodAsync(
                "StepCoopFrame", dt,
                p0Move, p0Held.jump || g0.jumpHeld || (activeSolo === 0 && touchHeld.jump), i0j, i0d, i0p, p0Held.parry || g0.parryHeld, i0s,
                p1Move, p1Held.jump || g1.jumpHeld || (activeSolo === 1 && touchHeld.jump), i1j, i1d, i1p, i1g, i1t, i1m, i1s
            );
            latestFrame = JSON.parse(json);
            if (latestFrame.sfx?.length) {
                for (const s of latestFrame.sfx) {
                    window.PlatformerAudio?.play?.(s);
                    if (s === "shatter") spawnBurst(latestFrame.arenaOffsetX + 13.8, 9.9, "#a5f3fc", 18);
                    else if (s === "carve") spawnBurst(latestFrame.arenaOffsetX + 8.4, 3.2, "#5eead4", 12);
                    else if (s === "parry" || s === "seal" || s === "big_hit") spawnBurst(latestFrame.boss.x, latestFrame.boss.y, "#fde047", 16);
                }
            }
            const canvas = document.getElementById("pf-canvas");
            if (canvas) drawFrame(canvas, latestFrame);
            syncHud(latestFrame);
        } catch (err) {
            console.error("Platformer loop error:", err);
        }
        rafId = requestAnimationFrame(loop);
    }

    function start(ref) {
        bridge = ref; running = true; lastTime = performance.now();
        loadArt();
        window.addEventListener("keydown", onKeyDown);
        window.addEventListener("keyup", onKeyUp);
        bindTouch();
        document.getElementById("pf-canvas")?.addEventListener("pointerdown", (e) => {
            unlockAudio();
            if (e.pointerType === "mouse") (activeSolo === 0 ? p0Q : p1Q).pulse = true;
        });
        rafId = requestAnimationFrame(loop);
    }

    function stop() {
        running = false;
        if (rafId) cancelAnimationFrame(rafId);
        window.removeEventListener("keydown", onKeyDown);
        window.removeEventListener("keyup", onKeyUp);
    }

    function loadBoss(id) { particles.length = 0; camWorldX = 0; if (bridge) bridge.invokeMethodAsync("LoadBoss", id); }
    function restart() { particles.length = 0; camWorldX = 0; if (bridge) bridge.invokeMethodAsync("ResetRun"); }
    function setLang(l) { if (bridge) bridge.invokeMethodAsync("SetLanguage", l); }
    function setDifficulty(d) { if (bridge) bridge.invokeMethodAsync("SetDifficulty", d); }
    function setScrollingMode(s) { camWorldX = 0; if (bridge) bridge.invokeMethodAsync("SetScrollingMode", s); }
    function skipToBoss() { if (bridge) bridge.invokeMethodAsync("SkipToBoss"); }
    function setActiveSolo(r) { activeSolo = r; if (bridge) bridge.invokeMethodAsync("SetActiveSoloRole", r); }
    function toggleBuddy() { if (bridge) bridge.invokeMethodAsync("ToggleBuddy"); }
    function toggleDebug() { if (bridge) bridge.invokeMethodAsync("ToggleDebug"); }
    function demoCarveAndShatter() { if (bridge) bridge.invokeMethodAsync("DemoCarveAndShatter"); }

    return { start, stop, loadBoss, restart, setLang, setDifficulty, setScrollingMode, skipToBoss, setActiveSolo, toggleBuddy, toggleDebug, demoCarveAndShatter, getSnapshot: () => latestFrame };
})();
