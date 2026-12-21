// Lantern Lane Variant 2 — Phase 3 All-In WebGL2 polygonal engine.
// Renders textured deforming meshes (11 materials), animated ectoplasm/glass shaders,
// Hushmire's Clipper2-carved mist blanket, volumetric VisibilityLight2d lantern shafts,
// chained multi-mirror laser bank shots, Floater (2003) MVC boss cage overlay,
// freehand mouse/touch Draw-to-Seal (Arrangement2d) and Draw-to-Slash, sparks, fireflies, and Web Audio.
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
    let showOracles = true;
    let benchS2 = false;
    let latestFrame = null;
    let activeTool = "seal"; // "seal" | "slash"
    let currentAct = 0;
    let lastLayout = { scale: 40, ox: 0, oy: 0, vh: 720 };

    // Freehand drawing state (mouse / iPad touch)
    let drawing = false;
    let drawMode = "seal";
    let drawPts = []; // [[wx, wy], ...]

    // Ambient floating fireflies / dust motes
    const motes = Array.from({ length: 34 }, (_, i) => ({
        x: (i * 0.83) % 28,
        y: 1.8 + ((i * 1.91) % 11.4),
        vx: (i % 2 === 0 ? 1 : -1) * (0.12 + (i % 5) * 0.04),
        vy: Math.sin(i) * 0.08,
        r: 1.3 + (i % 3) * 0.7,
        ph: i * 0.7
    }));

    let s2Buf = null, s2Frames = 0, s2Fps = 0, s2UploadMs = 0, s2LastReset = 0;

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
        uniform float uMode; // 0=tex, 1=solidGold, 2=mist
        uniform float uMat;
        uniform float uTintAlpha;
        uniform float uTime;
        uniform float uHitFlash;
        out vec4 fragColor;
        void main() {
            if (uMode > 1.5) {
                float w = 0.56 + 0.09 * sin(vUv.x * 3.1 + uTime * 1.1) * cos(vUv.y * 2.7 - uTime * 0.9);
                fragColor = vec4(0.11, 0.07, 0.25, w);
                return;
            }
            if (uMode > 0.5) {
                float sh = 0.85 + 0.15 * sin(uTime * 5.0 + vUv.x * 4.0);
                fragColor = vec4(1.0, 0.86 * sh, 0.28, 0.24);
                return;
            }
            vec2 uv = vUv;
            if (abs(uMat - 1.0) < 0.25) {
                uv.x += sin(vUv.y * 6.0 + uTime * 2.2) * 0.018;
                uv.y += cos(vUv.x * 5.0 - uTime * 1.7) * 0.014;
            }
            vec4 c = texture(uTex, uv);
            if (c.a < 0.08) discard;
            vec3 rgb = c.rgb;
            if (abs(uMat - 1.0) < 0.25) {
                rgb *= 0.94 + 0.14 * sin(vUv.y * 4.5 + uTime * 2.6);
            } else if (abs(uMat - 2.0) < 0.25 || abs(uMat - 4.0) < 0.25) {
                float spec = smoothstep(0.68, 0.96, sin((vUv.x + vUv.y) * 5.0 - uTime * 0.8));
                rgb += vec3(0.14, 0.20, 0.26) * spec;
            }
            if (uHitFlash > 0.5) {
                rgb = mix(rgb, vec3(1.0, 0.95, 0.72), 0.52);
            }
            fragColor = vec4(rgb, c.a * uTintAlpha);
        }`;

    // Texture slots matching PolyMaterial enum (0..6, 8..9; 7=SolidGold, 10=Mist use shader modes)
    const matSources = [
        [0, "img/mat_stone.jpg?v=1", true],
        [1, "img/mat_ectoplasm.jpg?v=1", true],
        [2, "img/mat_glass.jpg?v=1", true],
        [3, "img/mat_wood.jpg?v=1", true],
        [4, "img/mat_ice.jpg?v=1", true],
        [5, "img/skin_lighter.png?v=1", false],
        [6, "img/shared/ghost_dustwick.png", false],
        [8, "img/shared/ghost_hushmire.png", false],
        [9, "img/shared/ghost_frostbell.png", false]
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

        textures = [];
        for (const [slot, src, repeat] of matSources) {
            const tex = gl.createTexture();
            gl.bindTexture(gl.TEXTURE_2D, tex);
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
            textures[slot] = tex;
        }
        return true;
    }

    function ensureS2Buffer() {
        if (s2Buf) return;
        const tris = 5000;
        s2Buf = new Float32Array(tris * 3 * 4);
        for (let i = 0; i < tris; i++) {
            const cx = (i % 100) * 0.28;
            const cy = Math.floor(i / 100) * 0.26 + 0.5;
            const r = 0.14, base = i * 12;
            s2Buf[base] = cx; s2Buf[base + 1] = cy + r; s2Buf[base + 2] = 0.5; s2Buf[base + 3] = 0;
            s2Buf[base + 4] = cx - r; s2Buf[base + 5] = cy - r; s2Buf[base + 6] = 0; s2Buf[base + 7] = 1;
            s2Buf[base + 8] = cx + r; s2Buf[base + 9] = cy - r; s2Buf[base + 10] = 1; s2Buf[base + 11] = 1;
        }
    }

    function pxToWorld(clientX, clientY) {
        const rect = document.getElementById("pv-gl").getBoundingClientRect();
        const lx = clientX - rect.left;
        const ly = clientY - rect.top;
        return [
            lx / lastLayout.scale - lastLayout.ox,
            (lastLayout.vh - ly) / lastLayout.scale - lastLayout.oy
        ];
    }

    function renderFrame(glCanvas, ovCanvas, f, dtSec) {
        const dpr = Math.min(window.devicePixelRatio || 1, 2);
        const vw = glCanvas.clientWidth, vh = glCanvas.clientHeight;
        if (glCanvas.width !== Math.round(vw * dpr) || glCanvas.height !== Math.round(vh * dpr)) {
            glCanvas.width = Math.round(vw * dpr); glCanvas.height = Math.round(vh * dpr);
            ovCanvas.width = glCanvas.width; ovCanvas.height = glCanvas.height;
        }
        const scale = Math.min(vw / f.w, vh / f.h);
        const shakeX = f.shake > 0 ? Math.sin(performance.now() * 0.085) * f.shake * 0.28 : 0;
        const shakeY = f.shake > 0 ? Math.cos(performance.now() * 0.097) * f.shake * 0.22 : 0;
        const ox = (vw - f.w * scale) * 0.5 / scale + shakeX;
        const oy = (vh - f.h * scale) * 0.5 / scale + shakeY;
        const viewW = vw / scale, viewH = vh / scale;
        lastLayout = { scale, ox, oy, vh };

        // 1. WebGL2 textured polygon batches
        gl.viewport(0, 0, glCanvas.width, glCanvas.height);
        gl.clearColor(0, 0, 0, 0);
        gl.clear(gl.COLOR_BUFFER_BIT);
        gl.useProgram(prog);
        gl.uniform2f(gl.getUniformLocation(prog, "uView"), viewW, viewH);
        gl.uniform2f(gl.getUniformLocation(prog, "uOffset"), ox, oy);
        gl.uniform1f(gl.getUniformLocation(prog, "uTime"), f.time || 0);
        const aPos = gl.getAttribLocation(prog, "aPos");
        const aUv = gl.getAttribLocation(prog, "aUv");
        gl.enableVertexAttribArray(aPos);
        gl.enableVertexAttribArray(aUv);
        gl.bindBuffer(gl.ARRAY_BUFFER, vbo);
        gl.vertexAttribPointer(aPos, 2, gl.FLOAT, false, 16, 0);
        gl.vertexAttribPointer(aUv, 2, gl.FLOAT, false, 16, 8);

        const uMode = gl.getUniformLocation(prog, "uMode");
        const uMat = gl.getUniformLocation(prog, "uMat");
        const uAlpha = gl.getUniformLocation(prog, "uTintAlpha");
        const uHit = gl.getUniformLocation(prog, "uHitFlash");
        gl.uniform1i(gl.getUniformLocation(prog, "uTex"), 0);

        if (benchS2) {
            ensureS2Buffer();
            const t0 = performance.now();
            const wob = Math.sin(t0 * 0.005) * 0.08;
            for (let i = 0; i < 200; i++) s2Buf[i * 12 + 1] += wob * 0.1;
            gl.bufferData(gl.ARRAY_BUFFER, s2Buf, gl.DYNAMIC_DRAW);
            s2UploadMs = performance.now() - t0;
            gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, textures[1]);
            gl.uniform1f(uMode, 0.0); gl.uniform1f(uMat, 1.0); gl.uniform1f(uAlpha, 0.92); gl.uniform1f(uHit, 0.0);
            gl.drawArrays(gl.TRIANGLES, 0, 5000 * 3);
            s2Frames++;
            if (t0 - s2LastReset >= 500) {
                s2Fps = Math.round(s2Frames * 1000 / (t0 - s2LastReset));
                s2Frames = 0; s2LastReset = t0;
            }
        } else {
            const buckets = Array.from({ length: 11 }, () => []);
            const hitMat = Array(11).fill(0);
            const src = f.verts;
            for (let i = 0; i < src.length; i += 18) {
                const mat = Math.max(0, Math.min(10, Math.round(src[i + 4])));
                const b = buckets[mat];
                if (src[i + 5] > 0.5 && (mat === 6 || mat === 8 || mat === 9)) hitMat[mat] = 1;
                for (let c = 0; c < 3; c++) {
                    const p = i + c * 6;
                    b.push(src[p], src[p + 1], src[p + 2], src[p + 3]);
                }
            }
            const drawOrder = [0, 3, 4, 1, 2, 10, 7, 6, 8, 9, 5];
            for (const m of drawOrder) {
                const b = buckets[m];
                if (!b.length) continue;
                gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(b), gl.DYNAMIC_DRAW);
                gl.uniform1f(uMode, m === 10 ? 2.0 : (m === 7 ? 1.0 : 0.0));
                gl.uniform1f(uMat, m);
                gl.uniform1f(uAlpha, m === 2 ? 0.86 : m === 1 ? 0.92 : 1.0);
                gl.uniform1f(uHit, hitMat[m]);
                if (m !== 7 && m !== 10 && textures[m]) {
                    gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, textures[m]);
                }
                gl.drawArrays(gl.TRIANGLES, 0, b.length / 4);
            }
        }

        // 2. Canvas 2D volumetric shadows, glowing cut/gold edges, mirrors, beam, MVC cage, particles & freehand chalk
        const ctx = ovCanvas.getContext("2d");
        ctx.save(); ctx.scale(dpr, dpr); ctx.clearRect(0, 0, vw, vh);
        const toPx = (wx, wy) => [(wx + ox) * scale, vh - (wy + oy) * scale];

        if (!benchS2) {
            // Real-time additive volumetric VisibilityLight2d lantern fan!
            if (f.light && f.light.ring && f.light.ring.length >= 3) {
                const [lx, ly] = toPx(f.light.ox, f.light.oy);
                const rPx = f.light.r * scale;
                ctx.save();
                ctx.globalCompositeOperation = "lighter";
                ctx.beginPath();
                const [sx, sy] = toPx(f.light.ring[0][0], f.light.ring[0][1]);
                ctx.moveTo(sx, sy);
                for (let i = 1; i < f.light.ring.length; i++) {
                    const [px, py] = toPx(f.light.ring[i][0], f.light.ring[i][1]);
                    ctx.lineTo(px, py);
                }
                ctx.closePath();
                ctx.clip();
                const lg = ctx.createRadialGradient(lx, ly, 4, lx, ly, rPx);
                if (f.act === 1) {
                    lg.addColorStop(0, "rgba(255, 240, 175, 0.36)");
                    lg.addColorStop(0.55, "rgba(196, 181, 253, 0.14)");
                    lg.addColorStop(1, "rgba(124, 58, 237, 0)");
                } else if (f.act === 2) {
                    lg.addColorStop(0, "rgba(224, 242, 254, 0.34)");
                    lg.addColorStop(0.55, "rgba(103, 232, 249, 0.12)");
                    lg.addColorStop(1, "rgba(56, 189, 248, 0)");
                } else {
                    lg.addColorStop(0, "rgba(254, 243, 199, 0.34)");
                    lg.addColorStop(0.55, "rgba(251, 191, 36, 0.11)");
                    lg.addColorStop(1, "rgba(245, 158, 11, 0)");
                }
                ctx.fillStyle = lg;
                ctx.fillRect(lx - rPx, ly - rPx, rPx * 2, rPx * 2);
                ctx.restore();
            }

            // Ambient drifting fireflies / dust motes
            const moteRgb = f.act === 1 ? "196,181,253" : f.act === 2 ? "165,243,252" : "254,240,138";
            for (const m of motes) {
                m.x = (m.x + m.vx * dtSec + 28) % 28;
                m.y += Math.sin(f.time * 1.4 + m.ph) * 0.008;
                const [mx, my] = toPx(m.x, m.y);
                const a = 0.28 + 0.30 * Math.sin(f.time * 2.5 + m.ph);
                ctx.fillStyle = `rgba(${moteRgb},${a.toFixed(2)})`;
                ctx.beginPath(); ctx.arc(mx, my, m.r, 0, Math.PI * 2); ctx.fill();
            }

            // Optional CDT wireframe + Floater (2003) MVC Cage overlay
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

                if (f.cage && f.cage.length >= 3) {
                    ctx.strokeStyle = "rgba(244,114,182,0.88)"; ctx.lineWidth = 1.8; ctx.setLineDash([5, 4]);
                    ctx.beginPath();
                    const [cx0, cy0] = toPx(f.cage[0][0], f.cage[0][1]);
                    ctx.moveTo(cx0, cy0);
                    for (let i = 1; i < f.cage.length; i++) {
                        const [cx, cy] = toPx(f.cage[i][0], f.cage[i][1]);
                        ctx.lineTo(cx, cy);
                    }
                    ctx.closePath(); ctx.stroke(); ctx.setLineDash([]);
                    for (const pt of f.cage) {
                        const [hx, hy] = toPx(pt[0], pt[1]);
                        ctx.fillStyle = "#f472b6"; ctx.strokeStyle = "#fff"; ctx.lineWidth = 1.2;
                        ctx.beginPath(); ctx.arc(hx, hy, 4, 0, Math.PI * 2); ctx.fill(); ctx.stroke();
                    }
                }
            }

            // Structural dark outlines (flag === 0)
            const e = f.edges;
            ctx.lineWidth = 2.0; ctx.strokeStyle = "rgba(8,12,26,0.92)";
            ctx.beginPath();
            for (let i = 0; i < e.length; i += 5) {
                if (e[i + 4] > 0.5) continue;
                const [ax, ay] = toPx(e[i], e[i + 1]); const [bx, by] = toPx(e[i + 2], e[i + 3]);
                ctx.moveTo(ax, ay); ctx.lineTo(bx, by);
            }
            ctx.stroke();

            // Glowing newly-cut rim edges (flag === 1)
            ctx.lineWidth = 4.6; ctx.strokeStyle = "rgba(94,234,212,0.45)";
            ctx.beginPath();
            for (let i = 0; i < e.length; i += 5) {
                if (e[i + 4] < 0.5 || e[i + 4] > 1.5) continue;
                const [ax, ay] = toPx(e[i], e[i + 1]); const [bx, by] = toPx(e[i + 2], e[i + 3]);
                ctx.moveTo(ax, ay); ctx.lineTo(bx, by);
            }
            ctx.stroke();
            ctx.lineWidth = 2.0; ctx.strokeStyle = "#fef08a";
            ctx.stroke();

            // Glowing golden magic edges (flag === 2: Salt-Light Seal & LanternRing)
            ctx.lineWidth = 7.0; ctx.strokeStyle = "rgba(251,191,36,0.42)";
            ctx.beginPath();
            for (let i = 0; i < e.length; i += 5) {
                if (e[i + 4] < 1.5) continue;
                const [ax, ay] = toPx(e[i], e[i + 1]); const [bx, by] = toPx(e[i + 2], e[i + 3]);
                ctx.moveTo(ax, ay); ctx.lineTo(bx, by);
            }
            ctx.stroke();
            ctx.lineWidth = 2.3; ctx.strokeStyle = "#fef08a";
            ctx.stroke();

            // Lantern beam emitter orb
            const bo = f.beamOrigin || [5.2, 3.6];
            const [ex, ey] = toPx(bo[0], bo[1]);
            const eg = ctx.createRadialGradient(ex, ey, 2, ex, ey, 18);
            eg.addColorStop(0, "rgba(254, 249, 195, 0.96)");
            eg.addColorStop(0.45, "rgba(251, 191, 36, 0.55)");
            eg.addColorStop(1, "rgba(251, 191, 36, 0)");
            ctx.fillStyle = eg; ctx.beginPath(); ctx.arc(ex, ey, 18, 0, Math.PI * 2); ctx.fill();
            ctx.fillStyle = "#fef9c3"; ctx.strokeStyle = "#b45309"; ctx.lineWidth = 1.6;
            ctx.beginPath(); ctx.arc(ex, ey, 5.2, 0, Math.PI * 2); ctx.fill(); ctx.stroke();

            // Clipped multi-bounce golden Mirror Beam!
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
                drawSegs(f.beam.hitBoss ? 15 : 10, `rgba(251,191,36,${f.beam.hitBoss ? 0.55 : 0.34})`);
                drawSegs(4.8, "rgba(253,224,71,0.82)");
                drawSegs(2.0, "#fef9c3");
                if (f.beam.segs.length > 0) {
                    const lastPl = f.beam.segs[f.beam.segs.length - 1];
                    const endPt = lastPl[lastPl.length - 1];
                    const [fx, fy] = toPx(endPt[0], endPt[1]);
                    ctx.fillStyle = f.beam.blocked ? "#5eead4" : "#fef08a";
                    ctx.beginPath(); ctx.arc(fx, fy, f.beam.blocked ? 5.5 : 7.5, 0, Math.PI * 2); ctx.fill();
                }
            }

            // All brass mirrors in current Act (1 in Act I, 2 in Acts II/III!)
            if (Array.isArray(f.mirrors)) {
                for (const m of f.mirrors) {
                    const [ax, ay] = toPx(m.ax, m.ay);
                    const [bx, by] = toPx(m.bx, m.by);
                    const mx = (m.ax + m.bx) * 0.5, my = (m.ay + m.by) * 0.5;
                    const [mcx, mcy] = toPx(mx, my);
                    // Only draw floor pedestal for lower mirrors
                    if (my < 6.0) {
                        const [, floorY] = toPx(mx, 1.5);
                        ctx.strokeStyle = "#78350f"; ctx.lineWidth = 4.5;
                        ctx.beginPath(); ctx.moveTo(mcx, mcy + 2); ctx.lineTo(mcx, floorY); ctx.stroke();
                        ctx.fillStyle = "#b45309"; ctx.fillRect(mcx - 14, floorY - 5, 28, 5);
                    } else {
                        // Suspended brass chandelier chain from top ceiling for upper mirror!
                        ctx.strokeStyle = "#92400e"; ctx.lineWidth = 2.5;
                        ctx.beginPath(); ctx.moveTo(mcx, mcy); ctx.lineTo(mcx, 0); ctx.stroke();
                    }
                    const bkx = -m.nx * 0.08, bky = -m.ny * 0.08;
                    const [abx, aby] = toPx(m.ax + bkx, m.ay + bky);
                    const [bbx, bby] = toPx(m.bx + bkx, m.by + bky);
                    ctx.strokeStyle = "#451a03"; ctx.lineWidth = 7; ctx.lineCap = "round";
                    ctx.beginPath(); ctx.moveTo(abx, aby); ctx.lineTo(bbx, bby); ctx.stroke();
                    ctx.strokeStyle = "#67e8f9"; ctx.lineWidth = 3.5;
                    ctx.beginPath(); ctx.moveTo(ax, ay); ctx.lineTo(bx, by); ctx.stroke();
                    ctx.strokeStyle = "#ecfeff"; ctx.lineWidth = 1.4;
                    ctx.beginPath(); ctx.moveTo(ax, ay); ctx.lineTo(bx, by); ctx.stroke();
                    const [nxp, nyp] = toPx(mx + m.nx * 0.35, my + m.ny * 0.35);
                    ctx.strokeStyle = "rgba(103,232,249,0.78)"; ctx.lineWidth = 1.4;
                    ctx.beginPath(); ctx.moveTo(mcx, mcy); ctx.lineTo(nxp, nyp); ctx.stroke();
                }
            }

            // Player pulses & boss spectral orbs
            for (const b of f.bolts) {
                const [px, py] = toPx(b[0], b[1]);
                const isPlayer = b[2] === 1;
                ctx.fillStyle = isPlayer ? "#fde047" : "#fb7185";
                ctx.strokeStyle = isPlayer ? "#fff" : "#fecdd3";
                ctx.lineWidth = 1.6;
                ctx.beginPath(); ctx.arc(px, py, isPlayer ? 6 : 7.5, 0, Math.PI * 2); ctx.fill(); ctx.stroke();
            }

            // Spark particle bursts
            if (Array.isArray(f.sparks)) {
                const colors = { gold: "#fde047", teal: "#5eead4", ice: "#bae6fd", rose: "#fda4af" };
                for (const sp of f.sparks) {
                    const [px, py] = toPx(sp[0], sp[1]);
                    ctx.globalAlpha = Math.max(0, Math.min(1, sp[2] * 1.8));
                    ctx.fillStyle = colors[sp[3]] || "#fff";
                    ctx.beginPath(); ctx.arc(px, py, 2.8 + sp[2] * 3.0, 0, Math.PI * 2); ctx.fill();
                }
                ctx.globalAlpha = 1;
            }

            // Live freehand chalk/salt seal or blade slash preview!
            if (drawing && drawPts.length >= 2) {
                const isSlash = drawMode === "slash";
                ctx.save();
                ctx.lineCap = "round"; ctx.lineJoin = "round";
                ctx.lineWidth = isSlash ? 10 : 7;
                ctx.strokeStyle = isSlash ? "rgba(94,234,212,0.40)" : "rgba(251,191,36,0.42)";
                ctx.beginPath();
                const [sx, sy] = toPx(drawPts[0][0], drawPts[0][1]);
                ctx.moveTo(sx, sy);
                for (let i = 1; i < drawPts.length; i++) {
                    const [px, py] = toPx(drawPts[i][0], drawPts[i][1]);
                    ctx.lineTo(px, py);
                }
                ctx.stroke();
                ctx.lineWidth = 2.6;
                ctx.strokeStyle = isSlash ? "#ccfbf1" : "#fef9c3";
                ctx.stroke();
                ctx.restore();
            }
        }
        ctx.restore();
    }

    function syncHud(f) {
        const set = (id, t, bad = false) => { const el = document.getElementById(id); if (!el) return; el.textContent = t; if (el.tagName === "STRONG") el.classList.toggle("bad", bad); };
        const o = f.oracle;
        currentAct = f.act | 0;
        const stage = document.getElementById("pv-stage");
        if (stage) stage.className = `pv-stage act-${currentAct}`;
        for (let i = 0; i < 3; i++) {
            const ab = document.getElementById(`act-${i}`);
            if (ab) ab.classList.toggle("active", i === currentAct);
        }
        set("pv-boss", `${f.bossName} P${f.bossPhase}`);
        set("pv-hp-txt", `${f.bossHp}/${f.maxBossHp}`);
        const hpFill = document.getElementById("pv-hp-fill");
        if (hpFill) hpFill.style.width = `${Math.max(0, (f.bossHp / f.maxBossHp) * 100)}%`;
        set("pv-hearts", "♥".repeat(Math.max(0, f.hearts)) + "♡".repeat(Math.max(0, 4 - f.hearts)));
        const cb = document.getElementById("pv-combo");
        if (cb) { cb.style.display = f.combo >= 2 ? "inline-flex" : "none"; cb.textContent = `×${f.combo}`; }
        set("pv-mesh", benchS2 ? `S2 5k · ${s2Fps} fps · ${s2UploadMs.toFixed(2)} ms` : `${f.triCount} tris · ${f.stepMs} ms`);
        set("pv-event", f.lastEvent);

        set("or-cut", `${o.cuts} (${o.cutErr})`, !o.cutsOk);
        set("or-shatter", o.shattered ? `${o.shards}t (${o.shatterErr})` : "intact", o.shattered && !o.shatterOk);
        set("or-mvc", o.mvcErr, false);
        set("or-light", `${o.visTris}r · ${o.visArea}m²`, false);
        set("or-blobs", String(f.blobCount), false);
        set("or-blob", `${o.blobDrift}%`, !o.blobsOk);
        set("or-seals", `${f.sealsCast} (${o.sealCells}c)`, false);
        const beamState = f.beam ? (f.beam.blocked ? "blocked" : (f.beam.hitBoss ? `HIT ×${f.beam.bounces}` : (f.beam.hitMirror ? `bounce ×${f.beam.bounces}` : "open"))) : "?";
        set("or-beam", beamState, f.beam?.blocked ?? false);
        set("or-mist", `${o.mistPct}%`, false);
        set("or-flip", String(o.flipped), o.flipped > 0);
        set("or-bp", `${o.bpChecks}`, !o.bpOk);
        set("or-fin", o.finite ? "ok" : "NaN!", !o.finite);
        set("or-hash", o.hash);

        const vic = document.getElementById("pv-victory");
        if (vic) {
            vic.classList.toggle("show", !!f.victory);
            if (f.victory) {
                set("vic-title", `${f.bossName} Sealed!`);
                const vs = document.getElementById("vic-stats");
                if (vs) vs.innerHTML = `Time: <strong>${f.time.toFixed(1)}s</strong> · Cuts: <strong>${o.cuts}</strong> · Shards: <strong>${o.shards}</strong> · Seals: <strong>${f.sealsCast}</strong><br/>Flipped tris: <strong>${o.flipped}</strong> · MVC error: <strong>${o.mvcErr}</strong>`;
                const nb = document.getElementById("vic-next");
                if (nb) nb.textContent = currentAct < 2 ? "Next Act →" : "Act I Replay";
            }
        }
        if (window.LanternPolyAudio) {
            window.LanternPolyAudio.setMood(currentAct, f.bossPhase);
            if (Array.isArray(f.sfx)) {
                for (const ev of f.sfx) window.LanternPolyAudio.playSfx(ev.k, ev.p);
            }
        }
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
            renderFrame(document.getElementById("pv-gl"), document.getElementById("pv-ov"), latestFrame, dt);
            syncHud(latestFrame);
        } catch (err) { console.error("PolyGL error:", err); }
        rafId = requestAnimationFrame(loop);
    }

    function bindCanvasDraw() {
        const c = document.getElementById("pv-gl");
        if (!c) return;
        c.oncontextmenu = (e) => e.preventDefault();
        c.onpointerdown = (e) => {
            if (window.LanternPolyAudio) window.LanternPolyAudio.unlock();
            drawing = true;
            drawMode = (e.button === 2 || e.shiftKey || activeTool === "slash") ? "slash" : "seal";
            drawPts = [pxToWorld(e.clientX, e.clientY)];
            try { c.setPointerCapture(e.pointerId); } catch {}
        };
        c.onpointermove = (e) => {
            if (!drawing) return;
            const pt = pxToWorld(e.clientX, e.clientY);
            const prev = drawPts[drawPts.length - 1];
            if (!prev || Math.hypot(pt[0] - prev[0], pt[1] - prev[1]) > 0.25) {
                drawPts.push(pt);
                if (drawMode === "slash" && drawPts.length >= 2 && bridge) {
                    const a = drawPts[drawPts.length - 2];
                    bridge.invokeMethodAsync("DrawSlashStroke", a[0], a[1], pt[0], pt[1]);
                }
            }
        };
        const finish = (e) => {
            if (!drawing) return;
            drawing = false;
            try { c.releasePointerCapture(e.pointerId); } catch {}
            if (drawMode === "seal" && drawPts.length >= 3 && bridge) {
                const flat = [];
                for (const p of drawPts) { flat.push(p[0], p[1]); }
                bridge.invokeMethodAsync("DrawSealStroke", flat);
            } else if (drawMode === "slash" && drawPts.length === 1 && bridge) {
                const p = drawPts[0];
                bridge.invokeMethodAsync("DrawSlashStroke", p[0], p[1], p[0] + 0.05, p[1] + 0.05);
            }
            drawPts = [];
        };
        c.onpointerup = finish;
        c.onpointercancel = finish;
    }

    function onDown(e) {
        if (window.LanternPolyAudio) window.LanternPolyAudio.unlock();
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
            el.onpointerdown = (e) => { e.preventDefault(); if (window.LanternPolyAudio) window.LanternPolyAudio.unlock(); if (k === "j" && !held.j) queued.j = true; held[k] = true; };
            const up = (e) => { e.preventDefault(); held[k] = false; };
            el.onpointerup = up; el.onpointercancel = up; el.onpointerleave = up;
        });
        document.querySelectorAll("[data-pv-a]").forEach(el => {
            const k = el.getAttribute("data-pv-a");
            el.onpointerdown = (e) => {
                e.preventDefault();
                if (window.LanternPolyAudio) window.LanternPolyAudio.unlock();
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
        bindCanvasDraw(); bindTouch();
        rafId = requestAnimationFrame(loop);
    }
    function stop() {
        running = false; if (rafId) cancelAnimationFrame(rafId);
        window.removeEventListener("keydown", onDown); window.removeEventListener("keyup", onUp);
    }
    function setTool(t) {
        activeTool = t === "slash" ? "slash" : "seal";
        document.getElementById("tool-seal")?.classList.toggle("active", activeTool === "seal");
        document.getElementById("tool-slash")?.classList.toggle("active", activeTool === "slash");
    }
    function loadAct(act) { if (bridge) bridge.invokeMethodAsync("LoadAct", act | 0); }
    function nextAct() { loadAct((currentAct + 1) % 3); }
    function demoCut() { if (bridge) bridge.invokeMethodAsync("DemoCutAndShatter"); }
    function toggleBlobs() { if (bridge) bridge.invokeMethodAsync("ToggleBlobs"); }
    function castSeal() { if (bridge) bridge.invokeMethodAsync("CastSeal"); }
    function drawSealWorld(flatXy) { return bridge ? bridge.invokeMethodAsync("DrawSealStroke", flatXy) : 0; }
    function reset() { if (bridge) bridge.invokeMethodAsync("Reset"); }
    function toggleWire() { showWire = !showWire; document.getElementById("btn-wire")?.classList.toggle("active", showWire); }
    function toggleOracles() { showOracles = !showOracles; document.getElementById("pv-oracle")?.classList.toggle("collapsed", !showOracles); }
    function toggleMute() {
        const m = window.LanternPolyAudio ? window.LanternPolyAudio.toggleMute() : true;
        const btn = document.getElementById("btn-mute");
        if (btn) btn.textContent = m ? "Muted" : "Audio";
    }
    function toggleS2() { benchS2 = !benchS2; s2Frames = 0; s2LastReset = performance.now(); }
    async function benchS1() {
        if (!bridge) return;
        const r = JSON.parse(await bridge.invokeMethodAsync("RunS1Bench"));
        const el = document.getElementById("or-bench");
        if (el) el.textContent = `S1 WASM: ${r.avgMs} ms/tick (${r.tris} tris)`;
    }
    return { start, stop, setTool, loadAct, nextAct, demoCut, toggleBlobs, castSeal, drawSealWorld, reset, toggleWire, toggleOracles, toggleMute, toggleS2, benchS1, getSnapshot: () => latestFrame };
})();
