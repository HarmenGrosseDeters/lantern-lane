window.LanternRenderer = (() => {
    const lightCanvas = document.createElement("canvas");
    const lightCtx = lightCanvas.getContext("2d");
    const floorPatterns = {};
    const dustMotes = [];
    const flourSpecks = [];
    const sparkles = [];
    let seededInit = false;

    function rng(seed) {
        let s = seed >>> 0;
        return () => {
            s = (s * 1664525 + 1013904223) >>> 0;
            return s / 4294967296;
        };
    }

    function ensureAmbient(worldW, worldH) {
        if (seededInit) return;
        seededInit = true;
        const r = rng(1401);
        for (let i = 0; i < 42; i++) {
            dustMotes.push({
                x: r() * worldW,
                y: r() * worldH,
                vx: (r() - 0.5) * 0.18,
                vy: (r() - 0.5) * 0.14,
                size: 0.025 + r() * 0.045,
                phase: r() * Math.PI * 2,
                gold: r() > 0.45
            });
        }
        for (let i = 0; i < 24; i++) {
            sparkles.push({
                ang: (i / 24) * Math.PI * 2,
                dist: 0.6 + r() * 1.4,
                phase: r() * Math.PI * 2,
                color: i % 2 === 0 ? "#fde68a" : "#6ee7b7"
            });
        }
    }

    function ensureFloorPattern(ctx, theme) {
        if (floorPatterns[theme]) return floorPatterns[theme];
        const c = document.createElement("canvas");
        const g = c.getContext("2d");

        if (theme === "hallway") {
            // Victorian slate & warm ivory checkerboard tiles
            c.width = 64; c.height = 64;
            g.fillStyle = "#484256";
            g.fillRect(0, 0, 64, 64);
            g.fillStyle = "#5c5369";
            g.fillRect(0, 0, 32, 32);
            g.fillRect(32, 32, 32, 32);
            g.strokeStyle = "rgba(20, 16, 30, 0.32)";
            g.lineWidth = 1.5;
            g.strokeRect(0, 0, 32, 32);
            g.strokeRect(32, 0, 32, 32);
            g.strokeRect(0, 32, 32, 32);
            g.strokeRect(32, 32, 32, 32);
            g.fillStyle = "rgba(255, 240, 210, 0.04)";
            g.fillRect(3, 3, 26, 26);
            g.fillRect(35, 35, 26, 26);
        } else if (theme === "parlor") {
            // Warm walnut wood floorboards with subtle grain
            c.width = 96; c.height = 48;
            g.fillStyle = "#5c3d3e";
            g.fillRect(0, 0, 96, 48);
            const rows = [0, 16, 32];
            rows.forEach((y, idx) => {
                g.fillStyle = idx % 2 === 0 ? "#664343" : "#563839";
                g.fillRect(0, y, 96, 15);
                g.fillStyle = "rgba(30, 16, 18, 0.35)";
                g.fillRect(0, y + 15, 96, 1);
                const joint = (idx * 37 + 18) % 96;
                g.fillRect(joint, y, 1.5, 16);
                g.fillStyle = "rgba(255, 220, 185, 0.05)";
                g.fillRect(0, y + 2, 96, 3);
            });
        } else if (theme === "kitchen") {
            // Vintage sage-slate & cream linoleum checkerboard
            c.width = 56; c.height = 56;
            g.fillStyle = "#505d61";
            g.fillRect(0, 0, 56, 56);
            g.fillStyle = "#7a7d76";
            g.fillRect(0, 0, 28, 28);
            g.fillRect(28, 28, 28, 28);
            g.strokeStyle = "rgba(22, 28, 30, 0.35)";
            g.lineWidth = 1;
            g.strokeRect(0, 0, 28, 28);
            g.strokeRect(28, 28, 28, 28);
            g.strokeRect(28, 0, 28, 28);
            g.strokeRect(0, 28, 28, 28);
        } else if (theme === "conservatory") {
            // Mossy botanical flagstones
            c.width = 72; c.height = 72;
            g.fillStyle = "#2d453b";
            g.fillRect(0, 0, 72, 72);
            const stones = [
                [2, 2, 32, 32, "#395749"],
                [38, 2, 32, 22, "#345143"],
                [38, 28, 32, 42, "#3e5d4e"],
                [2, 38, 32, 32, "#334f42"]
            ];
            for (const [x, y, w, h, col] of stones) {
                g.fillStyle = col;
                roundRectPath(g, x, y, w, h, 6);
                g.fill();
                g.fillStyle = "rgba(180, 235, 195, 0.05)";
                roundRectPath(g, x + 2, y + 2, w - 4, 8, 3);
                g.fill();
            }
            g.fillStyle = "rgba(120, 190, 130, 0.14)";
            g.beginPath();
            g.arc(36, 26, 3, 0, Math.PI * 2);
            g.arc(35, 58, 2.5, 0, Math.PI * 2);
            g.fill();
        } else {
            // Study honey-oak planks
            c.width = 96; c.height = 48;
            g.fillStyle = "#5c4a35";
            g.fillRect(0, 0, 96, 48);
            [0, 16, 32].forEach((y, idx) => {
                g.fillStyle = idx % 2 === 0 ? "#66523b" : "#564531";
                g.fillRect(0, y, 96, 15);
                g.fillStyle = "rgba(25, 18, 10, 0.35)";
                g.fillRect(0, y + 15, 96, 1);
                g.fillRect((idx * 43 + 12) % 96, y, 1.5, 16);
                g.fillStyle = "rgba(255, 224, 165, 0.06)";
                g.fillRect(0, y + 3, 96, 2);
            });
        }

        floorPatterns[theme] = ctx.createPattern(c, "repeat");
        return floorPatterns[theme];
    }

    function roundRectPath(ctx, x, y, w, h, r) {
        const rr = Math.min(r, w / 2, h / 2);
        ctx.beginPath();
        ctx.moveTo(x + rr, y);
        ctx.arcTo(x + w, y, x + w, y + h, rr);
        ctx.arcTo(x + w, y + h, x, y + h, rr);
        ctx.arcTo(x, y + h, x, y, rr);
        ctx.arcTo(x, y, x + w, y, rr);
        ctx.closePath();
    }

    function ensureFlourSpecks(patches) {
        if (flourSpecks.length > 0 || !patches) return;
        const r = rng(9001);
        for (const poly of patches) {
            let minX = 1e9, minY = 1e9, maxX = -1e9, maxY = -1e9;
            for (const [x, y] of poly) {
                if (x < minX) minX = x; if (x > maxX) maxX = x;
                if (y < minY) minY = y; if (y > maxY) maxY = y;
            }
            for (let i = 0; i < 42; i++) {
                flourSpecks.push({
                    x: minX + 0.15 + r() * Math.max(0.2, (maxX - minX - 0.3)),
                    y: minY + 0.15 + r() * Math.max(0.2, (maxY - minY - 0.3)),
                    rad: 0.04 + r() * 0.16,
                    alpha: 0.35 + r() * 0.45
                });
            }
        }
    }

    function traceGenPoly(ctx, gp, toPx) {
        ctx.beginPath();
        const outer = gp.outer;
        if (!outer || outer.length < 3) return;
        let [x0, y0] = toPx(outer[0][0], outer[0][1]);
        ctx.moveTo(x0, y0);
        for (let i = 1; i < outer.length; i++) {
            const [x, y] = toPx(outer[i][0], outer[i][1]);
            ctx.lineTo(x, y);
        }
        ctx.closePath();

        if (gp.holes) {
            for (const hole of gp.holes) {
                if (hole.length < 3) continue;
                let [hx0, hy0] = toPx(hole[0][0], hole[0][1]);
                ctx.moveTo(hx0, hy0);
                for (let i = 1; i < hole.length; i++) {
                    const [hx, hy] = toPx(hole[i][0], hole[i][1]);
                    ctx.lineTo(hx, hy);
                }
                ctx.closePath();
            }
        }
    }

    function drawFernCluster(ctx, cx, cy, radius, rot = 0) {
        ctx.save();
        ctx.translate(cx, cy);
        ctx.rotate(rot);
        const fronds = 8;
        for (let i = 0; i < fronds; i++) {
            const a = (i / fronds) * Math.PI * 2;
            ctx.save();
            ctx.rotate(a);
            ctx.fillStyle = i % 2 === 0 ? "#2f7d57" : "#44a071";
            ctx.beginPath();
            ctx.moveTo(0, 0);
            ctx.quadraticCurveTo(radius * 0.55, -radius * 0.28, radius, 0);
            ctx.quadraticCurveTo(radius * 0.55, radius * 0.28, 0, 0);
            ctx.fill();
            ctx.strokeStyle = "rgba(18, 48, 34, 0.45)";
            ctx.lineWidth = 1;
            ctx.beginPath();
            ctx.moveTo(0, 0);
            ctx.lineTo(radius * 0.85, 0);
            ctx.stroke();
            ctx.restore();
        }
        ctx.fillStyle = "#86efac";
        ctx.beginPath();
        ctx.arc(0, 0, radius * 0.14, 0, Math.PI * 2);
        ctx.fill();
        ctx.restore();
    }

    function drawFurniture(ctx, f, rectPx, scale, time) {
        const [x, y, w, h] = rectPx(f.bounds);
        const cx = x + w * 0.5;
        const cy = y + h * 0.5;

        // Soft directional drop shadow
        ctx.fillStyle = "rgba(8, 10, 18, 0.40)";
        roundRectPath(ctx, x + 5, y + 6, w, h, 5);
        ctx.fill();

        if (f.id === "parlor_table") {
            // Mahogany coffee table with lace doily, teacup, and candle
            ctx.fillStyle = "#6e3f2e";
            ctx.strokeStyle = "#3c1f16";
            ctx.lineWidth = 2;
            roundRectPath(ctx, x, y, w, h, 10);
            ctx.fill(); ctx.stroke();
            // Highlight bevel
            ctx.strokeStyle = "rgba(255, 210, 165, 0.28)";
            roundRectPath(ctx, x + 3, y + 3, w - 6, h - 6, 8);
            ctx.stroke();
            // Lace doily
            ctx.fillStyle = "rgba(248, 240, 224, 0.88)";
            ctx.beginPath();
            ctx.ellipse(cx - w * 0.12, cy, w * 0.18, h * 0.30, 0, 0, Math.PI * 2);
            ctx.fill();
            // Teacup
            ctx.fillStyle = "#fef9ec";
            ctx.beginPath();
            ctx.arc(cx - w * 0.12, cy, Math.min(w, h) * 0.13, 0, Math.PI * 2);
            ctx.fill();
            ctx.fillStyle = "#7c4a2d";
            ctx.beginPath();
            ctx.arc(cx - w * 0.12, cy, Math.min(w, h) * 0.08, 0, Math.PI * 2);
            ctx.fill();
            // Candleholder + flicker
            const flick = 0.88 + 0.12 * Math.sin(time * 9.5);
            ctx.fillStyle = "#d4a24d";
            ctx.beginPath();
            ctx.arc(cx + w * 0.24, cy - h * 0.08, Math.min(w, h) * 0.14, 0, Math.PI * 2);
            ctx.fill();
            ctx.fillStyle = `rgba(255, 218, 120, ${0.9 * flick})`;
            ctx.beginPath();
            ctx.arc(cx + w * 0.24, cy - h * 0.08, Math.min(w, h) * 0.08 * flick, 0, Math.PI * 2);
            ctx.fill();
        } else if (f.id === "kitchen_island") {
            // Marble-topped kitchen island with cutting board, rolling pin & flour bowl
            ctx.fillStyle = "#d8d4c8";
            ctx.strokeStyle = "#5c6066";
            ctx.lineWidth = 2;
            roundRectPath(ctx, x, y, w, h, 5);
            ctx.fill(); ctx.stroke();
            // Subtle marble veining
            ctx.strokeStyle = "rgba(120, 128, 138, 0.28)";
            ctx.beginPath();
            ctx.moveTo(x + w * 0.12, y + h * 0.2);
            ctx.quadraticCurveTo(cx, y + h * 0.7, x + w * 0.85, y + h * 0.35);
            ctx.stroke();
            // Wood cutting board
            ctx.fillStyle = "#a67549";
            roundRectPath(ctx, x + w * 0.12, y + h * 0.22, w * 0.34, h * 0.56, 3);
            ctx.fill();
            // Flour bowl
            ctx.fillStyle = "#5d8099";
            ctx.beginPath();
            ctx.arc(x + w * 0.72, cy, Math.min(w, h) * 0.26, 0, Math.PI * 2);
            ctx.fill();
            ctx.fillStyle = "#faf6ee";
            ctx.beginPath();
            ctx.arc(x + w * 0.72, cy, Math.min(w, h) * 0.19, 0, Math.PI * 2);
            ctx.fill();
        } else if (f.id === "study_desk") {
            // Executive oak desk with green leather blotter, ledger & banker's lamp
            ctx.fillStyle = "#6c482f";
            ctx.strokeStyle = "#362113";
            ctx.lineWidth = 2;
            roundRectPath(ctx, x, y, w, h, 4);
            ctx.fill(); ctx.stroke();
            // Leather blotter
            ctx.fillStyle = "#224c3e";
            ctx.strokeStyle = "#c9a45c";
            ctx.lineWidth = 1;
            roundRectPath(ctx, cx - w * 0.24, y + h * 0.18, w * 0.48, h * 0.64, 3);
            ctx.fill(); ctx.stroke();
            // Open ledger book
            ctx.fillStyle = "#f4ebd3";
            ctx.fillRect(cx - w * 0.14, y + h * 0.28, w * 0.28, h * 0.44);
            ctx.strokeStyle = "#947b59";
            ctx.beginPath();
            ctx.moveTo(cx, y + h * 0.28);
            ctx.lineTo(cx, y + h * 0.72);
            ctx.stroke();
            // Banker's lamp
            ctx.fillStyle = "#d9a94c";
            ctx.beginPath();
            ctx.arc(x + w * 0.14, y + h * 0.34, Math.min(w, h) * 0.14, 0, Math.PI * 2);
            ctx.fill();
            ctx.fillStyle = "#34d399";
            roundRectPath(ctx, x + w * 0.08, y + h * 0.20, w * 0.12, h * 0.24, 3);
            ctx.fill();
        } else if (f.id === "study_bookshelf") {
            // Carved oak bookshelf filled with colorful spines
            ctx.fillStyle = "#4c3224";
            ctx.strokeStyle = "#27170e";
            ctx.lineWidth = 2;
            roundRectPath(ctx, x, y, w, h, 4);
            ctx.fill(); ctx.stroke();
            const colors = ["#9e3f47", "#3b6e75", "#c9973e", "#5b4e7d", "#4c7a52", "#b56a41"];
            const cols = 6;
            const bw = (w - 8) / cols;
            for (let i = 0; i < cols; i++) {
                ctx.fillStyle = colors[i % colors.length];
                ctx.fillRect(x + 4 + i * bw, y + 6, bw - 1, h - 12);
            }
            ctx.fillStyle = "rgba(0, 0, 0, 0.25)";
            ctx.fillRect(x + 2, y + 2, w - 4, 4);
        } else if (f.kind === "pillar" && f.id.startsWith("cons_")) {
            // Stone conservatory pedestals with lush layered botanical fronds
            ctx.fillStyle = "#6c736d";
            ctx.strokeStyle = "#363c38";
            ctx.lineWidth = 2;
            roundRectPath(ctx, x, y, w, h, 6);
            ctx.fill(); ctx.stroke();
            ctx.fillStyle = "#3f2e22";
            ctx.beginPath();
            ctx.arc(cx, cy, Math.min(w, h) * 0.36, 0, Math.PI * 2);
            ctx.fill();
            drawFernCluster(ctx, cx, cy, Math.min(w, h) * 0.52, Math.sin(time * 0.8 + cx) * 0.04);
        } else if (f.id === "hall_fern") {
            ctx.fillStyle = "#8a5337";
            ctx.beginPath();
            ctx.arc(cx, cy, Math.min(w, h) * 0.38, 0, Math.PI * 2);
            ctx.fill();
            drawFernCluster(ctx, cx, cy, Math.min(w, h) * 0.52, 0.4);
        } else if (f.kind === "bench") {
            const isHall = f.id === "hall_bench";
            ctx.fillStyle = isHall ? "#7a3b4e" : "#7c5838";
            ctx.strokeStyle = isHall ? "#3b1c26" : "#3d2817";
            ctx.lineWidth = 2;
            roundRectPath(ctx, x, y, w, h, 6);
            ctx.fill(); ctx.stroke();
            if (isHall) {
                ctx.fillStyle = "#c7a06a";
                for (let t = 1; t <= 3; t++) {
                    ctx.beginPath();
                    ctx.arc(x + (w * t) / 4, cy, 3, 0, Math.PI * 2);
                    ctx.fill();
                }
            } else {
                ctx.strokeStyle = "rgba(40, 26, 14, 0.45)";
                for (let s = 1; s < 4; s++) {
                    ctx.beginPath();
                    ctx.moveTo(x + 4, y + (h * s) / 4);
                    ctx.lineTo(x + w - 4, y + (h * s) / 4);
                    ctx.stroke();
                }
            }
        } else {
            // Tall cabinet / parlor pillar with carved top panel
            ctx.fillStyle = f.blocksLight ? "#554238" : "#725842";
            ctx.strokeStyle = "#2b1f19";
            ctx.lineWidth = 2;
            roundRectPath(ctx, x, y, w, h, 5);
            ctx.fill(); ctx.stroke();
            ctx.strokeStyle = "rgba(255, 224, 190, 0.22)";
            roundRectPath(ctx, x + 5, y + 5, w - 10, h - 10, 3);
            ctx.stroke();
            if (f.id === "kitchen_pantry") {
                // Little jar silhouettes along pantry top
                for (let j = 0; j < 3; j++) {
                    ctx.fillStyle = j === 1 ? "#a7f3d0" : "#fde68a";
                    ctx.globalAlpha = 0.75;
                    ctx.beginPath();
                    ctx.arc(cx, y + h * (0.25 + j * 0.25), Math.min(w, h) * 0.14, 0, Math.PI * 2);
                    ctx.fill();
                }
                ctx.globalAlpha = 1;
            }
        }
    }

    function drawHidingSpot(ctx, h, rectPx, time) {
        const [x, y, w, hPx] = rectPx(h.bounds);
        const pulse = 0.65 + 0.35 * Math.sin(time * 2.6);
        const isWardrobe = h.id === "hide_wardrobe";

        ctx.fillStyle = isWardrobe ? "#1f474d" : "#22464c";
        roundRectPath(ctx, x, y, w, hPx, 5);
        ctx.fill();

        if (isWardrobe) {
            // Double carved doors with brass knobs
            ctx.strokeStyle = "#122b30";
            ctx.lineWidth = 2;
            ctx.strokeRect(x + 3, y + 3, w - 6, hPx / 2 - 4);
            ctx.strokeRect(x + 3, y + hPx / 2 + 1, w - 6, hPx / 2 - 4);
            ctx.fillStyle = "#e8be6c";
            ctx.beginPath();
            ctx.arc(x + w - 10, y + hPx * 0.44, 3, 0, Math.PI * 2);
            ctx.arc(x + w - 10, y + hPx * 0.56, 3, 0, Math.PI * 2);
            ctx.fill();
        } else {
            // Under-desk woven curtain drape
            ctx.strokeStyle = "rgba(125, 224, 214, 0.35)";
            for (let i = 1; i < 6; i++) {
                ctx.beginPath();
                ctx.moveTo(x + (w * i) / 6, y + 3);
                ctx.lineTo(x + (w * i) / 6, y + hPx - 3);
                ctx.stroke();
            }
        }

        ctx.save();
        ctx.setLineDash([6, 4]);
        ctx.strokeStyle = `rgba(110, 231, 215, ${0.55 + 0.4 * pulse})`;
        ctx.lineWidth = 2.5;
        roundRectPath(ctx, x, y, w, hPx, 5);
        ctx.stroke();
        ctx.restore();

        ctx.font = "bold 10px system-ui, sans-serif";
        ctx.fillStyle = "#d4faf4";
        ctx.textAlign = "center";
        ctx.fillText(h.label, x + w * 0.5, y + hPx - 7);
        ctx.textAlign = "left";
    }

    function drawSafeRug(ctx, rectPx) {
        const [x, y, w, h] = rectPx;
        // Drop fringe tassels on left & right
        ctx.fillStyle = "#e7d5b2";
        for (let ty = y + 8; ty < y + h - 6; ty += 9) {
            ctx.fillRect(x - 6, ty, 6, 3);
            ctx.fillRect(x + w, ty, 6, 3);
        }
        // Rich burgundy Persian rug
        ctx.fillStyle = "#662f42";
        roundRectPath(ctx, x, y, w, h, 4);
        ctx.fill();
        ctx.strokeStyle = "#d4af6e";
        ctx.lineWidth = 2.5;
        roundRectPath(ctx, x + 5, y + 5, w - 10, h - 10, 3);
        ctx.stroke();
        ctx.strokeStyle = "rgba(212, 175, 110, 0.45)";
        ctx.lineWidth = 1.5;
        roundRectPath(ctx, x + 12, y + 12, w - 24, h - 24, 2);
        ctx.stroke();

        // Center diamond medallion
        const cx = x + w * 0.5, cy = y + h * 0.5;
        ctx.fillStyle = "rgba(212, 175, 110, 0.16)";
        ctx.beginPath();
        ctx.moveTo(cx, cy - h * 0.28);
        ctx.lineTo(cx + w * 0.18, cy);
        ctx.lineTo(cx, cy + h * 0.28);
        ctx.lineTo(cx - w * 0.18, cy);
        ctx.closePath();
        ctx.fill();
        ctx.strokeStyle = "rgba(244, 224, 175, 0.45)";
        ctx.stroke();

        ctx.font = "bold 11px Georgia, serif";
        ctx.fillStyle = "rgba(252, 232, 186, 0.85)";
        ctx.fillText("SAFE HALLWAY", x + 18, y + 26);
    }

    function drawGhost(ctx, g, toPx, scale, time) {
        const [gx, gy] = toPx(g.x, g.y);
        const r = 0.44 * scale;
        const bob = Math.sin(time * 3.8) * 3.5;
        const fx = g.fx, fy = -g.fy;
        const flen = Math.max(1e-5, Math.hypot(fx, fy));
        const ux = fx / flen, uy = fy / flen;
        const sx = -uy, sy = ux;

        const isCaught = g.state === "Trapped";
        const isAlert = g.state === "Spotted";
        const bodyMain = isCaught ? "#a7f3d0" : isAlert ? "#fde0c2" : "#f2f8f7";
        const rimCol = isCaught ? "#047857" : isAlert ? "#c2410c" : "#3b5663";
        const glowCol = isCaught ? "rgba(110, 231, 183, 0.42)"
            : isAlert ? "rgba(251, 146, 60, 0.42)"
            : g.lit ? "rgba(254, 240, 170, 0.45)" : "rgba(165, 243, 252, 0.25)";

        ctx.save();
        ctx.translate(gx, gy + bob);

        // Soft glowing halo
        const grad = ctx.createRadialGradient(0, 0, r * 0.2, 0, 0, r * 2.1);
        grad.addColorStop(0, glowCol);
        grad.addColorStop(1, "rgba(0,0,0,0)");
        ctx.fillStyle = grad;
        ctx.beginPath();
        ctx.arc(0, 0, r * 2.1, 0, Math.PI * 2);
        ctx.fill();

        // Trailing pleated ribbon tail
        const wave = Math.sin(time * 6.5) * r * 0.28;
        ctx.fillStyle = bodyMain;
        ctx.globalAlpha = 0.85;
        ctx.beginPath();
        ctx.moveTo(sx * r * 0.72, sy * r * 0.72);
        ctx.quadraticCurveTo(
            -ux * r * 1.15 + sx * (r * 0.3 + wave),
            -uy * r * 1.15 + sy * (r * 0.3 + wave),
            -ux * r * 1.75 + sx * wave * 1.1,
            -uy * r * 1.75 + sy * wave * 1.1
        );
        ctx.quadraticCurveTo(
            -ux * r * 1.15 - sx * (r * 0.3 - wave),
            -uy * r * 1.15 - sy * (r * 0.3 - wave),
            -sx * r * 0.72, -sy * r * 0.72
        );
        ctx.closePath();
        ctx.fill();
        ctx.globalAlpha = 1;

        // Lantern spirit body
        ctx.fillStyle = bodyMain;
        ctx.strokeStyle = rimCol;
        ctx.lineWidth = 2;
        ctx.beginPath();
        ctx.arc(0, 0, r, 0, Math.PI * 2);
        ctx.fill(); ctx.stroke();

        // Paper-lantern pleat arcs
        ctx.strokeStyle = "rgba(70, 95, 110, 0.22)";
        ctx.lineWidth = 1;
        ctx.beginPath();
        ctx.arc(0, 0, r * 0.68, 0, Math.PI * 2);
        ctx.stroke();

        // Inner warm candle heart
        ctx.fillStyle = isAlert ? "rgba(251, 146, 60, 0.55)" : "rgba(254, 240, 138, 0.45)";
        ctx.beginPath();
        ctx.arc(-ux * r * 0.12, -uy * r * 0.12, r * 0.36, 0, Math.PI * 2);
        ctx.fill();

        // Expressive eyes
        for (const sign of [-1, 1]) {
            const ex = ux * r * 0.30 + sx * r * 0.28 * sign;
            const ey = uy * r * 0.30 + sy * r * 0.28 * sign;
            if (isCaught) {
                ctx.strokeStyle = "#064e3b";
                ctx.lineWidth = 2;
                ctx.beginPath();
                ctx.arc(ex, ey, r * 0.14, 0, Math.PI * 1.5);
                ctx.stroke();
            } else {
                ctx.fillStyle = "#16202e";
                ctx.beginPath();
                ctx.arc(ex, ey, r * 0.16, 0, Math.PI * 2);
                ctx.fill();
                ctx.fillStyle = isAlert ? "#fb923c" : "#99f6e4";
                ctx.beginPath();
                ctx.arc(ex + ux * r * 0.04, ey + uy * r * 0.04, r * 0.07, 0, Math.PI * 2);
                ctx.fill();
            }
        }

        ctx.restore();
    }

    function drawPlayer(ctx, p, toPx, scale, time, runStatus) {
        const [px, py] = toPx(p.x, p.y);
        const r = 0.39 * scale;
        const ax = p.ax, ay = -p.ay;
        const alen = Math.max(1e-5, Math.hypot(ax, ay));
        const ux = ax / alen, uy = ay / alen;
        const sx = -uy, sy = ux;
        const isLighter = p.role === "Lighter";

        ctx.save();
        ctx.translate(px, py);
        if (p.isHidden) ctx.globalAlpha = 0.58;

        // Ground shadow
        ctx.fillStyle = "rgba(0,0,0,0.38)";
        ctx.beginPath();
        ctx.ellipse(3, 5, r * 1.05, r * 0.9, 0, 0, Math.PI * 2);
        ctx.fill();

        // Alert ring if spotted
        if (p.seenByGhost) {
            const pulse = 1 + 0.16 * Math.sin(time * 12);
            ctx.strokeStyle = "rgba(251, 113, 133, 0.92)";
            ctx.lineWidth = 3.5;
            ctx.beginPath();
            ctx.arc(0, 0, r * 1.25 * pulse, 0, Math.PI * 2);
            ctx.stroke();
        }

        // Coat shoulders
        ctx.fillStyle = isLighter ? "#d97706" : "#0f766e";
        ctx.strokeStyle = "#fff8e7";
        ctx.lineWidth = 2;
        ctx.beginPath();
        ctx.ellipse(0, 0, r, r * 0.88, Math.atan2(uy, ux), 0, Math.PI * 2);
        ctx.fill(); ctx.stroke();

        // Hood / cap
        ctx.fillStyle = isLighter ? "#fcd34d" : "#5eead4";
        ctx.beginPath();
        ctx.arc(-ux * r * 0.08, -uy * r * 0.08, r * 0.54, 0, Math.PI * 2);
        ctx.fill();

        // Role emblem on hood
        ctx.fillStyle = "#14182a";
        ctx.font = "bold 12px system-ui, sans-serif";
        ctx.textAlign = "center";
        ctx.fillText(isLighter ? "L" : "T", -ux * r * 0.08, -uy * r * 0.08 + 4);
        ctx.textAlign = "left";

        // Held brass hand lantern
        const lx = ux * r * 1.05 + sx * r * 0.35;
        const ly = uy * r * 1.05 + sy * r * 0.35;
        ctx.fillStyle = p.flashlightOn && !p.isHidden ? "#fff3b0" : "#5c5346";
        ctx.strokeStyle = "#b45309";
        ctx.lineWidth = 1.8;
        ctx.beginPath();
        ctx.arc(lx, ly, r * 0.25, 0, Math.PI * 2);
        ctx.fill(); ctx.stroke();

        if (p.flashlightOn && !p.isHidden) {
            const lg = ctx.createRadialGradient(lx, ly, 1, lx, ly, r * 0.85);
            lg.addColorStop(0, "rgba(255, 240, 170, 0.85)");
            lg.addColorStop(1, "rgba(255, 200, 80, 0)");
            ctx.fillStyle = lg;
            ctx.beginPath();
            ctx.arc(lx, ly, r * 0.85, 0, Math.PI * 2);
            ctx.fill();
        }

        ctx.restore();

        // Floating interact prompt pill
        if (p.prompt && runStatus === "Playing") {
            ctx.font = "bold 11px system-ui, sans-serif";
            const tw = ctx.measureText(p.prompt).width;
            const bx = px - tw * 0.5 - 8;
            const by = py - r - 28;
            ctx.fillStyle = "rgba(18, 22, 38, 0.90)";
            ctx.strokeStyle = "#fde68a";
            ctx.lineWidth = 1.2;
            roundRectPath(ctx, bx, by, tw + 16, 20, 6);
            ctx.fill(); ctx.stroke();
            ctx.fillStyle = "#fef08a";
            ctx.fillText(p.prompt, bx + 8, by + 14);
        }
    }

    function drawFrame(canvas, staticData, frame) {
        if (!canvas || !staticData || !frame) return;

        const dpr = Math.min(window.devicePixelRatio || 1, 2);
        const rect = canvas.getBoundingClientRect();
        const cw = Math.max(320, Math.round(rect.width * dpr));
        const ch = Math.max(200, Math.round(rect.height * dpr));
        if (canvas.width !== cw || canvas.height !== ch) {
            canvas.width = cw;
            canvas.height = ch;
        }
        if (lightCanvas.width !== cw || lightCanvas.height !== ch) {
            lightCanvas.width = cw;
            lightCanvas.height = ch;
        }

        const ctx = canvas.getContext("2d");
        ctx.save();
        ctx.scale(dpr, dpr);

        const vw = rect.width;
        const vh = rect.height;
        const pad = 16;
        const scale = Math.min((vw - pad * 2) / staticData.width, (vh - pad * 2) / staticData.height);
        const ox = (vw - staticData.width * scale) * 0.5;
        const oy = (vh - staticData.height * scale) * 0.5;
        const worldH = staticData.height;
        const time = frame.time || performance.now() * 0.001;
        const animT = performance.now() * 0.001;

        ensureAmbient(staticData.width, staticData.height);
        ensureFlourSpecks(staticData.flourPatches);

        const toPx = (x, y) => [ox + x * scale, oy + (worldH - y) * scale];
        const rectPx = (b) => {
            const [x0, y0] = toPx(b.minX, b.maxY);
            const [x1, y1] = toPx(b.maxX, b.minY);
            return [x0, y0, x1 - x0, y1 - y0];
        };

        // Backdrop
        const bgGrad = ctx.createRadialGradient(vw * 0.5, vh * 0.5, 40, vw * 0.5, vh * 0.5, Math.max(vw, vh) * 0.72);
        bgGrad.addColorStop(0, "#191e33");
        bgGrad.addColorStop(1, "#0b0d17");
        ctx.fillStyle = bgGrad;
        ctx.fillRect(0, 0, vw, vh);

        // 1. Rooms with procedural parquet/tile patterns
        for (const r of staticData.rooms) {
            const [x, y, w, h] = rectPx(r.bounds);
            const pat = ensureFloorPattern(ctx, r.theme);
            ctx.fillStyle = pat || "#3a3548";
            ctx.fillRect(x, y, w, h);

            // Subtle ambient edge shadow inside each room
            const roomShade = ctx.createRadialGradient(x + w * 0.5, y + h * 0.5, Math.min(w, h) * 0.25, x + w * 0.5, y + h * 0.5, Math.max(w, h) * 0.72);
            roomShade.addColorStop(0, "rgba(255,245,220,0.03)");
            roomShade.addColorStop(1, "rgba(8,10,18,0.28)");
            ctx.fillStyle = roomShade;
            ctx.fillRect(x, y, w, h);
        }

        // 2. Safe Hallway ornate rug
        drawSafeRug(ctx, rectPx(staticData.safeZone));

        // 3. Soft spilled flour clouds + dust specks
        for (const patch of staticData.flourPatches) {
            let minX = 1e9, minY = 1e9, maxX = -1e9, maxY = -1e9;
            for (const [px, py] of patch) {
                if (px < minX) minX = px; if (px > maxX) maxX = px;
                if (py < minY) minY = py; if (py > maxY) maxY = py;
            }
            const [x, y, w, h] = rectPx({ minX, minY, maxX, maxY });
            const fg = ctx.createRadialGradient(x + w * 0.5, y + h * 0.5, Math.min(w, h) * 0.15, x + w * 0.5, y + h * 0.5, Math.max(w, h) * 0.62);
            fg.addColorStop(0, "rgba(250, 245, 234, 0.85)");
            fg.addColorStop(0.75, "rgba(240, 234, 218, 0.68)");
            fg.addColorStop(1, "rgba(235, 228, 210, 0.12)");
            ctx.fillStyle = fg;
            roundRectPath(ctx, x, y, w, h, 18);
            ctx.fill();
            ctx.strokeStyle = "rgba(255, 252, 245, 0.35)";
            ctx.lineWidth = 1.5;
            ctx.stroke();
        }
        for (const sp of flourSpecks) {
            const [sx, sy] = toPx(sp.x, sp.y);
            ctx.fillStyle = `rgba(255, 252, 242, ${sp.alpha * 0.7})`;
            ctx.beginPath();
            ctx.arc(sx, sy, sp.rad * scale, 0, Math.PI * 2);
            ctx.fill();
        }

        // 4. Recommended trap chalk circle
        const [thx, thy] = toPx(staticData.recommendedTrapSpot[0], staticData.recommendedTrapSpot[1]);
        ctx.save();
        ctx.setLineDash([7, 5]);
        ctx.strokeStyle = "rgba(252, 216, 125, 0.48)";
        ctx.lineWidth = 2;
        ctx.beginPath();
        ctx.arc(thx, thy, 0.9 * scale, 0, Math.PI * 2);
        ctx.stroke();
        ctx.restore();

        // 5. Hiding spots
        for (const h of staticData.hidingSpots) {
            drawHidingSpot(ctx, h, rectPx, animT);
        }

        // 6. Optional CDT NavMesh wireframe & funnel path
        if (frame.showNavDebug) {
            ctx.strokeStyle = "rgba(110, 190, 255, 0.36)";
            ctx.lineWidth = 1;
            for (const tri of staticData.navTriangles) {
                const [ax, ay] = toPx(tri[0][0], tri[0][1]);
                const [bx, by] = toPx(tri[1][0], tri[1][1]);
                const [cx, cy] = toPx(tri[2][0], tri[2][1]);
                ctx.beginPath();
                ctx.moveTo(ax, ay); ctx.lineTo(bx, by); ctx.lineTo(cx, cy);
                ctx.closePath();
                ctx.stroke();
            }
            const path = frame.ghost.path;
            if (path && path.length >= 2) {
                ctx.strokeStyle = "#fbbf24";
                ctx.lineWidth = 3;
                ctx.beginPath();
                const [px0, py0] = toPx(path[0][0], path[0][1]);
                ctx.moveTo(px0, py0);
                for (let i = 1; i < path.length; i++) {
                    const [piX, piY] = toPx(path[i][0], path[i][1]);
                    ctx.lineTo(piX, piY);
                }
                ctx.stroke();
                for (const pt of path) {
                    const [dx, dy] = toPx(pt[0], pt[1]);
                    ctx.fillStyle = "#fef08a";
                    ctx.beginPath();
                    ctx.arc(dx, dy, 4, 0, Math.PI * 2);
                    ctx.fill();
                }
            }
        }

        // 7. Directional flour footprints
        for (const fp of frame.footprints) {
            const fade = Math.max(0.22, 1 - fp.age / fp.maxAge);
            const [fx, fy] = toPx(fp.x, fp.y);
            const dx = fp.fx, dy = -fp.fy;
            const col = fp.discovered
                ? `rgba(255, 224, 92, ${fade})`
                : `rgba(140, 134, 124, ${fade * 0.55})`;
            if (fp.discovered) {
                const fg = ctx.createRadialGradient(fx, fy, 1, fx, fy, 0.34 * scale);
                fg.addColorStop(0, `rgba(255, 224, 100, ${0.42 * fade})`);
                fg.addColorStop(1, "rgba(255, 224, 100, 0)");
                ctx.fillStyle = fg;
                ctx.beginPath();
                ctx.arc(fx, fy, 0.34 * scale, 0, Math.PI * 2);
                ctx.fill();
            }
            ctx.fillStyle = col;
            ctx.beginPath();
            ctx.arc(fx, fy, 0.11 * scale, 0, Math.PI * 2);
            ctx.fill();
            ctx.beginPath();
            ctx.arc(fx + dx * 0.15 * scale, fy + dy * 0.15 * scale, 0.068 * scale, 0, Math.PI * 2);
            ctx.fill();
        }

        // 8. Furniture
        for (const f of staticData.furniture) {
            drawFurniture(ctx, f, rectPx, scale, animT);
        }

        // 9. Ghost visibility polygon (shows exact Clipper2 hiding cutouts!)
        const isAlert = frame.ghost.state === "Spotted";
        for (const gp of frame.ghost.visibility) {
            traceGenPoly(ctx, gp, toPx);
            ctx.fillStyle = isAlert ? "rgba(251, 113, 85, 0.22)" : "rgba(110, 225, 215, 0.16)";
            ctx.fill("evenodd");
            ctx.strokeStyle = isAlert ? "rgba(255, 165, 120, 0.80)" : "rgba(125, 232, 220, 0.62)";
            ctx.lineWidth = 1.8;
            ctx.stroke();
        }

        // 10. Real-time atmospheric darkness & clipped flashlight cutout lightmap
        lightCtx.save();
        lightCtx.setTransform(1, 0, 0, 1, 0, 0);
        lightCtx.clearRect(0, 0, cw, ch);
        lightCtx.scale(dpr, dpr);
        lightCtx.fillStyle = "rgba(11, 13, 27, 0.60)";
        lightCtx.fillRect(0, 0, vw, vh);

        lightCtx.globalCompositeOperation = "destination-out";

        // Safe Hallway cozy overhead glow
        const [hsx, hsy] = toPx(15.4, 2.5);
        const hGrad = lightCtx.createRadialGradient(hsx, hsy, scale * 0.6, hsx, hsy, scale * 5.2);
        hGrad.addColorStop(0, "rgba(0,0,0,0.92)");
        hGrad.addColorStop(1, "rgba(0,0,0,0)");
        lightCtx.fillStyle = hGrad;
        lightCtx.beginPath();
        lightCtx.arc(hsx, hsy, scale * 5.2, 0, Math.PI * 2);
        lightCtx.fill();

        // Tiny parlor candle & study banker's lamp glows
        const flick = 0.92 + 0.08 * Math.sin(animT * 9.2);
        for (const [lx, ly, rad] of [[4.8, 3.0, 2.1 * flick], [19.0, 12.7, 2.5]]) {
            const [sx, sy] = toPx(lx, ly);
            const g = lightCtx.createRadialGradient(sx, sy, 4, sx, sy, rad * scale);
            g.addColorStop(0, "rgba(0,0,0,0.72)");
            g.addColorStop(1, "rgba(0,0,0,0)");
            lightCtx.fillStyle = g;
            lightCtx.beginPath();
            lightCtx.arc(sx, sy, rad * scale, 0, Math.PI * 2);
            lightCtx.fill();
        }

        // Player ambient aura + clipped Clipper2 flashlight cones!
        for (const p of frame.players) {
            const [px, py] = toPx(p.x, p.y);
            const auraR = (p.role === "Lighter" ? 2.1 : 1.75) * scale;
            const ag = lightCtx.createRadialGradient(px, py, 4, px, py, auraR);
            ag.addColorStop(0, "rgba(0,0,0,0.78)");
            ag.addColorStop(1, "rgba(0,0,0,0)");
            lightCtx.fillStyle = ag;
            lightCtx.beginPath();
            lightCtx.arc(px, py, auraR, 0, Math.PI * 2);
            lightCtx.fill();

            if (p.flashlightOn && !p.isHidden) {
                const maxR = (p.role === "Lighter" ? 7.9 : 5.3) * scale;
                const cg = lightCtx.createRadialGradient(px, py, 4, px, py, maxR);
                cg.addColorStop(0, "rgba(0,0,0,1)");
                cg.addColorStop(0.85, "rgba(0,0,0,0.88)");
                cg.addColorStop(1, "rgba(0,0,0,0.22)");
                lightCtx.fillStyle = cg;
                for (const gp of p.cone) {
                    traceGenPoly(lightCtx, gp, toPx);
                    lightCtx.fill("evenodd");
                }
            }
        }

        // Ghost eerie faint moonlight halo
        const [ggx, ggy] = toPx(frame.ghost.x, frame.ghost.y);
        const ghg = lightCtx.createRadialGradient(ggx, ggy, 4, ggx, ggy, 2.2 * scale);
        ghg.addColorStop(0, "rgba(0,0,0,0.75)");
        ghg.addColorStop(1, "rgba(0,0,0,0)");
        lightCtx.fillStyle = ghg;
        lightCtx.beginPath();
        lightCtx.arc(ggx, ggy, 2.2 * scale, 0, Math.PI * 2);
        lightCtx.fill();

        lightCtx.restore();
        ctx.drawImage(lightCanvas, 0, 0, vw, vh);

        // 11. Additive warm volumetric flashlight bloom + edge outlines
        ctx.save();
        ctx.globalCompositeOperation = "lighter";
        for (const p of frame.players) {
            if (!p.flashlightOn || p.isHidden) continue;
            const [px, py] = toPx(p.x, p.y);
            const maxR = (p.role === "Lighter" ? 7.8 : 5.2) * scale;
            const bloom = ctx.createRadialGradient(px, py, 6, px, py, maxR);
            if (p.role === "Lighter") {
                bloom.addColorStop(0, "rgba(255, 224, 130, 0.30)");
                bloom.addColorStop(0.7, "rgba(255, 198, 95, 0.14)");
                bloom.addColorStop(1, "rgba(255, 180, 60, 0)");
            } else {
                bloom.addColorStop(0, "rgba(180, 245, 225, 0.24)");
                bloom.addColorStop(0.7, "rgba(145, 220, 200, 0.10)");
                bloom.addColorStop(1, "rgba(100, 200, 180, 0)");
            }
            ctx.fillStyle = bloom;
            for (const gp of p.cone) {
                traceGenPoly(ctx, gp, toPx);
                ctx.fill("evenodd");
            }
        }
        ctx.restore();
        for (const p of frame.players) {
            if (!p.flashlightOn || p.isHidden) continue;
            ctx.strokeStyle = p.role === "Lighter" ? "rgba(255, 232, 165, 0.50)" : "rgba(170, 242, 225, 0.42)";
            ctx.lineWidth = 1.4;
            for (const gp of p.cone) {
                traceGenPoly(ctx, gp, toPx);
                ctx.stroke();
            }
        }

        // 12. Layered architectural walls
        for (const w of staticData.walls) {
            const [x, y, ww, wh] = rectPx(w.bounds);
            ctx.fillStyle = "rgba(5, 7, 14, 0.45)";
            ctx.fillRect(x + 4, y + 5, ww, wh);
            ctx.fillStyle = w.isExterior ? "#1e243a" : "#28304d";
            ctx.fillRect(x, y, ww, wh);
            ctx.strokeStyle = "#485480";
            ctx.lineWidth = 1.5;
            ctx.strokeRect(x, y, ww, wh);
            // Inner bevel cap
            if (ww > 8 && wh > 8) {
                ctx.strokeStyle = "rgba(205, 215, 250, 0.16)";
                ctx.lineWidth = 1;
                ctx.strokeRect(x + 3, y + 3, ww - 6, wh - 6);
            }
        }

        // Crisp subtle room name labels above the twilight veil
        ctx.font = "bold 11px Georgia, serif";
        for (const r of staticData.rooms) {
            const [rx, ry] = rectPx(r.bounds);
            ctx.fillStyle = "rgba(255, 245, 220, 0.58)";
            ctx.fillText(r.displayName.toUpperCase(), rx + 12, ry + 20);
        }

        // 13. Doors (open wooden thresholds vs heavy bolted barred planks)
        const barredSet = new Set(frame.barredDoorIds || []);
        for (const d of staticData.doors) {
            const [x, y, dw, dh] = rectPx(d.bounds);
            if (barredSet.has(d.id)) {
                ctx.fillStyle = "#8a4224";
                ctx.fillRect(x, y, dw, dh);
                ctx.strokeStyle = "#f6be73";
                ctx.lineWidth = 2.2;
                ctx.strokeRect(x, y, dw, dh);
                ctx.beginPath();
                ctx.moveTo(x + 2, y + 2); ctx.lineTo(x + dw - 2, y + dh - 2);
                ctx.moveTo(x + 2, y + dh - 2); ctx.lineTo(x + dw - 2, y + 2);
                ctx.stroke();
                ctx.fillStyle = "#fde68a";
                ctx.beginPath();
                ctx.arc(x + dw * 0.5, y + dh * 0.5, 4, 0, Math.PI * 2);
                ctx.fill();
            } else {
                ctx.fillStyle = "rgba(244, 214, 152, 0.22)";
                ctx.fillRect(x, y, dw, dh);
                ctx.strokeStyle = "rgba(244, 214, 152, 0.62)";
                ctx.lineWidth = 1.5;
                ctx.strokeRect(x, y, dw, dh);
            }
        }

        // 14. Brass Bell-Net Trap
        if (frame.trap.state !== "Carried") {
            const [tx, ty] = toPx(frame.trap.x, frame.trap.y);
            const tr = frame.trap.radius * scale;
            const caught = frame.trap.state === "Triggered";
            const col = caught ? "#6ee7b7" : "#fbbf24";

            ctx.save();
            ctx.translate(tx, ty);
            ctx.rotate(caught ? 0 : animT * 0.45);
            ctx.setLineDash([10, 6]);
            ctx.strokeStyle = col;
            ctx.lineWidth = 2.6;
            ctx.beginPath();
            ctx.arc(0, 0, tr, 0, Math.PI * 2);
            ctx.stroke();
            ctx.restore();

            // Net spokes if caught
            if (caught) {
                ctx.strokeStyle = "rgba(110, 231, 183, 0.60)";
                ctx.lineWidth = 1.5;
                for (let i = 0; i < 8; i++) {
                    const a = (i / 8) * Math.PI * 2;
                    ctx.beginPath();
                    ctx.moveTo(tx, ty);
                    ctx.lineTo(tx + Math.cos(a) * tr, ty + Math.sin(a) * tr);
                    ctx.stroke();
                }
            }
            // Corner brass bells
            for (let i = 0; i < 4; i++) {
                const a = (i / 4) * Math.PI * 2 + Math.PI / 4;
                ctx.fillStyle = col;
                ctx.beginPath();
                ctx.arc(tx + Math.cos(a) * tr, ty + Math.sin(a) * tr, 4.5, 0, Math.PI * 2);
                ctx.fill();
            }
            ctx.fillStyle = caught ? "rgba(110, 231, 183, 0.25)" : "rgba(251, 191, 36, 0.24)";
            ctx.beginPath();
            ctx.arc(tx, ty, 0.28 * scale, 0, Math.PI * 2);
            ctx.fill();
        }

        // 15. Ambient floating dust motes
        for (const m of dustMotes) {
            const mx = ((m.x + m.vx * animT) % staticData.width + staticData.width) % staticData.width;
            const my = ((m.y + m.vy * animT) % staticData.height + staticData.height) % staticData.height;
            const [sx, sy] = toPx(mx, my);
            const alpha = 0.22 + 0.18 * Math.sin(animT * 1.8 + m.phase);
            ctx.fillStyle = m.gold ? `rgba(255, 226, 150, ${alpha})` : `rgba(180, 235, 240, ${alpha})`;
            ctx.beginPath();
            ctx.arc(sx, sy, m.size * scale, 0, Math.PI * 2);
            ctx.fill();
        }

        // 16. Dustwick & players
        drawGhost(ctx, frame.ghost, toPx, scale, animT);
        for (const p of frame.players) {
            drawPlayer(ctx, p, toPx, scale, animT, frame.runStatus);
        }

        // 17. Celebratory Caught card + sparkles
        if (frame.runStatus === "Caught") {
            const cx = vw * 0.5, cy = vh * 0.5;
            for (const sp of sparkles) {
                const rad = (2.8 + 0.6 * Math.sin(animT * 3 + sp.phase)) * scale * (0.65 + sp.dist * 0.25);
                const sx = cx + Math.cos(sp.ang + animT * 0.35) * rad;
                const sy = cy + Math.sin(sp.ang + animT * 0.35) * rad * 0.42;
                ctx.fillStyle = sp.color;
                ctx.globalAlpha = 0.5 + 0.4 * Math.sin(animT * 5 + sp.phase);
                ctx.beginPath();
                ctx.arc(sx, sy, 3.2, 0, Math.PI * 2);
                ctx.fill();
            }
            ctx.globalAlpha = 1;

            const bw = 460, bh = 122;
            ctx.fillStyle = "rgba(16, 26, 36, 0.94)";
            ctx.strokeStyle = "#6ee7b7";
            ctx.lineWidth = 3;
            roundRectPath(ctx, cx - bw * 0.5, cy - bh * 0.5, bw, bh, 14);
            ctx.fill(); ctx.stroke();

            ctx.font = "bold 30px Georgia, serif";
            ctx.fillStyle = "#a7f3d0";
            ctx.textAlign = "center";
            ctx.fillText("Dustwick Caught!", cx, cy - 8);
            ctx.font = "14px system-ui, sans-serif";
            ctx.fillStyle = "#dbeafe";
            ctx.fillText("Press Restart / R / Start to hunt again.", cx, cy + 28);
            ctx.textAlign = "left";
        }

        // 18. Gentle storybook vignette
        const vig = ctx.createRadialGradient(vw * 0.5, vh * 0.5, Math.min(vw, vh) * 0.38, vw * 0.5, vh * 0.5, Math.max(vw, vh) * 0.72);
        vig.addColorStop(0, "rgba(0,0,0,0)");
        vig.addColorStop(1, "rgba(6,8,16,0.48)");
        ctx.fillStyle = vig;
        ctx.fillRect(0, 0, vw, vh);

        ctx.restore();
    }

    return {
        drawFrame,
        screenToWorld: (canvas, staticData, clientX, clientY) => {
            if (!canvas || !staticData) return null;
            const rect = canvas.getBoundingClientRect();
            const pad = 16;
            const scale = Math.min((rect.width - pad * 2) / staticData.width, (rect.height - pad * 2) / staticData.height);
            const ox = (rect.width - staticData.width * scale) * 0.5;
            const oy = (rect.height - staticData.height * scale) * 0.5;
            const wx = (clientX - rect.left - ox) / scale;
            const wy = staticData.height - (clientY - rect.top - oy) / scale;
            return [wx, wy];
        }
    };
})();
