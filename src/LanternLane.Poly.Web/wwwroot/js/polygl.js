// Lantern Lane Variant 2 — WebGL2 textured polygon-mesh renderer + Canvas 2D rim/wireframe/HUD overlay.
// Every foreground object (terrain, ectoplasm wall, stained glass, soft blob, hero, boss, lantern ring)
// is drawn directly from packed triangle buffers emitted by LanternLane.Poly.Core.
window.LanternPolyGL = (() => {
    let bridge = null;
    let gl = null;
    let prog = null;
    let vbo = null;
    let textures = [];
    let rafId = null;
    let running = false;
    let lastTime = 0;
    let showWire = false;
    let benchS2 = false;
    let latestFrame = null;
    let s2Buf = null;
    let s2Frames = 0;
    let s2AccMs = 0;
    let s2Fps = 0;
    let s2UploadMs = 0;
    let s2LastReset = 0;

    const held = { l: false, r: false, j: false };
    const queued = { j: false, d: false, f: false, c: false, g: false };

    const VS = `#version 300 es
        in vec2 aPos;
        in vec2 aUv;
        uniform vec2 uView;
        uniform vec2 uOffset;
        out vec2 vUv;
        void main() {
            vec2 ndc = ((aPos + uOffset) / uView) * 2.0 - 1.0;
            gl_Position = vec4(ndc, 0.0, 1.0);
            vUv = aUv;
        }`;

    const FS = `#version 300 es
        precision mediump float;
        in vec2 vUv;
        uniform sampler2D uTex;
        uniform float uSolidGold;
        uniform float uTintAlpha;
        out vec4 fragColor;
        void main() {
            if (uSolidGold > 0.5) {
                fragColor = vec4(1.0, 0.86, 0.30, 0.28);
                return;
            }
            vec4 c = texture(uTex, vUv);
            if (c.a < 0.08) discard;
            fragColor = vec4(c.rgb, c.a * uTintAlpha);
        }`;

    const matSources = [
        ["img/mat_stone.jpg?v=1", true],
        ["img/mat_ectoplasm.jpg?v=1", true],
        ["img/mat_glass.jpg?v=1", true],
        ["img/mat_wood.jpg?v=1", true],
        ["img/mat_ice.jpg?v=1", true],
        ["img/skin_lighter.png?v=1", false],
        ["img/shared/ghost_dustwick.png", false]
    ];

    function compile(type, src) {
        const s = gl.createShader(type);
        gl.shaderSource(s, src);
        gl.compileShader(s);
        if (!gl.getShaderParameter(s, gl.COMPILE_STATUS))
            throw new Error(gl.getShaderInfoLog(s) || "shader error");
        return s;
    }

    function initGL(canvas) {
        gl = canvas.getContext("webgl2", { alpha: true, antialias: true, premultipliedAlpha: false });
        if (!gl) { console.error("WebGL2 unavailable"); return false; }
        prog = gl.createProgram();
        gl.attachShader(prog, compile(gl.VERTEX_SHADER, VS));
        gl.attachShader(prog, compile(gl.FRAGMENT_SHADER, FS));
        gl.linkProgram(prog);
        if (!gl.getProgramParameter(prog, gl.LINK_STATUS))
            throw new Error(gl.getProgramInfoLog(prog) || "link error");
        gl.useProgram(prog);
        vbo = gl.createBuffer();
        gl.enable(gl.BLEND);
        gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA);

        textures = matSources.map(([src, repeat]) => {
            const tex = gl.createTexture();
            gl.bindTexture(gl.TEXTURE_2D, tex);
            // 1x1 fallback pixel until image loads
            gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, 1, 1, 0, gl.RGBA, gl.UNSIGNED_BYTE, new Uint8Array([90, 110, 145, 255]));
            const wrap = repeat ? gl.REPEAT : gl.CLAMP_TO_EDGE;
            gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, wrap);
            gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, wrap);
            gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR);
            gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
            const im = new Image();
            im.onload = () => {
                gl.bindTexture(gl.TEXTURE_2D, tex);
                gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, im);
                if (repeat) gl.generateMipmap(gl.TEXTURE_2D);
                else gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR);
            };
            im.src = src;
            return tex;
        });
        return true;
    }

    function ensureS2Buffer() {
        if (s2Buf) return;
        const tris = 5000;
        s2Buf = new Float32Array(tris * 3 * 4);
        for (let i = 0; i < tris; i++) {
            const cx = (i % 100) * 0.28;
            const cy = Math.floor(i / 100) * 0.26 + 0.5;
            const r = 0.14;
            const base = i * 12;
            s2Buf[base] = cx; s2Buf[base + 1] = cy + r; s2Buf[base + 2] = 0.5; s2Buf[base + 3] = 0;
            s2Buf[base + 4] = cx - r; s2Buf[base + 5] = cy - r; s2Buf[base + 6] = 0; s2Buf[base + 7] = 1;
            s2Buf[base + 8] = cx + r; s2Buf[base + 9] = cy - r; s2Buf[base + 10] = 1; s2Buf[base + 11] = 1;
        }
    }

    function renderFrame(glCanvas, ovCanvas, f) {
        const dpr = Math.min(window.devicePixelRatio || 1, 2);
        const vw = glCanvas.clientWidth, vh = glCanvas.clientHeight;
        if (glCanvas.width !== Math.round(vw * dpr) || glCanvas.height !== Math.round(vh * dpr)) {
            glCanvas.width = Math.round(vw * dpr); glCanvas.height = Math.round(vh * dpr);
            ovCanvas.width = glCanvas.width; ovCanvas.height = glCanvas.height;
        }
        const scale = Math.min(vw / f.w, vh / f.h);
        const ox = (vw - f.w * scale) * 0.5 / scale;
        const oy = (vh - f.h * scale) * 0.5 / scale;
        const viewW = vw / scale, viewH = vh / scale;

        // 1. WebGL2 textured polygon batches
        gl.viewport(0, 0, glCanvas.width, glCanvas.height);
        gl.clearColor(0, 0, 0, 0);
        gl.clear(gl.COLOR_BUFFER_BIT);
        gl.useProgram(prog);
        gl.uniform2f(gl.getUniformLocation(prog, "uView"), viewW, viewH);
        gl.uniform2f(gl.getUniformLocation(prog, "uOffset"), ox, oy);
        const aPos = gl.getAttribLocation(prog, "aPos");
        const aUv = gl.getAttribLocation(prog, "aUv");
        gl.enableVertexAttribArray(aPos);
        gl.enableVertexAttribArray(aUv);
        gl.bindBuffer(gl.ARRAY_BUFFER, vbo);
        gl.vertexAttribPointer(aPos, 2, gl.FLOAT, false, 16, 0);
        gl.vertexAttribPointer(aUv, 2, gl.FLOAT, false, 16, 8);

        if (benchS2) {
            ensureS2Buffer();
            const t0 = performance.now();
            const wob = Math.sin(t0 * 0.005) * 0.08;
            for (let i = 0; i < 200; i++) s2Buf[i * 12 + 1] += wob * 0.1;
            gl.bufferData(gl.ARRAY_BUFFER, s2Buf, gl.DYNAMIC_DRAW);
            s2UploadMs = performance.now() - t0;
            gl.activeTexture(gl.TEXTURE0);
            gl.bindTexture(gl.TEXTURE_2D, textures[1]);
            gl.uniform1f(gl.getUniformLocation(prog, "uSolidGold"), 0.0);
            gl.uniform1f(gl.getUniformLocation(prog, "uTintAlpha"), 0.92);
            gl.drawArrays(gl.TRIANGLES, 0, 5000 * 3);
            s2Frames++;
            if (t0 - s2LastReset >= 500) {
                s2Fps = Math.round(s2Frames * 1000 / (t0 - s2LastReset));
                s2Frames = 0; s2LastReset = t0;
            }
        } else {
            // Group triangles by material ID (f.verts = [x,y,u,v,matId,cutFlag] * 3)
            const buckets = Array.from({ length: 8 }, () => []);
            const src = f.verts;
            for (let i = 0; i < src.length; i += 18) {
                const mat = Math.max(0, Math.min(7, Math.round(src[i + 4])));
                const b = buckets[mat];
                for (let c = 0; c < 3; c++) {
                    const p = i + c * 6;
                    b.push(src[p], src[p + 1], src[p + 2], src[p + 3]);
                }
            }
            const uGold = gl.getUniformLocation(prog, "uSolidGold");
            const uAlpha = gl.getUniformLocation(prog, "uTintAlpha");
            const uTex = gl.getUniformLocation(prog, "uTex");
            gl.uniform1i(uTex, 0);
            for (let m = 0; m < 8; m++) {
                const b = buckets[m];
                if (!b.length) continue;
                gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(b), gl.DYNAMIC_DRAW);
                gl.uniform1f(uGold, m === 7 ? 1.0 : 0.0);
                gl.uniform1f(uAlpha, m === 2 ? 0.85 : m === 1 ? 0.90 : 1.0);
                if (m < 7) { gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, textures[m]); }
                gl.drawArrays(gl.TRIANGLES, 0, b.length / 4);
            }
        }

        // 2. Crisp Canvas 2D boundary outlines, cut-rim glow, wireframe & bolts
        const ctx = ovCanvas.getContext("2d");
        ctx.save(); ctx.scale(dpr, dpr); ctx.clearRect(0, 0, vw, vh);
        const toPx = (wx, wy) => [(wx + ox) * scale, vh - (wy + oy) * scale];

        if (!benchS2) {
            if (showWire) {
                ctx.strokeStyle = "rgba(186,230,253,0.34)"; ctx.lineWidth = 1;
                ctx.beginPath();
                const v = f.verts;
                for (let i = 0; i < v.length; i += 18) {
                    const [x0, y0] = toPx(v[i], v[i + 1]);
                    const [x1, y1] = toPx(v[i + 6], v[i + 7]);
                    const [x2, y2] = toPx(v[i + 12], v[i + 13]);
                    ctx.moveTo(x0, y0); ctx.lineTo(x1, y1); ctx.lineTo(x2, y2); ctx.closePath();
                }
                ctx.stroke();
            }
            const e = f.edges;
            ctx.lineWidth = 2.0; ctx.strokeStyle = "rgba(8,12,26,0.92)";
            ctx.beginPath();
            for (let i = 0; i < e.length; i += 5) {
                if (e[i + 4] > 0.5) continue;
                const [ax, ay] = toPx(e[i], e[i + 1]); const [bx, by] = toPx(e[i + 2], e[i + 3]);
                ctx.moveTo(ax, ay); ctx.lineTo(bx, by);
            }
            ctx.stroke();

            // Glowing newly-cut rim edges (flag === 1)!
            ctx.lineWidth = 4.5; ctx.strokeStyle = "rgba(94,234,212,0.45)";
            ctx.beginPath();
            for (let i = 0; i < e.length; i += 5) {
                if (e[i + 4] < 0.5 || e[i + 4] > 1.5) continue;
                const [ax, ay] = toPx(e[i], e[i + 1]); const [bx, by] = toPx(e[i + 2], e[i + 3]);
                ctx.moveTo(ax, ay); ctx.lineTo(bx, by);
            }
            ctx.stroke();
            ctx.lineWidth = 2.0; ctx.strokeStyle = "#fef08a";
            ctx.stroke();

            // Glowing golden magic edges (flag === 2: Salt-Light Seal & Dustwick lantern ring)!
            ctx.lineWidth = 6.5; ctx.strokeStyle = "rgba(251,191,36,0.40)";
            ctx.beginPath();
            for (let i = 0; i < e.length; i += 5) {
                if (e[i + 4] < 1.5) continue;
                const [ax, ay] = toPx(e[i], e[i + 1]); const [bx, by] = toPx(e[i + 2], e[i + 3]);
                ctx.moveTo(ax, ay); ctx.lineTo(bx, by);
            }
            ctx.stroke();
            ctx.lineWidth = 2.2; ctx.strokeStyle = "#fde68a";
            ctx.stroke();

            // Lantern beam emitter orb at (5.2, 3.6)
            const [ex, ey] = toPx(5.2, 3.6);
            const eg = ctx.createRadialGradient(ex, ey, 2, ex, ey, 16);
            eg.addColorStop(0, "rgba(254, 249, 195, 0.95)");
            eg.addColorStop(0.45, "rgba(251, 191, 36, 0.55)");
            eg.addColorStop(1, "rgba(251, 191, 36, 0)");
            ctx.fillStyle = eg; ctx.beginPath(); ctx.arc(ex, ey, 16, 0, Math.PI * 2); ctx.fill();
            ctx.fillStyle = "#fef9c3"; ctx.strokeStyle = "#b45309"; ctx.lineWidth = 1.6;
            ctx.beginPath(); ctx.arc(ex, ey, 5, 0, Math.PI * 2); ctx.fill(); ctx.stroke();

            // Clipped golden Mirror Beam (Clipper2Polygons.ClipPolyLines output!)
            if (f.beam && Array.isArray(f.beam.segs)) {
                const drawSegs = (lw, col) => {
                    ctx.lineWidth = lw; ctx.strokeStyle = col; ctx.lineCap = "round"; ctx.lineJoin = "round";
                    ctx.beginPath();
                    for (const pl of f.beam.segs) {
                        if (!pl || pl.length < 2) continue;
                        const [sx, sy] = toPx(pl[0][0], pl[0][1]);
                        ctx.moveTo(sx, sy);
                        for (let i = 1; i < pl.length; i++) {
                            const [px, py] = toPx(pl[i][0], pl[i][1]);
                            ctx.lineTo(px, py);
                        }
                    }
                    ctx.stroke();
                };
                const glowAlpha = f.beam.hitBoss ? 0.52 : 0.34;
                drawSegs(f.beam.hitBoss ? 14 : 10, `rgba(251,191,36,${glowAlpha})`);
                drawSegs(4.8, "rgba(253,224,71,0.78)");
                drawSegs(2.0, "#fef9c3");
                // Spark flare at end of first segment (wall impact or mirror bounce)
                if (f.beam.segs.length > 0) {
                    const lastPl = f.beam.segs[f.beam.segs.length - 1];
                    const endPt = lastPl[lastPl.length - 1];
                    const [fx, fy] = toPx(endPt[0], endPt[1]);
                    ctx.fillStyle = f.beam.blocked ? "#5eead4" : "#fef08a";
                    ctx.beginPath(); ctx.arc(fx, fy, f.beam.blocked ? 5.5 : 7, 0, Math.PI * 2); ctx.fill();
                }
            }

            // Angled brass mirror stand with distinct reflective front face (+normal)
            if (f.mirror) {
                const m = f.mirror;
                const [ax, ay] = toPx(m.ax, m.ay);
                const [bx, by] = toPx(m.bx, m.by);
                const mx = (m.ax + m.bx) * 0.5, my = (m.ay + m.by) * 0.5;
                const [mcx, mcy] = toPx(mx, my);
                const [, floorY] = toPx(mx, 1.5);
                // Pedestal leg to stone floor
                ctx.strokeStyle = "#78350f"; ctx.lineWidth = 4.5;
                ctx.beginPath(); ctx.moveTo(mcx, mcy + 2); ctx.lineTo(mcx, floorY); ctx.stroke();
                ctx.fillStyle = "#b45309"; ctx.fillRect(mcx - 14, floorY - 5, 28, 5);
                // Dark wooden backing offset slightly opposite normal
                const bkx = -m.nx * 0.08, bky = -m.ny * 0.08;
                const [abx, aby] = toPx(m.ax + bkx, m.ay + bky);
                const [bbx, bby] = toPx(m.bx + bkx, m.by + bky);
                ctx.strokeStyle = "#451a03"; ctx.lineWidth = 7; ctx.lineCap = "round";
                ctx.beginPath(); ctx.moveTo(abx, aby); ctx.lineTo(bbx, bby); ctx.stroke();
                // Reflective front glass face (+normal side)
                ctx.strokeStyle = "#67e8f9"; ctx.lineWidth = 3.5;
                ctx.beginPath(); ctx.moveTo(ax, ay); ctx.lineTo(bx, by); ctx.stroke();
                ctx.strokeStyle = "#ecfeff"; ctx.lineWidth = 1.4;
                ctx.beginPath(); ctx.moveTo(ax, ay); ctx.lineTo(bx, by); ctx.stroke();
                // Tiny chevron showing reflective side (+normal)
                const [nxp, nyp] = toPx(mx + m.nx * 0.35, my + m.ny * 0.35);
                ctx.strokeStyle = "rgba(103,232,249,0.75)"; ctx.lineWidth = 1.4;
                ctx.beginPath(); ctx.moveTo(mcx, mcy); ctx.lineTo(nxp, nyp); ctx.stroke();
            }

            for (const b of f.bolts) {
                const [px, py] = toPx(b[0], b[1]);
                ctx.fillStyle = "#fde047"; ctx.strokeStyle = "#fff"; ctx.lineWidth = 1.5;
                ctx.beginPath(); ctx.arc(px, py, 6, 0, Math.PI * 2); ctx.fill(); ctx.stroke();
            }
        }
        ctx.restore();
    }

    function syncHud(f) {
        const set = (id, t, bad = false) => { const el = document.getElementById(id); if (!el) return; el.textContent = t; if (el.tagName === "STRONG") el.classList.toggle("bad", bad); };
        const o = f.oracle;
        set("pv-boss", `Dustwick P${f.bossPhase} · ${f.bossHp}/12`);
        set("pv-mesh", benchS2 ? `S2 5,000 tris · ${s2Fps} fps · ${s2UploadMs.toFixed(2)} ms` : `${f.triCount} tris · ${f.stepMs} ms`);
        set("pv-event", f.lastEvent);
        set("or-cut", `${o.cuts} (ΔA=${o.cutErr} ${o.cutsOk ? "ok" : "FAIL"})`, !o.cutsOk);
        set("or-shatter", o.shattered ? `${o.shards} tris (ΔA=${o.shatterErr} ${o.shatterOk ? "ok" : "FAIL"})` : "intact", o.shattered && !o.shatterOk);
        set("or-blobs", String(f.blobCount ?? o.blobCount ?? 2), false);
        set("or-seals", String(f.sealsCast ?? 0), false);
        const beamState = f.beam ? (f.beam.blocked ? "blocked" : (f.beam.hitBoss ? "HIT BOSS" : (f.beam.hitMirror ? "reflect" : "open"))) : "?";
        set("or-beam", beamState, f.beam?.blocked ?? false);
        set("or-flip", String(o.flipped), o.flipped > 0);
        set("or-blob", `${o.blobDrift}%`, !o.blobsOk);
        set("or-bp", `${o.bpChecks} (${o.bpOk ? "ok" : "FAIL"})`, !o.bpOk);
        set("or-fin", o.finite ? "ok" : "NaN!", !o.finite);
        set("or-hash", o.hash);
    }

    async function loop(now) {
        if (!running) return;
        const dt = Math.min(0.05, Math.max(0.001, (now - lastTime) * 0.001)); lastTime = now;
        const mv = (held.r ? 1 : 0) - (held.l ? 1 : 0);
        const q = { ...queued };
        queued.j = queued.d = queued.f = queued.c = queued.g = false;
        try {
            const json = await bridge.invokeMethodAsync("StepFrame", dt, mv, held.j, q.j, q.d, q.f, q.c, q.g);
            latestFrame = JSON.parse(json);
            renderFrame(document.getElementById("pv-gl"), document.getElementById("pv-ov"), latestFrame);
            syncHud(latestFrame);
        } catch (err) { console.error("PolyGL error:", err); }
        rafId = requestAnimationFrame(loop);
    }

    function onDown(e) {
        if (["ArrowLeft", "ArrowRight", "Space"].includes(e.code)) e.preventDefault();
        if (e.code === "KeyA" || e.code === "ArrowLeft") held.l = true;
        if (e.code === "KeyD" || e.code === "ArrowRight") held.r = true;
        if (e.code === "KeyW" || e.code === "Space") { if (!held.j) queued.j = true; held.j = true; }
        if (e.code === "ShiftLeft") queued.d = true;
        if (e.code === "KeyF") queued.f = true;
        if (e.code === "KeyC") queued.c = true;
        if (e.code === "KeyG") queued.g = true;
        if (e.code === "KeyV") toggleBlobs();
        if (e.code === "KeyE") castSeal();
    }
    function onUp(e) {
        if (e.code === "KeyA" || e.code === "ArrowLeft") held.l = false;
        if (e.code === "KeyD" || e.code === "ArrowRight") held.r = false;
        if (e.code === "KeyW" || e.code === "Space") held.j = false;
    }

    function bindTouch() {
        document.querySelectorAll("[data-pv-h]").forEach(el => {
            const k = el.getAttribute("data-pv-h");
            el.onpointerdown = (e) => { e.preventDefault(); if (k === "j" && !held.j) queued.j = true; held[k] = true; };
            const up = (e) => { e.preventDefault(); held[k] = false; };
            el.onpointerup = up; el.onpointercancel = up; el.onpointerleave = up;
        });
        document.querySelectorAll("[data-pv-a]").forEach(el => {
            const k = el.getAttribute("data-pv-a");
            el.onpointerdown = (e) => {
                e.preventDefault();
                if (k === "v") toggleBlobs();
                else if (k === "e") castSeal();
                else queued[k] = true;
            };
        });
    }

    function start(ref) {
        bridge = ref; running = true; lastTime = performance.now(); s2LastReset = lastTime;
        if (!initGL(document.getElementById("pv-gl"))) return;
        window.addEventListener("keydown", onDown); window.addEventListener("keyup", onUp);
        bindTouch();
        rafId = requestAnimationFrame(loop);
    }
    function stop() {
        running = false; if (rafId) cancelAnimationFrame(rafId);
        window.removeEventListener("keydown", onDown); window.removeEventListener("keyup", onUp);
    }
    function demoCut() { if (bridge) bridge.invokeMethodAsync("DemoCutAndShatter"); }
    function toggleBlobs() { if (bridge) bridge.invokeMethodAsync("ToggleBlobs"); }
    function castSeal() { if (bridge) bridge.invokeMethodAsync("CastSeal"); }
    function reset() { if (bridge) bridge.invokeMethodAsync("Reset"); }
    function toggleWire() { showWire = !showWire; }
    function toggleS2() { benchS2 = !benchS2; s2Frames = 0; s2LastReset = performance.now(); }
    async function benchS1() {
        if (!bridge) return;
        const r = JSON.parse(await bridge.invokeMethodAsync("RunS1Bench"));
        const el = document.getElementById("or-bench");
        if (el) el.textContent = `S1 WASM: ${r.avgMs} ms/tick (${r.tris} tris)`;
    }
    return { start, stop, demoCut, toggleBlobs, castSeal, reset, toggleWire, toggleS2, benchS1, getSnapshot: () => latestFrame };
})();
