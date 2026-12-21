window.LanternRenderer = (() => {
    const lightCanvas = document.createElement("canvas");
    const lightCtx = lightCanvas.getContext("2d");
    const floorPatterns = {};
    const dustMotes = [];
    const flourSpecks = [];
    const sparkles = [];
    let seededInit = false;
    let lastFlourHash = 0;

    function rng(seed) {
        let s = seed >>> 0;
        return () => { s = (s * 1664525 + 1013904223) >>> 0; return s / 4294967296; };
    }

    function ensureAmbient(worldW, worldH) {
        if (seededInit) return;
        seededInit = true;
        const r = rng(1401);
        for (let i = 0; i < 48; i++) {
            dustMotes.push({
                x: r() * worldW, y: r() * worldH,
                vx: (r() - 0.5) * 0.16, vy: (r() - 0.5) * 0.14,
                size: 0.025 + r() * 0.04, phase: r() * Math.PI * 2,
                gold: r() > 0.42
            });
        }
        for (let i = 0; i < 26; i++) {
            sparkles.push({ ang: (i / 26) * Math.PI * 2, dist: 0.6 + r() * 1.4, phase: r() * Math.PI * 2, color: i % 2 === 0 ? "#fde68a" : "#6ee7b7" });
        }
    }

    function ensureFlourSpecks(patches) {
        if (!patches || patches.length === 0) return;
        const h = patches.length * 997 + (patches[0][0]?.[0] || 0) * 10;
        if (h === lastFlourHash) return;
        lastFlourHash = h;
        flourSpecks.length = 0;
        const r = rng(9001);
        for (const poly of patches) {
            let minX = 1e9, minY = 1e9, maxX = -1e9, maxY = -1e9;
            for (const [x, y] of poly) {
                if (x < minX) minX = x; if (x > maxX) maxX = x;
                if (y < minY) minY = y; if (y > maxY) maxY = y;
            }
            for (let i = 0; i < 36; i++) {
                flourSpecks.push({
                    x: minX + 0.15 + r() * Math.max(0.2, maxX - minX - 0.3),
                    y: minY + 0.15 + r() * Math.max(0.2, maxY - minY - 0.3),
                    rad: 0.04 + r() * 0.14, alpha: 0.35 + r() * 0.42
                });
            }
        }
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

    const artImages = {};
    const artLoaded = {};
    const artSources = {
        wood: "img/floor_wood.jpg",
        stone: "img/floor_stone.jpg",
        kitchen: "img/floor_kitchen.jpg",
        library: "img/floor_library.jpg",
        conservatory: "img/floor_conservatory.jpg",
        rug: "img/rug_hallway.jpg",
        rugEmerald: "img/rug_emerald.jpg?v=9",
        sofa: "img/furn_sofa.png?v=9",
        desk: "img/furn_desk.png?v=9",
        table: "img/furn_table.png?v=9",
        bookshelf: "img/furn_bookshelf.png?v=9",
        kitchenIsland: "img/furn_kitchen_island.png?v=9",
        stove: "img/furn_kitchen_stove.png?v=9",
        boiler: "img/furn_boiler.png?v=9",
        bed: "img/furn_bed.png?v=9",
        crate: "img/furn_crate.png?v=9",
        armchair: "img/furn_armchair.png?v=9",
        wardrobe: "img/furn_wardrobe.png?v=9",
        trunk: "img/furn_trunk.png?v=9",
        fern: "img/furn_fern.png?v=9",
        barrels: "img/furn_barrels.png?v=9",
        bench: "img/furn_bench.png?v=9",
        workbench: "img/furn_workbench.png?v=9",
        globe: "img/furn_globe.png?v=9",
        charLighter: "img/char_lighter.png?v=14",
        charTinkerer: "img/char_tinkerer.png?v=14",
        ghost_dustwick: "img/ghost_dustwick.png?v=14",
        ghost_frostbell: "img/ghost_frostbell.png?v=14",
        ghost_clatterkin: "img/ghost_clatterkin.png?v=14",
        ghost_hushmire: "img/ghost_hushmire.png?v=14",
        ghost_inkwell: "img/ghost_inkwell.png?v=14",
        ghost_emberwisp: "img/ghost_emberwisp.png?v=14",
        propMusicbox: "img/prop_musicbox.png?v=14",
        propFusebox: "img/prop_fusebox.png?v=14",
        propPainting: "img/prop_painting.png?v=14",
        propBattery: "img/prop_battery.png?v=14",
        propBookRuby: "img/prop_book_ruby.png?v=14",
        propBookMoss: "img/prop_book_moss.png?v=14",
        propBookAmber: "img/prop_book_amber.png?v=14",
        trapBellNet: "img/trap_bellnet.png?v=14",
        trapPrism: "img/trap_prism.png?v=14",
        trapChimeJar: "img/trap_chimejar.png?v=14"
    };
    let artStarted = false;

    function trapKeyForKind(kind) {
        return kind === "PrismLight" ? "trapPrism"
            : kind === "ChimeJar" ? "trapChimeJar"
            : "trapBellNet";
    }

    function drawFittedSprite(ctx, key, cx, cy, maxW, maxH, rotRad = 0, flipX = false, offX = 0, offY = 0) {
        if (!isArtReady(key)) return false;
        const img = artImages[key];
        const iw = img.naturalWidth || 1, ih = img.naturalHeight || 1;
        const s = Math.min(maxW / iw, maxH / ih);
        const dw = iw * s, dh = ih * s;
        ctx.save();
        ctx.translate(cx, cy);
        if (rotRad) ctx.rotate(rotRad);
        if (flipX) ctx.scale(-1, 1);
        ctx.drawImage(img, -dw * 0.5 + offX, -dh * 0.5 + offY, dw, dh);
        ctx.restore();
        return true;
    }

    function isArtReady(key) {
        if (artLoaded[key]) return true;
        const img = artImages[key];
        if (img && img.complete && img.naturalWidth > 0) {
            artLoaded[key] = true;
            return true;
        }
        return false;
    }

    function startArtLoad() {
        if (artStarted) return;
        artStarted = true;
        for (const [key, src] of Object.entries(artSources)) {
            const img = new Image();
            img.onload = () => {
                artLoaded[key] = true;
                // Invalidate procedural fallback patterns so painted textures take over on next frame.
                for (const k of Object.keys(floorPatterns)) delete floorPatterns[k];
            };
            img.onerror = () => {
                console.warn("Failed to load artwork:", src);
            };
            img.src = src;
            artImages[key] = img;
        }
    }

    function makeTintedPattern(ctx, img, tileW, tileH, tintColor) {
        const c = document.createElement("canvas");
        c.width = tileW; c.height = tileH;
        const g = c.getContext("2d");
        g.drawImage(img, 0, 0, tileW, tileH);
        if (tintColor) {
            g.fillStyle = tintColor;
            g.fillRect(0, 0, tileW, tileH);
        }
        return ctx.createPattern(c, "repeat");
    }

    function ensureFloorPattern(ctx, theme) {
        startArtLoad();
        if (floorPatterns[theme]) return floorPatterns[theme];

        const artMap = {
            hallway: ["stone", 128, 128, "rgba(48, 36, 62, 0.28)"],
            parlor: ["wood", 128, 128, "rgba(74, 28, 34, 0.24)"],
            kitchen: ["kitchen", 112, 112, "rgba(18, 28, 32, 0.16)"],
            conservatory: ["conservatory", 128, 128, "rgba(16, 42, 32, 0.22)"],
            library: ["library", 128, 128, "rgba(22, 8, 14, 0.26)"],
            basement: ["stone", 128, 128, "rgba(14, 22, 38, 0.42)"],
            attic: ["wood", 128, 128, "rgba(38, 28, 18, 0.30)"],
            study: ["wood", 128, 128, "rgba(26, 20, 14, 0.18)"]
        };
        const spec = artMap[theme];
        if (spec && artLoaded[spec[0]]) {
            floorPatterns[theme] = makeTintedPattern(ctx, artImages[spec[0]], spec[1], spec[2], spec[3]);
            return floorPatterns[theme];
        }

        const c = document.createElement("canvas");
        const g = c.getContext("2d");

        if (theme === "hallway") {
            c.width = 64; c.height = 64;
            g.fillStyle = "#484256"; g.fillRect(0, 0, 64, 64);
            g.fillStyle = "#5c5369"; g.fillRect(0, 0, 32, 32); g.fillRect(32, 32, 32, 32);
            g.strokeStyle = "rgba(20,16,30,0.3)"; g.lineWidth = 1.5;
            g.strokeRect(0, 0, 32, 32); g.strokeRect(32, 0, 32, 32);
            g.strokeRect(0, 32, 32, 32); g.strokeRect(32, 32, 32, 32);
        } else if (theme === "parlor") {
            c.width = 96; c.height = 48;
            g.fillStyle = "#5c3d3e"; g.fillRect(0, 0, 96, 48);
            [0, 16, 32].forEach((y, i) => {
                g.fillStyle = i % 2 === 0 ? "#664343" : "#563839"; g.fillRect(0, y, 96, 15);
                g.fillStyle = "rgba(30,16,18,0.35)"; g.fillRect(0, y + 15, 96, 1);
                g.fillRect((i * 37 + 18) % 96, y, 1.5, 16);
            });
        } else if (theme === "kitchen") {
            c.width = 56; c.height = 56;
            g.fillStyle = "#505d61"; g.fillRect(0, 0, 56, 56);
            g.fillStyle = "#7a7d76"; g.fillRect(0, 0, 28, 28); g.fillRect(28, 28, 28, 28);
            g.strokeStyle = "rgba(22,28,30,0.32)"; g.strokeRect(0, 0, 28, 28); g.strokeRect(28, 28, 28, 28);
        } else if (theme === "conservatory") {
            c.width = 72; c.height = 72;
            g.fillStyle = "#2d453b"; g.fillRect(0, 0, 72, 72);
            [[2, 2, 32, 32, "#395749"], [38, 2, 32, 22, "#345143"], [38, 28, 32, 42, "#3e5d4e"], [2, 38, 32, 32, "#334f42"]]
                .forEach(([x, y, w, h, col]) => { g.fillStyle = col; roundRectPath(g, x, y, w, h, 6); g.fill(); });
        } else if (theme === "library") {
            c.width = 64; c.height = 64;
            g.fillStyle = "#4d2c32"; g.fillRect(0, 0, 64, 64);
            g.fillStyle = "#5d353c";
            g.beginPath(); g.moveTo(32, 0); g.lineTo(64, 32); g.lineTo(32, 64); g.lineTo(0, 32); g.closePath(); g.fill();
            g.strokeStyle = "rgba(24,10,14,0.3)"; g.stroke();
        } else if (theme === "basement") {
            c.width = 64; c.height = 64;
            g.fillStyle = "#2a303d"; g.fillRect(0, 0, 64, 64);
            [[2, 2, 28, 18, "#343b4a"], [34, 2, 28, 18, "#303746"], [2, 24, 18, 18, "#313847"], [24, 24, 38, 18, "#373f50"], [2, 46, 36, 16, "#323948"], [42, 46, 20, 16, "#363d4d"]]
                .forEach(([x, y, w, h, col]) => { g.fillStyle = col; roundRectPath(g, x, y, w, h, 4); g.fill(); });
        } else if (theme === "attic") {
            c.width = 88; c.height = 44;
            g.fillStyle = "#574431"; g.fillRect(0, 0, 88, 44);
            [0, 22].forEach((y, i) => {
                g.fillStyle = i === 0 ? "#634e38" : "#513f2d"; g.fillRect(0, y, 88, 21);
                g.fillStyle = "rgba(28,18,10,0.4)"; g.fillRect(0, y + 21, 88, 1);
                g.fillRect((i * 44 + 20) % 88, y, 1.5, 22);
            });
        } else {
            c.width = 96; c.height = 48;
            g.fillStyle = "#5c4a35"; g.fillRect(0, 0, 96, 48);
            [0, 16, 32].forEach((y, i) => {
                g.fillStyle = i % 2 === 0 ? "#66523b" : "#564531"; g.fillRect(0, y, 96, 15);
                g.fillStyle = "rgba(25,18,10,0.35)"; g.fillRect(0, y + 15, 96, 1);
            });
        }
        floorPatterns[theme] = ctx.createPattern(c, "repeat");
        return floorPatterns[theme];
    }

    function tracePoly(ctx, pts, toPx) {
        if (!pts || pts.length < 3) return;
        const [x0, y0] = toPx(pts[0][0], pts[0][1]);
        ctx.beginPath(); ctx.moveTo(x0, y0);
        for (let i = 1; i < pts.length; i++) {
            const [x, y] = toPx(pts[i][0], pts[i][1]);
            ctx.lineTo(x, y);
        }
        ctx.closePath();
    }

    function traceGenPoly(ctx, gp, toPx) {
        ctx.beginPath();
        const outer = gp.outer;
        if (!outer || outer.length < 3) return;
        const [x0, y0] = toPx(outer[0][0], outer[0][1]);
        ctx.moveTo(x0, y0);
        for (let i = 1; i < outer.length; i++) {
            const [x, y] = toPx(outer[i][0], outer[i][1]);
            ctx.lineTo(x, y);
        }
        ctx.closePath();
        if (gp.holes) {
            for (const hole of gp.holes) {
                if (hole.length < 3) continue;
                const [hx0, hy0] = toPx(hole[0][0], hole[0][1]);
                ctx.moveTo(hx0, hy0);
                for (let i = 1; i < hole.length; i++) {
                    const [hx, hy] = toPx(hole[i][0], hole[i][1]);
                    ctx.lineTo(hx, hy);
                }
                ctx.closePath();
            }
        }
    }

    function drawFern(ctx, cx, cy, rad, rot = 0) {
        ctx.save(); ctx.translate(cx, cy); ctx.rotate(rot);
        for (let i = 0; i < 8; i++) {
            ctx.save(); ctx.rotate((i / 8) * Math.PI * 2);
            ctx.fillStyle = i % 2 === 0 ? "#2f7d57" : "#44a071";
            ctx.beginPath(); ctx.moveTo(0, 0);
            ctx.quadraticCurveTo(rad * 0.55, -rad * 0.26, rad, 0);
            ctx.quadraticCurveTo(rad * 0.55, rad * 0.26, 0, 0);
            ctx.fill(); ctx.restore();
        }
        ctx.fillStyle = "#86efac"; ctx.beginPath(); ctx.arc(0, 0, rad * 0.14, 0, Math.PI * 2); ctx.fill();
        ctx.restore();
    }

    function drawSprite(ctx, key, x, y, w, h, rotRad = 0, padPx = 0) {
        if (!isArtReady(key)) return false;
        const img = artImages[key];
        ctx.save();
        ctx.translate(x + w * 0.5, y + h * 0.5);
        if (rotRad) ctx.rotate(rotRad);
        const dw = (rotRad && Math.abs(Math.sin(rotRad)) > 0.7 ? h : w) + padPx * 2;
        const dh = (rotRad && Math.abs(Math.sin(rotRad)) > 0.7 ? w : h) + padPx * 2;
        ctx.drawImage(img, -dw * 0.5, -dh * 0.5, dw, dh);
        ctx.restore();
        return true;
    }

    function drawWarmGlow(ctx, gx, gy, rad, color, alpha) {
        const g = ctx.createRadialGradient(gx, gy, 1, gx, gy, rad);
        g.addColorStop(0, color.replace("A", alpha.toFixed(3)));
        g.addColorStop(1, color.replace("A", "0"));
        ctx.fillStyle = g;
        ctx.beginPath(); ctx.arc(gx, gy, rad, 0, Math.PI * 2); ctx.fill();
    }

    function drawFurniture(ctx, f, rectPx, time) {
        const [x, y, w, h] = rectPx(f.bounds);
        const cx = x + w * 0.5, cy = y + h * 0.5;
        ctx.fillStyle = "rgba(6,8,14,0.44)";
        roundRectPath(ctx, x + 3, y + 4, w, h, 5);
        ctx.fill();

        const isVertical = h > w * 1.45;
        const fl = 0.86 + 0.14 * Math.sin(time * 8.4 + cx * 0.1);

        // Native sprite orientation: back/top at -Y (North), usable front/seat faces +Y (South).
        // World Y points North: south wall items need rot=Math.PI, west wall rot=-PI/2, east wall rot=+PI/2.
        if (f.kind === "sofa") {
            const rot = f.id === "parlor_sofa" ? Math.PI : 0;
            if (drawSprite(ctx, "sofa", x, y, w, h, rot, 2)) return;
        } else if (f.kind === "armchair") {
            const rot = f.id === "lib_armchair_w" ? -Math.PI * 0.5
                : f.id === "lib_armchair_e" ? Math.PI * 0.5
                : f.id === "parlor_armchair" ? Math.PI * 0.5
                : f.id === "study_armchair" ? -Math.PI * 0.25 : 0;
            if (drawSprite(ctx, "armchair", x, y, w, h, rot, 2)) return;
        } else if (f.kind === "table") {
            if (drawSprite(ctx, "table", x, y, w, h, 0, 2)) {
                drawWarmGlow(ctx, cx, cy - h * 0.06, Math.min(w, h) * 0.65, "rgba(255,212,112,A)", 0.34 * fl);
                return;
            }
        } else if (f.kind === "desk") {
            if (drawSprite(ctx, "desk", x, y, w, h, 0, 2)) {
                drawWarmGlow(ctx, x + w * 0.22, y + h * 0.34, Math.min(w, h) * 0.62, "rgba(110,231,183,A)", 0.30 * fl);
                return;
            }
        } else if (f.kind === "counter") {
            if (drawSprite(ctx, "kitchenIsland", x, y, w, h, 0, 2)) return;
        } else if (f.kind === "stove") {
            // West wall stove: rotate -90 deg so knobs face East into the kitchen.
            if (drawSprite(ctx, "stove", x, y, w, h, -Math.PI * 0.5, 2)) return;
        } else if (f.kind === "boiler") {
            if (drawSprite(ctx, "boiler", x, y, w, h, 0, 3)) {
                drawWarmGlow(ctx, x + w * 0.56, cy, Math.min(w, h) * 0.55, "rgba(251,146,60,A)", 0.42 * fl);
                return;
            }
        } else if (f.kind === "bench") {
            const southWallBench = f.id === "hall_bench_w" || f.id === "hall_bench" ||
                f.id === "cons_bench_w" || f.id === "cons_bench_e";
            if (drawSprite(ctx, "bench", x, y, w, h, southWallBench ? Math.PI : 0, 2)) return;
        } else if (f.kind === "barrels") {
            const rot = f.id === "base_barrels" ? Math.PI : 0;
            if (drawSprite(ctx, "barrels", x, y, w, h, rot, 2)) return;
        } else if (f.kind === "workbench") {
            const rot = f.id === "base_workbench" ? Math.PI : 0;
            const lampX = rot ? x + w * 0.32 : x + w * 0.68;
            const lampY = rot ? y + h * 0.66 : y + h * 0.34;
            if (drawSprite(ctx, "workbench", x, y, w, h, rot, 2)) {
                drawWarmGlow(ctx, lampX, lampY, Math.min(w, h) * 0.56, "rgba(255,204,102,A)", 0.34 * fl);
                return;
            }
        } else if (f.kind === "globe") {
            if (drawSprite(ctx, "globe", x, y, w, h, 0, 2)) return;
        } else if (f.kind === "trunk" || f.id === "attic_trunk" || f.id === "parlor_cabinet" || f.id === "kitchen_pantry") {
            const key = f.id === "kitchen_pantry" ? "wardrobe" : "trunk";
            const rot = f.id === "parlor_trunk" ? Math.PI : 0;
            if (drawSprite(ctx, key, x, y, w, h, rot, 2)) return;
        } else if (f.kind === "crate" || f.id === "attic_post" || f.id === "base_pipe_col") {
            if (drawSprite(ctx, "crate", x, y, w, h, 0, 1)) return;
        } else if (f.kind === "planter" || (f.kind === "pillar" && f.id.startsWith("cons_"))) {
            // Keep Conservatory stone planters cleanly square and aligned symmetrically.
            const rot = f.id.startsWith("cons_") ? 0 : (f.id.endsWith("_e") ? Math.PI * 0.5 : 0);
            if (drawSprite(ctx, "fern", x, y, w, h, rot, 4)) return;
        } else if (f.id === "study_bookshelf" || f.id === "study_bookshelf_s" || f.id.startsWith("lib_shelf")) {
            const rot = isVertical ? Math.PI * 0.5 : (f.id === "study_bookshelf_s" ? Math.PI : 0);
            if (drawSprite(ctx, "bookshelf", x, y, w, h, rot, 1)) return;
        }

        // Procedural fallbacks while sprites load
        if (f.id === "parlor_table") {
            ctx.fillStyle = "#6e3f2e"; ctx.strokeStyle = "#3c1f16"; ctx.lineWidth = 2;
            roundRectPath(ctx, x, y, w, h, 10); ctx.fill(); ctx.stroke();
            ctx.fillStyle = "rgba(248,240,224,0.88)"; ctx.beginPath(); ctx.ellipse(cx - w * 0.12, cy, w * 0.17, h * 0.28, 0, 0, Math.PI * 2); ctx.fill();
            ctx.fillStyle = "#d4a24d"; ctx.beginPath(); ctx.arc(cx + w * 0.24, cy - 3, Math.min(w, h) * 0.13, 0, Math.PI * 2); ctx.fill();
            ctx.fillStyle = `rgba(255,218,120,${0.9 * fl})`; ctx.beginPath(); ctx.arc(cx + w * 0.24, cy - 3, Math.min(w, h) * 0.075 * fl, 0, Math.PI * 2); ctx.fill();
        } else if (f.id === "kitchen_island") {
            ctx.fillStyle = "#d8d4c8"; ctx.strokeStyle = "#5c6066"; ctx.lineWidth = 2;
            roundRectPath(ctx, x, y, w, h, 5); ctx.fill(); ctx.stroke();
            ctx.fillStyle = "#a67549"; roundRectPath(ctx, x + w * 0.12, y + h * 0.22, w * 0.34, h * 0.56, 3); ctx.fill();
            ctx.fillStyle = "#5d8099"; ctx.beginPath(); ctx.arc(x + w * 0.72, cy, Math.min(w, h) * 0.26, 0, Math.PI * 2); ctx.fill();
            ctx.fillStyle = "#faf6ee"; ctx.beginPath(); ctx.arc(x + w * 0.72, cy, Math.min(w, h) * 0.18, 0, Math.PI * 2); ctx.fill();
        } else if (f.id === "study_desk") {
            ctx.fillStyle = "#6c482f"; ctx.strokeStyle = "#362113"; ctx.lineWidth = 2;
            roundRectPath(ctx, x, y, w, h, 4); ctx.fill(); ctx.stroke();
            ctx.fillStyle = "#224c3e"; ctx.strokeStyle = "#c9a45c"; ctx.lineWidth = 1;
            roundRectPath(ctx, cx - w * 0.24, y + h * 0.18, w * 0.48, h * 0.64, 3); ctx.fill(); ctx.stroke();
        } else if (f.id.startsWith("study_bookshelf") || f.id.startsWith("lib_shelf")) {
            ctx.fillStyle = "#4c3224"; ctx.strokeStyle = "#27170e"; ctx.lineWidth = 2;
            roundRectPath(ctx, x, y, w, h, 4); ctx.fill(); ctx.stroke();
            const cols = ["#9e3f47", "#3b6e75", "#c9973e", "#5b4e7d", "#4c7a52", "#b56a41"];
            const n = Math.max(4, Math.floor(Math.max(w, h) / 10));
            if (isVertical) {
                const bh = (h - 8) / n;
                for (let i = 0; i < n; i++) { ctx.fillStyle = cols[i % cols.length]; ctx.fillRect(x + 6, y + 4 + i * bh, w - 12, bh - 1); }
            } else {
                const bw = (w - 8) / n;
                for (let i = 0; i < n; i++) { ctx.fillStyle = cols[i % cols.length]; ctx.fillRect(x + 4 + i * bw, y + 6, bw - 1, h - 12); }
            }
        } else if (f.kind === "pillar" && f.id.startsWith("cons_")) {
            ctx.fillStyle = "#6c736d"; ctx.strokeStyle = "#363c38"; ctx.lineWidth = 2;
            roundRectPath(ctx, x, y, w, h, 6); ctx.fill(); ctx.stroke();
            drawFern(ctx, cx, cy, Math.min(w, h) * 0.52, Math.sin(time * 0.8 + cx) * 0.04);
        } else if (f.kind === "planter") {
            ctx.fillStyle = "#8a5337"; ctx.beginPath(); ctx.arc(cx, cy, Math.min(w, h) * 0.36, 0, Math.PI * 2); ctx.fill();
            drawFern(ctx, cx, cy, Math.min(w, h) * 0.50, 0.4);
        } else if (f.id === "base_boiler") {
            ctx.fillStyle = "#525866"; ctx.strokeStyle = "#272c36"; ctx.lineWidth = 2;
            roundRectPath(ctx, x, y, w, h, 10); ctx.fill(); ctx.stroke();
            ctx.strokeStyle = "#d97742"; ctx.lineWidth = 3;
            ctx.beginPath(); ctx.arc(cx, cy, Math.min(w, h) * 0.30, 0, Math.PI * 2); ctx.stroke();
            ctx.fillStyle = "#fb923c"; ctx.beginPath(); ctx.arc(cx, cy, 4, 0, Math.PI * 2); ctx.fill();
        } else {
            ctx.fillStyle = f.blocksLight ? "#554238" : "#725842"; ctx.strokeStyle = "#2b1f19"; ctx.lineWidth = 2;
            roundRectPath(ctx, x, y, w, h, 5); ctx.fill(); ctx.stroke();
        }
    }

    function drawGhost(ctx, g, toPx, scale, time) {
        const [gx, gy] = toPx(g.x, g.y);
        const r = 0.44 * scale;
        const bob = Math.sin(time * 3.8) * 3.5;
        const flen = Math.max(1e-5, Math.hypot(g.fx, -g.fy));
        const ux = g.fx / flen, uy = -g.fy / flen;
        const sx = -uy, sy = ux;

        const palette = {
            dustwick: "#f2f8f7", hushmire: "#ddd6fe", clatterkin: "#fef3c7",
            frostbell: "#cffafe", inkwell: "#c7d2fe", emberwisp: "#fed7aa"
        };
        const isCaught = g.state === "Trapped";
        const isAlert = g.state === "Spotted";
        const isSlow = g.state === "SlowedBySalt";
        const body = isCaught ? "#a7f3d0" : isAlert ? "#fde0c2" : isSlow ? "#e2e8f0" : (palette[g.id] || "#f2f8f7");
        // Hushmire fades nearly invisible until hit by direct or mirror-reflected light!
        const baseAlpha = (g.id === "hushmire" && !g.lit && !isCaught) ? 0.28 : 1.0;

        const spriteKey = "ghost_" + g.id;
        ctx.save(); ctx.translate(gx, gy + bob);
        const grad = ctx.createRadialGradient(0, 0, r * 0.2, 0, 0, r * 2.2);
        const haloCol = isAlert ? "rgba(251,146,60,0.46)"
            : isCaught ? "rgba(110,231,183,0.52)"
            : g.id === "emberwisp" ? "rgba(251,146,60,0.38)"
            : g.id === "frostbell" ? "rgba(103,232,249,0.40)"
            : g.id === "clatterkin" ? "rgba(253,224,71,0.30)"
            : g.id === "inkwell" ? "rgba(129,140,248,0.30)"
            : "rgba(165,243,252,0.30)";
        grad.addColorStop(0, haloCol);
        grad.addColorStop(1, "rgba(0,0,0,0)");
        ctx.fillStyle = grad; ctx.beginPath(); ctx.arc(0, 0, r * 2.2, 0, Math.PI * 2); ctx.fill();

        if (isArtReady(spriteKey)) {
            // Soft ground shadow (stays under floating bob)
            ctx.fillStyle = "rgba(6,8,14,0.30)";
            ctx.beginPath(); ctx.ellipse(0, r * 1.12 - bob * 0.5, r * 0.80, r * 0.28, 0, 0, Math.PI * 2); ctx.fill();

            ctx.globalAlpha = baseAlpha;
            const pulseScale = isAlert ? 1.07 + 0.04 * Math.sin(time * 12) : isCaught ? 0.96 + 0.03 * Math.sin(time * 6) : 1.0;
            const sway = Math.sin(time * 2.4) * 0.05 + ux * 0.06;
            const flipX = ux < -0.15;
            const targetSize = r * 3.05 * pulseScale;
            drawFittedSprite(ctx, spriteKey, 0, -r * 0.08, targetSize, targetSize, sway, flipX);

            // Subtle signature aura particles around the painted ghost
            if (g.id === "frostbell") {
                ctx.fillStyle = "#cffafe";
                for (let k = 0; k < 4; k++) {
                    const a = time * 1.8 + k * 1.571;
                    ctx.globalAlpha = 0.72 * baseAlpha;
                    ctx.beginPath(); ctx.arc(Math.cos(a) * r * 1.38, Math.sin(a) * r * 1.05, 2.2, 0, Math.PI * 2); ctx.fill();
                }
            } else if (g.id === "emberwisp") {
                ctx.fillStyle = "#fb923c";
                for (let k = 0; k < 4; k++) {
                    const ph = (time * 2.2 + k * 0.25) % 1;
                    const a = k * 1.57 + time * 1.3;
                    const d = r * (0.85 + ph * 0.85);
                    ctx.globalAlpha = (1 - ph) * 0.85;
                    ctx.beginPath(); ctx.arc(Math.cos(a) * d, Math.sin(a) * d * 0.7 - ph * 8, 2.3 * (1 - ph * 0.35), 0, Math.PI * 2); ctx.fill();
                }
            } else if (g.id === "inkwell") {
                ctx.fillStyle = "rgba(129,140,248,0.60)";
                for (let k = 0; k < 2; k++) {
                    ctx.globalAlpha = 0.65 * baseAlpha;
                    ctx.beginPath();
                    ctx.arc(-ux * r * (0.9 + k * 0.5) + sx * Math.sin(time * 4.5 + k) * 4, r * 0.35 + k * 3, 2.4, 0, Math.PI * 2);
                    ctx.fill();
                }
            }
            ctx.globalAlpha = 1;
        } else {
            // Procedural fallback while sprite loads
            const wave = Math.sin(time * 6.5) * r * 0.28;
            ctx.fillStyle = body; ctx.globalAlpha = 0.85 * baseAlpha;
            ctx.beginPath(); ctx.moveTo(sx * r * 0.72, sy * r * 0.72);
            ctx.quadraticCurveTo(-ux * r * 1.15 + sx * wave, -uy * r * 1.15 + sy * wave, -ux * r * 1.7 + sx * wave, -uy * r * 1.7 + sy * wave);
            ctx.quadraticCurveTo(-ux * r * 1.15 - sx * wave, -uy * r * 1.15 - sy * wave, -sx * r * 0.72, -sy * r * 0.72);
            ctx.closePath(); ctx.fill();

            ctx.globalAlpha = baseAlpha;
            ctx.fillStyle = body; ctx.strokeStyle = isCaught ? "#047857" : isAlert ? "#c2410c" : g.id === "frostbell" ? "#06b6d4" : g.id === "emberwisp" ? "#ea580c" : "#3b5663"; ctx.lineWidth = 2;
            ctx.beginPath(); ctx.arc(0, 0, r, 0, Math.PI * 2); ctx.fill(); ctx.stroke();

            ctx.globalAlpha = g.id === "hushmire" && !g.lit && !isCaught ? 0.58 : 1.0;
            for (const sign of [-1, 1]) {
                const ex = ux * r * 0.28 + sx * r * 0.28 * sign;
                const ey = uy * r * 0.28 + sy * r * 0.28 * sign;
                ctx.fillStyle = "#16202e"; ctx.beginPath(); ctx.arc(ex, ey, r * 0.16, 0, Math.PI * 2); ctx.fill();
                ctx.fillStyle = isAlert ? "#fb923c" : g.id === "frostbell" ? "#67e8f9" : g.id === "emberwisp" ? "#fdba74" : "#99f6e4";
                ctx.beginPath(); ctx.arc(ex + ux * r * 0.04, ey + uy * r * 0.04, r * 0.07, 0, Math.PI * 2); ctx.fill();
            }
        }
        ctx.restore();

        // Mirror-Lock stun ring (when Hushmire is caught in a reflected mirror beam!)
        if (g.mirrorLocked && !isCaught) {
            ctx.save();
            ctx.strokeStyle = "rgba(125,211,252,0.92)";
            ctx.lineWidth = 2.6;
            ctx.setLineDash([6, 4]);
            ctx.beginPath(); ctx.arc(gx, gy + bob, r * 1.56, time * 2.4, time * 2.4 + Math.PI * 2); ctx.stroke();
            ctx.setLineDash([]);
            ctx.restore();
        }

        // AcousticEcho expanding violet chime ring
        if (typeof g.echoAge === "number" && g.echoAge >= 0 && g.echoAge < 1.6) {
            const t = g.echoAge / 1.6;
            ctx.save();
            ctx.strokeStyle = `rgba(192,132,252,${(1 - t) * 0.85})`;
            ctx.lineWidth = 3.2 - t * 2.0;
            ctx.beginPath(); ctx.arc(gx, gy, r * (1.2 + t * 4.4), 0, Math.PI * 2); ctx.stroke();
            ctx.strokeStyle = `rgba(233,213,255,${(1 - t) * 0.55})`;
            ctx.lineWidth = 1.6;
            ctx.beginPath(); ctx.arc(gx, gy, r * (0.9 + t * 2.8), 0, Math.PI * 2); ctx.stroke();
            ctx.restore();
        }

        // Expressive ghost tells (! spotted, ♪ lured by music box, ? investigating noise)
        if (!isCaught && (isAlert || g.lured || g.state === "InvestigateNoise")) {
            const sym = isAlert ? "!" : g.lured ? "♪" : "?";
            const col = isAlert ? "#fb7185" : g.lured ? "#fde047" : "#7dd3fc";
            const ty = gy + bob - r * 1.82 - Math.abs(Math.sin(time * 5.2)) * 4;
            ctx.save();
            ctx.fillStyle = "rgba(12,16,30,0.88)"; ctx.strokeStyle = col; ctx.lineWidth = 1.8;
            ctx.beginPath(); ctx.arc(gx, ty, 10, 0, Math.PI * 2); ctx.fill(); ctx.stroke();
            ctx.fillStyle = col; ctx.font = "bold 13px system-ui, sans-serif"; ctx.textAlign = "center";
            ctx.fillText(sym, gx, ty + 4.5);
            ctx.textAlign = "left";
            ctx.restore();
        }
    }

    function drawPlayer(ctx, p, toPx, scale, time, runStatus, frame) {
        const [px, py] = toPx(p.x, p.y);
        const r = 0.39 * scale;
        const alen = Math.max(1e-5, Math.hypot(p.ax, -p.ay));
        const ux = p.ax / alen, uy = -p.ay / alen;
        const sx = -uy, sy = ux;
        const isLighter = p.role === "Lighter";
        const spriteKey = isLighter ? "charLighter" : "charTinkerer";

        ctx.save(); ctx.translate(px, py);
        if (p.isHidden) ctx.globalAlpha = 0.56;
        if (frame?.activeSoloPlayer === 1 && !isLighter) {
            ctx.strokeStyle = "rgba(94,234,212,0.55)"; ctx.lineWidth = 1.6;
            ctx.setLineDash([4, 3]);
            ctx.beginPath(); ctx.arc(0, 0, r * 1.56, 0, Math.PI * 2); ctx.stroke();
            ctx.setLineDash([]);
        }
        ctx.fillStyle = "rgba(0,0,0,0.38)"; ctx.beginPath(); ctx.ellipse(2, 5, r * 1.15, r * 0.96, 0, 0, Math.PI * 2); ctx.fill();
        if (p.emf >= 5 && !p.isHidden) {
            const ep = (time * 1.6) % 1;
            ctx.strokeStyle = `rgba(251,113,133,${(1 - ep) * 0.85})`; ctx.lineWidth = 2.6;
            ctx.beginPath(); ctx.arc(0, 0, r * (1.2 + ep * 3.0), 0, Math.PI * 2); ctx.stroke();
        }
        if (p.seenByGhost) {
            ctx.strokeStyle = "rgba(251,113,133,0.92)"; ctx.lineWidth = 3.2;
            ctx.beginPath(); ctx.arc(0, 0, r * (1.28 + 0.14 * Math.sin(time * 12)), 0, Math.PI * 2); ctx.stroke();
        }
        // Per-player circular battery arc
        const bat = Math.max(0, Math.min(1, p.battery ?? 1));
        ctx.strokeStyle = "rgba(15,23,42,0.55)"; ctx.lineWidth = 2.6;
        ctx.beginPath(); ctx.arc(0, 0, r * 1.24, 0, Math.PI * 2); ctx.stroke();
        ctx.strokeStyle = bat <= 0.30 ? "#fb7185" : isLighter ? "#fde047" : "#5eead4";
        ctx.lineWidth = 2.4;
        ctx.beginPath(); ctx.arc(0, 0, r * 1.24, -Math.PI * 0.5, -Math.PI * 0.5 + Math.PI * 2 * bat); ctx.stroke();

        if (isArtReady(spriteKey)) {
            const ang = Math.atan2(uy, ux);
            // Both sprites face +X (RIGHT); offset slightly forward so the held lantern sits near the cone origin.
            const maxW = r * 3.35, maxH = r * 2.55;
            drawFittedSprite(ctx, spriteKey, 0, 0, maxW, maxH, ang, false, r * 0.18, 0);

            // Soft lantern tip glow (matches active UV/warm flashlight state)
            if (p.flashlightOn && !p.isHidden) {
                const gx = ux * r * 1.18 + sx * (isLighter ? -r * 0.28 : r * 0.02);
                const gy = uy * r * 1.18 + sy * (isLighter ? -r * 0.28 : r * 0.02);
                const gCol = p.lampMode === "UvLamp" ? "rgba(192,132,252,A)" : isLighter ? "rgba(255,232,140,A)" : "rgba(167,243,208,A)";
                drawWarmGlow(ctx, gx, gy, r * 0.72, gCol, 0.58);
            }

            // Crisp small L/T corner badge pip on the bottom-left of the battery arc
            const bx = -r * 0.94, by = r * 0.92;
            ctx.fillStyle = isLighter ? "#b45309" : "#0f766e";
            ctx.strokeStyle = "#fff8e7"; ctx.lineWidth = 1.4;
            ctx.beginPath(); ctx.arc(bx, by, Math.max(6.5, r * 0.34), 0, Math.PI * 2); ctx.fill(); ctx.stroke();
            ctx.fillStyle = "#fffbeb"; ctx.font = "bold 8.5px system-ui, sans-serif"; ctx.textAlign = "center";
            ctx.fillText(isLighter ? "L" : "T", bx, by + 3); ctx.textAlign = "left";
        } else {
            ctx.fillStyle = isLighter ? "#d97706" : "#0f766e"; ctx.strokeStyle = "#fff8e7"; ctx.lineWidth = 2;
            ctx.beginPath(); ctx.ellipse(0, 0, r, r * 0.88, Math.atan2(uy, ux), 0, Math.PI * 2); ctx.fill(); ctx.stroke();
            ctx.fillStyle = isLighter ? (p.lampMode === "UvLamp" ? "#c084fc" : "#fcd34d") : "#5eead4";
            ctx.beginPath(); ctx.arc(-ux * r * 0.08, -uy * r * 0.08, r * 0.54, 0, Math.PI * 2); ctx.fill();
            ctx.fillStyle = "#14182a"; ctx.font = "bold 11px system-ui, sans-serif"; ctx.textAlign = "center";
            ctx.fillText(isLighter ? "L" : "T", -ux * r * 0.08, -uy * r * 0.08 + 4); ctx.textAlign = "left";

            // Held lantern
            const lx = ux * r * 1.05 + sx * r * 0.34, ly = uy * r * 1.05 + sy * r * 0.34;
            ctx.fillStyle = !p.flashlightOn || p.isHidden ? "#5c5346" : p.lampMode === "UvLamp" ? "#e9d5ff" : "#fff3b0";
            ctx.strokeStyle = p.lampMode === "UvLamp" ? "#7e22ce" : "#b45309"; ctx.lineWidth = 1.6;
            ctx.beginPath(); ctx.arc(lx, ly, r * 0.24, 0, Math.PI * 2); ctx.fill(); ctx.stroke();
        }

        // Carried trap mini-sprite badge next to Tinkerer
        if (!isLighter && frame?.trap?.state === "Carried" && !p.isHidden) {
            const tCol = frame.trap.kind === "PrismLight" ? "#c084fc"
                : frame.trap.kind === "ChimeJar" ? "#67e8f9" : "#fbbf24";
            const tKey = trapKeyForKind(frame.trap.kind);
            const tx = r * 0.96, ty = r * 0.88;
            ctx.fillStyle = "rgba(15,23,42,0.92)"; ctx.strokeStyle = tCol; ctx.lineWidth = 1.6;
            ctx.beginPath(); ctx.arc(tx, ty, Math.max(8, r * 0.44), 0, Math.PI * 2); ctx.fill(); ctx.stroke();
            if (!drawFittedSprite(ctx, tKey, tx, ty, Math.max(13, r * 0.72), Math.max(13, r * 0.72))) {
                ctx.fillStyle = tCol;
                ctx.beginPath(); ctx.arc(tx, ty, r * 0.16, 0, Math.PI * 2); ctx.fill();
            }
        }

        // Visible white pixel breath puffs in Freezing Cold Zones!
        if (p.breath && !p.isHidden) {
            for (let b = 0; b < 4; b++) {
                const ph = (time * 1.15 + b * 0.25) % 1;
                const bx = ux * r * (0.95 + ph * 1.45) + sx * Math.sin(ph * 6 + b) * 5;
                const by = uy * r * (0.95 + ph * 1.45) - ph * 8;
                const sz = 7.5 * (0.65 + ph * 0.65);
                ctx.fillStyle = `rgba(224,242,254,${(1 - ph) * 0.88})`;
                ctx.fillRect(bx - sz * 0.5, by - sz * 0.5, sz, sz);
            }
        }
        ctx.restore();

        if (p.prompt && runStatus === "Playing") {
            const txt = frame?.stripKeyHints
                ? p.prompt.replace(/^\[[^\]]+\]\s*/, "")
                : p.prompt;
            ctx.font = "bold 10.5px system-ui, sans-serif";
            const tw = ctx.measureText(txt).width;
            const bx = px - tw * 0.5 - 7, by = py - r - 26;
            ctx.fillStyle = "rgba(18,22,38,0.92)"; ctx.strokeStyle = "#fde68a"; ctx.lineWidth = 1.2;
            roundRectPath(ctx, bx, by, tw + 14, 19, 6); ctx.fill(); ctx.stroke();
            ctx.fillStyle = "#fef08a"; ctx.fillText(txt, bx + 7, by + 13);
        }
    }

    function drawFrame(canvas, staticData, frame) {
        if (!canvas || !staticData || !frame) return;
        const dpr = Math.min(window.devicePixelRatio || 1, 2);
        const rect = canvas.getBoundingClientRect();
        const cw = Math.max(320, Math.round(rect.width * dpr));
        const ch = Math.max(200, Math.round(rect.height * dpr));
        if (canvas.width !== cw || canvas.height !== ch) { canvas.width = cw; canvas.height = ch; }
        const lw = Math.max(160, Math.round(cw * 0.5));
        const lh = Math.max(100, Math.round(ch * 0.5));
        if (lightCanvas.width !== lw || lightCanvas.height !== lh) { lightCanvas.width = lw; lightCanvas.height = lh; }

        const ctx = canvas.getContext("2d");
        ctx.save(); ctx.scale(dpr, dpr);
        const vw = rect.width, vh = rect.height, pad = 3;
        const scale = Math.min((vw - pad * 2) / staticData.width, (vh - pad * 2) / staticData.height);
        const ox = (vw - staticData.width * scale) * 0.5;
        const oy = (vh - staticData.height * scale) * 0.5;
        const worldH = staticData.height;
        const animT = performance.now() * 0.001;

        ensureAmbient(staticData.width, staticData.height);
        ensureFlourSpecks(staticData.flourPatches);

        const toPx = (x, y) => [ox + x * scale, oy + (worldH - y) * scale];
        const rectPx = (b) => {
            const [x0, y0] = toPx(b.minX, b.maxY);
            const [x1, y1] = toPx(b.maxX, b.minY);
            return [x0, y0, x1 - x0, y1 - y0];
        };

        ctx.fillStyle = "#0b0d17"; ctx.fillRect(0, 0, vw, vh);

        // 1. All 8 room floor patterns + soft interior wall ambient occlusion
        for (const r of staticData.rooms) {
            const [x, y, w, h] = rectPx(r.bounds);
            ctx.fillStyle = ensureFloorPattern(ctx, r.theme) || "#3a3548";
            ctx.fillRect(x, y, w, h);
            ctx.save();
            ctx.strokeStyle = "rgba(8, 10, 18, 0.36)";
            ctx.lineWidth = Math.max(8, 0.36 * scale);
            ctx.strokeRect(x + ctx.lineWidth * 0.5, y + ctx.lineWidth * 0.5, Math.max(0, w - ctx.lineWidth), Math.max(0, h - ctx.lineWidth));
            ctx.restore();
        }

        // 2. Cold Zone frosty blue tint from DenseGrid2f!
        if (frame.coldCells?.length) {
            for (const cc of frame.coldCells) {
                const [cx, cy] = toPx(cc.x, cc.y);
                const s = cc.halfSize * 2.15 * scale;
                ctx.fillStyle = `rgba(103, 232, 249, ${cc.intensity * 0.24})`;
                ctx.fillRect(cx - s * 0.5, cy - s * 0.5, s, s);
            }
        }

        // 3a. Decorative emerald Persian accent rugs in Parlor, Study & Library (non-blocking)
        if (isArtReady("rugEmerald")) {
            const roomRugs = [
                { room: "parlor",  rect: { minX: 3.3,  minY: 0.72, maxX: 8.75, maxY: 4.25 } },
                { room: "study",   rect: { minX: 25.8, minY: 7.5,  maxX: 31.2, maxY: 10.9 } },
                { room: "library", rect: { minX: 13.8, minY: 12.9, maxX: 20.2, maxY: 15.65 } }
            ];
            for (const rr of roomRugs) {
                if (!staticData.rooms.some(r => r.id === rr.room)) continue;
                const [ex, ey, ew, eh] = rectPx(rr.rect);
                ctx.save();
                ctx.shadowColor = "rgba(0,0,0,0.40)";
                ctx.shadowBlur = 8;
                ctx.globalAlpha = 0.90;
                ctx.drawImage(artImages.rugEmerald, ex, ey, ew, eh);
                ctx.restore();
                ctx.fillStyle = "rgba(12, 16, 20, 0.14)";
                ctx.fillRect(ex, ey, ew, eh);
            }
        }

        // 3b. Victorian Glasshouse Conservatory architectural details (central skylight & stone garden cross-walkway)
        const consRoom = staticData.rooms.find(r => r.id === "conservatory");
        if (consRoom) {
            const [cx0, cy0, cw0, ch0] = rectPx(consRoom.bounds);
            const midX = cx0 + cw0 * 0.5, midY = cy0 + ch0 * 0.5;
            ctx.save();
            // Soft moonlit overhead glass wash
            const sg = ctx.createRadialGradient(midX, midY, cw0 * 0.05, midX, midY, cw0 * 0.62);
            sg.addColorStop(0, "rgba(186, 238, 224, 0.16)");
            sg.addColorStop(0.65, "rgba(110, 210, 190, 0.08)");
            sg.addColorStop(1, "rgba(10, 28, 24, 0)");
            ctx.fillStyle = sg;
            ctx.fillRect(cx0, cy0, cw0, ch0);

            // Symmetrical limestone cross-walkway linking the 4 garden doors
            ctx.fillStyle = "rgba(218, 226, 214, 0.18)";
            ctx.strokeStyle = "rgba(130, 170, 152, 0.30)";
            ctx.lineWidth = 1.2;
            const pathW = 1.9 * scale;
            ctx.fillRect(midX - pathW * 0.5, cy0 + 2, pathW, ch0 - 4);
            ctx.fillRect(cx0 + 2, midY - pathW * 0.5, cw0 - 4, pathW);
            // Central octagonal compass stone medallion
            ctx.beginPath();
            ctx.arc(midX, midY, 1.18 * scale, 0, Math.PI * 2);
            ctx.fillStyle = "rgba(220, 234, 222, 0.22)";
            ctx.fill();
            ctx.strokeStyle = "rgba(180, 224, 200, 0.42)";
            ctx.lineWidth = 1.6;
            ctx.stroke();
            ctx.beginPath();
            ctx.arc(midX, midY, 0.72 * scale, 0, Math.PI * 2);
            ctx.strokeStyle = "rgba(252, 216, 125, 0.34)";
            ctx.lineWidth = 1.2;
            ctx.stroke();

            // Delicate glasshouse perimeter trim & faint diagonal skylight mullions
            ctx.strokeStyle = "rgba(148, 216, 204, 0.26)";
            ctx.lineWidth = 2;
            ctx.strokeRect(cx0 + 3, cy0 + 3, cw0 - 6, ch0 - 6);
            ctx.strokeStyle = "rgba(186, 238, 230, 0.08)";
            ctx.lineWidth = 1;
            ctx.beginPath();
            ctx.moveTo(cx0, cy0); ctx.lineTo(cx0 + cw0, cy0 + ch0);
            ctx.moveTo(cx0 + cw0, cy0); ctx.lineTo(cx0, cy0 + ch0);
            ctx.moveTo(midX, cy0); ctx.lineTo(midX, cy0 + ch0);
            ctx.moveTo(cx0, midY); ctx.lineTo(cx0 + cw0, midY);
            ctx.stroke();
            ctx.restore();
        }

        // 3. Ornate Safe Hallway rug (painted Nano Banana art with procedural fallback) + Charging Station
        const [rx, ry, rw, rh] = rectPx(staticData.safeZone);
        if (artLoaded.rug) {
            ctx.save();
            ctx.shadowColor = "rgba(0,0,0,0.45)";
            ctx.shadowBlur = 10;
            ctx.shadowOffsetY = 2;
            ctx.drawImage(artImages.rug, rx - 4, ry - 2, rw + 8, rh + 4);
            ctx.restore();
            ctx.fillStyle = "rgba(18, 10, 16, 0.16)";
            ctx.fillRect(rx, ry, rw, rh);
        } else {
            ctx.fillStyle = "#e7d5b2";
            for (let ty = ry + 6; ty < ry + rh - 6; ty += 9) { ctx.fillRect(rx - 5, ty, 5, 3); ctx.fillRect(rx + rw, ty, 5, 3); }
            ctx.fillStyle = "#662f42"; roundRectPath(ctx, rx, ry, rw, rh, 4); ctx.fill();
            ctx.strokeStyle = "#d4af6e"; ctx.lineWidth = 2; roundRectPath(ctx, rx + 5, ry + 5, rw - 10, rh - 10, 3); ctx.stroke();
        }
        ctx.font = "bold 10px Georgia, serif"; ctx.fillStyle = "rgba(255,244,214,0.92)";
        ctx.fillText(frame.lang === "de" ? "SICHERER FLUR" : "SAFE HALLWAY", rx + 14, ry + 20);

        if (staticData.chargingStation) {
            const [cx, cy] = toPx(staticData.chargingStation[0], staticData.chargingStation[1]);
            const pulse = 0.65 + 0.35 * Math.sin(animT * 3.5);
            ctx.strokeStyle = `rgba(110,231,183,${pulse})`; ctx.lineWidth = 2;
            ctx.beginPath(); ctx.arc(cx, cy, 0.58 * scale, 0, Math.PI * 2); ctx.stroke();
            ctx.fillStyle = "rgba(16,185,129,0.22)"; ctx.beginPath(); ctx.arc(cx, cy, 0.45 * scale, 0, Math.PI * 2); ctx.fill();
            ctx.font = "bold 9px system-ui, sans-serif"; ctx.fillStyle = "#a7f3d0"; ctx.textAlign = "center";
            ctx.fillText(frame.lang === "de" ? "LADEN" : "CHARGER", cx, cy + 3); ctx.textAlign = "left";
        }

        // 4. Flour patches + footprints
        for (const patch of staticData.flourPatches) {
            let minX = 1e9, minY = 1e9, maxX = -1e9, maxY = -1e9;
            for (const [px, py] of patch) { if (px < minX) minX = px; if (px > maxX) maxX = px; if (py < minY) minY = py; if (py > maxY) maxY = py; }
            const [x, y, w, h] = rectPx({ minX, minY, maxX, maxY });
            ctx.fillStyle = "rgba(244,238,224,0.72)"; roundRectPath(ctx, x, y, w, h, 14); ctx.fill();
        }
        for (const sp of flourSpecks) {
            const [sx, sy] = toPx(sp.x, sp.y);
            ctx.fillStyle = `rgba(255,252,242,${sp.alpha * 0.65})`; ctx.beginPath(); ctx.arc(sx, sy, sp.rad * scale, 0, Math.PI * 2); ctx.fill();
        }
        for (const fp of frame.footprints) {
            const [fx, fy] = toPx(fp.x, fp.y);
            const col = fp.discovered ? "#fde047" : "rgba(140,134,124,0.5)";
            ctx.fillStyle = col; ctx.beginPath(); ctx.arc(fx, fy, 0.1 * scale, 0, Math.PI * 2); ctx.fill();
            ctx.beginPath(); ctx.arc(fx + fp.fx * 0.14 * scale, fy - fp.fy * 0.14 * scale, 0.06 * scale, 0, Math.PI * 2); ctx.fill();
        }

        // 5. Salt lines
        for (const sl of frame.saltLines || []) {
            const [sx, sy] = toPx(sl.x, sl.y);
            const tx = -sl.ny * 0.72 * scale, ty = -sl.nx * 0.72 * scale;
            ctx.strokeStyle = sl.disturbed ? "#fde047" : "#f8fafc";
            ctx.lineWidth = sl.disturbed ? 3 : 4;
            ctx.setLineDash(sl.disturbed ? [4, 5] : []);
            ctx.beginPath(); ctx.moveTo(sx - tx, sy - ty); ctx.lineTo(sx + tx, sy + ty); ctx.stroke();
            ctx.setLineDash([]);
        }

        // 6. Hiding spots (with painted Wardrobe & Attic Bed sprites!)
        const wallLeftPx = toPx(0.52, 0)[0];
        const wallRightPx = toPx(staticData.width - 0.52, 0)[0];
        for (const h of staticData.hidingSpots) {
            const [x, y, w, hh] = rectPx(h.bounds);
            const drewSprite = h.id === "hide_wardrobe"
                ? drawSprite(ctx, "wardrobe", x, y, w, hh, 0, 1)
                : h.id === "hide_attic_bed"
                    ? drawSprite(ctx, "bed", x, y, w, hh, 0, 2)
                    : false;
            if (!drewSprite) {
                ctx.fillStyle = "#1f474d"; roundRectPath(ctx, x, y, w, hh, 4); ctx.fill();
            }
            ctx.save(); ctx.setLineDash([5, 4]); ctx.strokeStyle = "rgba(110,231,183,0.82)"; ctx.lineWidth = 1.8; roundRectPath(ctx, x, y, w, hh, 4); ctx.stroke(); ctx.restore();
            ctx.font = "bold 9.5px system-ui, sans-serif";
            const tw = ctx.measureText(h.label).width;
            const halfLabel = tw * 0.5;
            const lx = Math.max(wallLeftPx + halfLabel + 4, Math.min(wallRightPx - halfLabel - 4, x + w * 0.5));
            const ly = y + hh - 4;
            ctx.fillStyle = "rgba(10, 16, 28, 0.84)";
            roundRectPath(ctx, lx - halfLabel - 5, ly - 10, tw + 10, 13, 4);
            ctx.fill();
            ctx.fillStyle = "#d4faf4"; ctx.textAlign = "center";
            ctx.fillText(h.label, lx, ly); ctx.textAlign = "left";
        }

        // 7. Noise polygons (running/sneaking/Music Box!)
        for (const p of frame.players) {
            if (p.noise?.length >= 3) {
                tracePoly(ctx, p.noise, toPx);
                ctx.strokeStyle = p.running ? "rgba(251,146,60,0.45)" : "rgba(186,230,253,0.22)";
                ctx.setLineDash([5, 4]); ctx.lineWidth = 1.5; ctx.stroke(); ctx.setLineDash([]);
            }
        }
        if (frame.musicBox?.active && frame.musicBox.noise?.length >= 3) {
            tracePoly(ctx, frame.musicBox.noise, toPx);
            ctx.fillStyle = `rgba(251,191,36,${0.06 + 0.05 * Math.sin(animT * 5)})`; ctx.fill();
            ctx.strokeStyle = "rgba(253,224,71,0.55)"; ctx.setLineDash([8, 6]); ctx.lineWidth = 1.8; ctx.stroke(); ctx.setLineDash([]);
        }

        // 8. Optional CDT NavMesh wireframe & path
        if (frame.showNavDebug) {
            ctx.strokeStyle = "rgba(110,190,255,0.34)"; ctx.lineWidth = 1;
            for (const tri of staticData.navTriangles) {
                tracePoly(ctx, tri, toPx); ctx.stroke();
            }
            if (frame.ghost.path?.length >= 2) {
                ctx.strokeStyle = "#fbbf24"; ctx.lineWidth = 2.8; ctx.beginPath();
                const [px0, py0] = toPx(frame.ghost.path[0][0], frame.ghost.path[0][1]); ctx.moveTo(px0, py0);
                for (let i = 1; i < frame.ghost.path.length; i++) { const [ix, iy] = toPx(frame.ghost.path[i][0], frame.ghost.path[i][1]); ctx.lineTo(ix, iy); }
                ctx.stroke();
            }
        }

        // 9. Furniture & pushable crates
        for (const f of staticData.furniture) drawFurniture(ctx, f, rectPx, animT);
        for (const c of frame.crates || []) {
            const [x, y, w, h] = rectPx(c.bounds);
            if (drawSprite(ctx, "crate", x, y, w, h, 0, 1)) {
                ctx.strokeStyle = "rgba(252,216,125,0.88)"; ctx.lineWidth = 2;
                roundRectPath(ctx, x, y, w, h, 3); ctx.stroke();
            } else {
                ctx.fillStyle = "#92623a"; ctx.strokeStyle = "#f2c179"; ctx.lineWidth = 2;
                roundRectPath(ctx, x, y, w, h, 3); ctx.fill(); ctx.stroke();
                ctx.beginPath(); ctx.moveTo(x + 3, y + 3); ctx.lineTo(x + w - 3, y + h - 3); ctx.moveTo(x + 3, y + h - 3); ctx.lineTo(x + w - 3, y + 3); ctx.stroke();
            }
        }

        // 10. Puzzles: UV Runes, Books, Fuse Box, Painting, Batteries, Music Box
        const consRevealed = (frame.uvRunes || []).some(r => r.id === "rune_cons" && r.revealed);
        const targetOrder = frame.puzzles?.targetBookOrder || [];
        const roman = ["I", "II", "III"];
        for (const b of frame.books || []) {
            const [bx, by] = toPx(b.x, b.y);
            const bcol = b.colorName === "Ruby" ? "#e11d48" : b.colorName === "Moss" ? "#10b981" : "#f59e0b";
            const bKey = b.colorName === "Ruby" ? "propBookRuby" : b.colorName === "Moss" ? "propBookMoss" : "propBookAmber";
            if (!frame.puzzles?.secretPassageOpen) {
                const gp = 0.5 + 0.5 * Math.sin(animT * 3.8 + bx * 0.1);
                ctx.fillStyle = `rgba(253,230,138,${0.14 + gp * 0.16})`;
                ctx.beginPath(); ctx.arc(bx, by, Math.max(15, 0.48 * scale) + gp * 3, 0, Math.PI * 2); ctx.fill();
            }
            const bkSize = Math.max(24, 0.78 * scale);
            if (b.pressedCorrectly) {
                ctx.strokeStyle = "#fff"; ctx.lineWidth = 2.4;
                roundRectPath(ctx, bx - bkSize * 0.42, by - bkSize * 0.52, bkSize * 0.84, bkSize * 1.04, 4);
                ctx.stroke();
            }
            if (!drawFittedSprite(ctx, bKey, bx, by, bkSize, bkSize)) {
                ctx.fillStyle = bcol; ctx.strokeStyle = b.pressedCorrectly ? "#fff" : "#1e1b24"; ctx.lineWidth = b.pressedCorrectly ? 2.5 : 1.5;
                ctx.fillRect(bx - 7, by - 9, 14, 18); ctx.strokeRect(bx - 7, by - 9, 14, 18);
            }
            if (consRevealed && !frame.puzzles?.secretPassageOpen) {
                const ord = targetOrder.indexOf(b.colorName);
                if (ord >= 0 && ord < 3) {
                    ctx.fillStyle = "rgba(12,16,30,0.88)"; ctx.strokeStyle = "#fde68a"; ctx.lineWidth = 1.2;
                    ctx.beginPath(); ctx.arc(bx, by, 7.5, 0, Math.PI * 2); ctx.fill(); ctx.stroke();
                    ctx.fillStyle = "#fffbeb"; ctx.font = "bold 9.5px Georgia, serif"; ctx.textAlign = "center";
                    ctx.fillText(roman[ord], bx, by + 3.5);
                    ctx.textAlign = "left";
                }
            }
        }
        if (staticData.fuseBoxPosition) {
            const [fx, fy] = toPx(staticData.fuseBoxPosition[0], staticData.fuseBoxPosition[1]);
            const fbSize = Math.max(30, 0.98 * scale);
            if (!frame.puzzles.fuseRepaired) {
                const fp = 0.5 + 0.5 * Math.sin(animT * 7.2);
                ctx.fillStyle = `rgba(251,191,36,${0.16 + fp * 0.18})`;
                ctx.beginPath(); ctx.arc(fx, fy, fbSize * 0.62 + fp * 4, 0, Math.PI * 2); ctx.fill();
            } else {
                ctx.fillStyle = "rgba(16,185,129,0.22)";
                ctx.beginPath(); ctx.arc(fx, fy, fbSize * 0.62, 0, Math.PI * 2); ctx.fill();
            }
            if (!drawFittedSprite(ctx, "propFusebox", fx, fy, fbSize, fbSize)) {
                ctx.fillStyle = frame.puzzles.fuseRepaired ? "#10b981" : "#f59e0b";
                ctx.fillRect(fx - 10, fy - 10, 20, 20); ctx.strokeStyle = "#fef3c7"; ctx.lineWidth = 1.6; ctx.strokeRect(fx - 10, fy - 10, 20, 20);
                ctx.fillStyle = "#1f2937"; ctx.fillRect(fx - 2, fy - 6, 4, 12);
            }
            if (!frame.puzzles.fuseRepaired) {
                ctx.fillStyle = Math.sin(animT * 18) > 0.25 ? "#fef08a" : "#fde047";
                ctx.font = "bold 12px system-ui, sans-serif"; ctx.textAlign = "center";
                ctx.fillText("⚡", fx, fy - fbSize * 0.54); ctx.textAlign = "left";
            } else {
                ctx.fillStyle = "#6ee7b7";
                ctx.font = "bold 12px system-ui, sans-serif"; ctx.textAlign = "center";
                ctx.fillText("✓", fx, fy - fbSize * 0.52); ctx.textAlign = "left";
            }
            const fTxt = frame.puzzles.fuseRepaired
                ? (frame.lang === "de" ? "AN" : "ON")
                : (frame.lang === "de" ? "SICH." : "FUSE");
            ctx.font = "bold 8.5px system-ui, sans-serif";
            const ftw = ctx.measureText(fTxt).width;
            ctx.fillStyle = "rgba(10,16,28,0.86)";
            roundRectPath(ctx, fx - ftw * 0.5 - 4, fy + fbSize * 0.44, ftw + 8, 12, 3);
            ctx.fill();
            ctx.fillStyle = frame.puzzles.fuseRepaired ? "#a7f3d0" : "#fde68a"; ctx.textAlign = "center";
            ctx.fillText(fTxt, fx, fy + fbSize * 0.44 + 9); ctx.textAlign = "left";
        }
        if (staticData.paintingPosition) {
            const [px, py] = toPx(staticData.paintingPosition[0], staticData.paintingPosition[1]);
            const ptSize = Math.max(40, 1.38 * scale);
            if (!frame.puzzles?.paintingStraightened) {
                const pp = 0.5 + 0.5 * Math.sin(animT * 3.4);
                ctx.fillStyle = `rgba(252,216,125,${0.14 + pp * 0.16})`;
                ctx.beginPath(); ctx.arc(px, py, ptSize * 0.52 + pp * 4, 0, Math.PI * 2); ctx.fill();
            }
            const tiltRad = (frame.paintingTiltDeg || 0) * Math.PI / 180;
            if (!drawFittedSprite(ctx, "propPainting", px, py, ptSize, ptSize * 0.85, tiltRad)) {
                ctx.save(); ctx.translate(px, py); ctx.rotate(tiltRad);
                ctx.fillStyle = "#5c3b28"; ctx.strokeStyle = "#e6b85c"; ctx.lineWidth = 2;
                ctx.fillRect(-16, -8, 32, 16); ctx.strokeRect(-16, -8, 32, 16); ctx.restore();
            }
            if (!frame.puzzles?.paintingStraightened) {
                ctx.fillStyle = "#fde68a"; ctx.font = "bold 10.5px system-ui, sans-serif"; ctx.textAlign = "center";
                ctx.fillText("↻ !", px, py + ptSize * 0.52); ctx.textAlign = "left";
            }
        }
        for (const bat of frame.batteries || []) {
            if (bat.collected) continue;
            const [bx, by0] = toPx(bat.x, bat.y);
            const bob = Math.sin(animT * 4.2 + bx) * 2.4;
            const by = by0 + bob;
            const batSize = Math.max(22, 0.72 * scale);
            ctx.fillStyle = "rgba(52,211,153,0.24)";
            ctx.beginPath(); ctx.arc(bx, by, batSize * 0.56, 0, Math.PI * 2); ctx.fill();
            if (!drawFittedSprite(ctx, "propBattery", bx, by, batSize, batSize)) {
                ctx.fillStyle = "#34d399"; ctx.fillRect(bx - 6, by - 4, 12, 8);
                ctx.fillStyle = "#fde68a"; ctx.fillRect(bx + 6, by - 2, 3, 4);
            }
        }
        if (frame.musicBox && !frame.musicBox.carried) {
            const [mx, my] = toPx(frame.musicBox.x, frame.musicBox.y);
            const mbSize = Math.max(28, 0.90 * scale);
            if (frame.musicBox.active) {
                const mp = 0.5 + 0.5 * Math.sin(animT * 6.0);
                ctx.fillStyle = `rgba(253,224,71,${0.18 + mp * 0.16})`;
                ctx.beginPath(); ctx.arc(mx, my, mbSize * 0.62 + mp * 4, 0, Math.PI * 2); ctx.fill();
            }
            if (!drawFittedSprite(ctx, "propMusicbox", mx, my, mbSize, mbSize)) {
                ctx.fillStyle = "#b45309"; ctx.strokeStyle = "#fde68a"; ctx.lineWidth = 1.8;
                ctx.fillRect(mx - 8, my - 7, 16, 14); ctx.strokeRect(mx - 8, my - 7, 16, 14);
            }
            if (frame.musicBox.active) {
                ctx.fillStyle = "#fde047"; ctx.font = "bold 12px system-ui, sans-serif";
                for (let n = 0; n < 2; n++) {
                    const ph = (animT * 0.9 + n * 0.5) % 1;
                    ctx.globalAlpha = 1 - ph;
                    ctx.fillText(n === 0 ? "♪" : "♫", mx - 7 + n * 12 + Math.sin(ph * 6) * 4, my - mbSize * 0.45 - ph * 18);
                }
                ctx.globalAlpha = 1;
            }
        }

        // 11. Ghost visibility polygon (shows Clipper2 hiding cutouts!)
        const isAlert = frame.ghost.state === "Spotted";
        for (const gp of frame.ghost.visibility) {
            traceGenPoly(ctx, gp, toPx);
            ctx.fillStyle = isAlert ? "rgba(251,113,85,0.22)" : "rgba(110,225,215,0.14)"; ctx.fill("evenodd");
            ctx.strokeStyle = isAlert ? "rgba(255,165,120,0.75)" : "rgba(125,232,220,0.55)"; ctx.lineWidth = 1.5; ctx.stroke();
        }

        // 12. Real-time atmospheric darkness & clipped/reflected lightmap (half-res for speed & soft edges)!
        lightCtx.save();
        lightCtx.setTransform(1, 0, 0, 1, 0, 0); lightCtx.clearRect(0, 0, lw, lh); lightCtx.scale(lw / vw, lh / vh);
        const isDet = frame.difficulty === "detective";
        lightCtx.fillStyle = frame.puzzles.fuseRepaired
            ? (isDet ? "rgba(11,13,27,0.54)" : "rgba(11,13,27,0.48)")
            : (isDet ? "rgba(11,13,27,0.68)" : "rgba(11,13,27,0.62)");
        lightCtx.fillRect(0, 0, vw, vh);
        lightCtx.globalCompositeOperation = "destination-out";

        const cutRadial = (wx, wy, rad, alpha) => {
            const [sx, sy] = toPx(wx, wy);
            const g = lightCtx.createRadialGradient(sx, sy, 4, sx, sy, rad * scale);
            g.addColorStop(0, `rgba(0,0,0,${alpha})`); g.addColorStop(1, "rgba(0,0,0,0)");
            lightCtx.fillStyle = g; lightCtx.beginPath(); lightCtx.arc(sx, sy, rad * scale, 0, Math.PI * 2); lightCtx.fill();
        };
        const sz = staticData.safeZone;
        cutRadial((sz.minX + sz.maxX) * 0.5, (sz.minY + sz.maxY) * 0.5, 6.2, 0.92);
        const consLightRoom = staticData.rooms.find(r => r.id === "conservatory");
        if (consLightRoom) {
            cutRadial(
                (consLightRoom.bounds.minX + consLightRoom.bounds.maxX) * 0.5,
                (consLightRoom.bounds.minY + consLightRoom.bounds.maxY) * 0.5,
                5.4, 0.36);
        }
        // Subtle ambient light pools from painted candelabras, desk lamp, boiler & workbench oil lamp
        for (const f of staticData.furniture) {
            if (f.kind === "table" || f.kind === "desk" || f.kind === "boiler" || f.kind === "workbench") {
                const fcX = (f.bounds.minX + f.bounds.maxX) * 0.5;
                const fcY = (f.bounds.minY + f.bounds.maxY) * 0.5;
                cutRadial(fcX, fcY, 2.5, f.kind === "boiler" ? 0.52 : 0.42);
            }
        }
        if (frame.puzzles.fuseRepaired) {
            for (const [lx, ly] of staticData.poweredLights || []) cutRadial(lx, ly, 4.4, 0.85);
        }

        for (const p of frame.players) {
            cutRadial(p.x, p.y, 1.9, 0.78);
            const flickerOff = p.flickering && Math.sin(animT * 37 + p.id) > 0.62;
            if (p.flashlightOn && !p.isHidden && !flickerOff) {
                const maxR = (p.role === "Lighter" ? 8.2 : 5.5) * scale;
                const [px, py] = toPx(p.x, p.y);
                const cg = lightCtx.createRadialGradient(px, py, 4, px, py, maxR);
                cg.addColorStop(0, "rgba(0,0,0,1)"); cg.addColorStop(1, "rgba(0,0,0,0.22)");
                lightCtx.fillStyle = cg;
                for (const gp of p.cone) { traceGenPoly(lightCtx, gp, toPx); lightCtx.fill("evenodd"); }
                lightCtx.fillStyle = "rgba(0,0,0,0.92)";
                for (const gp of p.reflected || []) { traceGenPoly(lightCtx, gp, toPx); lightCtx.fill("evenodd"); }
            }
        }
        cutRadial(frame.ghost.x, frame.ghost.y, 2.1, 0.72);
        lightCtx.restore();
        ctx.drawImage(lightCanvas, 0, 0, vw, vh);

        // 13. Additive volumetric bloom for primary AND reflected mirror cones!
        ctx.save(); ctx.globalCompositeOperation = "lighter";
        for (const p of frame.players) {
            const flickerOff = p.flickering && Math.sin(animT * 37 + p.id) > 0.62;
            if (!p.flashlightOn || p.isHidden || flickerOff) continue;
            const isUv = p.lampMode === "UvLamp";
            const fillCol = isUv ? "rgba(192,132,252,0.28)" : p.role === "Lighter" ? "rgba(255,216,110,0.26)" : "rgba(160,242,224,0.22)";
            ctx.fillStyle = fillCol;
            for (const gp of p.cone) { traceGenPoly(ctx, gp, toPx); ctx.fill("evenodd"); }
            ctx.fillStyle = isUv ? "rgba(216,180,254,0.34)" : "rgba(255,238,160,0.30)";
            for (const gp of p.reflected || []) { traceGenPoly(ctx, gp, toPx); ctx.fill("evenodd"); }
        }
        ctx.restore();

        // Mirrors: dark wooden backing on -normal, bright reflective glass + chevron + near rotation hint
        const hasReflected = (frame.players || []).some(p => p.reflected?.length > 0 && p.flashlightOn && !p.isHidden);
        for (const m of frame.mirrors || []) {
            const [ax, ay] = toPx(m.ax, m.ay), [bx, by] = toPx(m.bx, m.by);
            const nx = m.nx, ny = -m.ny; // canvas Y is inverted relative to world Y
            const backOff = 2.6, frontOff = 1.8;
            const mx = (ax + bx) * 0.5, my = (ay + by) * 0.5;
            const nearAny = (frame.players || []).some(p => Math.hypot(p.x - m.cx, p.y - m.cy) <= 2.3);
            if (nearAny) {
                ctx.save();
                ctx.strokeStyle = "rgba(186,230,253,0.45)";
                ctx.setLineDash([4, 4]); ctx.lineWidth = 1.4;
                ctx.beginPath(); ctx.arc(mx, my, 0.72 * scale, 0, Math.PI * 2); ctx.stroke();
                ctx.restore();
            }
            // Wooden backing (-normal side)
            ctx.strokeStyle = "#451a03"; ctx.lineWidth = 5; ctx.lineCap = "round";
            ctx.beginPath(); ctx.moveTo(ax - nx * backOff, ay - ny * backOff); ctx.lineTo(bx - nx * backOff, by - ny * backOff); ctx.stroke();
            ctx.strokeStyle = "#92400e"; ctx.lineWidth = 2.5;
            ctx.beginPath(); ctx.moveTo(ax - nx * backOff, ay - ny * backOff); ctx.lineTo(bx - nx * backOff, by - ny * backOff); ctx.stroke();
            // Reflective glass edge (+normal side)
            ctx.strokeStyle = "#7dd3fc"; ctx.lineWidth = 3.2;
            ctx.beginPath(); ctx.moveTo(ax + nx * frontOff, ay + ny * frontOff); ctx.lineTo(bx + nx * frontOff, by + ny * frontOff); ctx.stroke();
            ctx.strokeStyle = "#f0f9ff"; ctx.lineWidth = 1.4;
            ctx.beginPath(); ctx.moveTo(ax + nx * frontOff, ay + ny * frontOff); ctx.lineTo(bx + nx * frontOff, by + ny * frontOff); ctx.stroke();
            // Reflection direction chevron
            const tx = -ny, ty = nx;
            const tipX = mx + nx * 10, tipY = my + ny * 10;
            ctx.strokeStyle = "rgba(186, 230, 253, 0.9)"; ctx.lineWidth = 1.6;
            ctx.beginPath();
            ctx.moveTo(mx + nx * 5 - tx * 3.5, my + ny * 5 - ty * 3.5);
            ctx.lineTo(tipX, tipY);
            ctx.lineTo(mx + nx * 5 + tx * 3.5, my + ny * 5 + ty * 3.5);
            ctx.stroke();
            ctx.lineCap = "butt";
            if (hasReflected) {
                const sp = 0.65 + 0.35 * Math.sin(animT * 10 + mx);
                ctx.fillStyle = `rgba(255,250,205,${sp * 0.72})`;
                ctx.beginPath(); ctx.arc(mx + nx * frontOff, my + ny * frontOff, 3.2 + sp * 2.2, 0, Math.PI * 2); ctx.fill();
            }
        }

        // Revealed UV runes: house puzzle runes (warm gold/cyan) vs ghost clue glyph (violet swirl), drawn above mirrors & below headers
        for (const r of frame.uvRunes || []) {
            if (!r.revealed) continue;
            const [ux, uy] = toPx(r.x, r.y);
            const isPuzzleRune = r.id === "rune_cons" || r.id === "rune_study";
            // Orbiting sparkles distinguish ghost UV glyphs from house puzzle runes
            const sparkCol = isPuzzleRune ? (r.id === "rune_study" ? "#99f6e4" : "#fde68a") : "#d8b4fe";
            const sparkCount = isPuzzleRune ? 3 : 4;
            for (let k = 0; k < sparkCount; k++) {
                const ang = animT * (isPuzzleRune ? 1.5 : 2.8) + k * (Math.PI * 2 / sparkCount);
                const rad = isPuzzleRune ? 11 : 14;
                ctx.fillStyle = sparkCol;
                ctx.globalAlpha = 0.65 + 0.35 * Math.sin(animT * 6 + k);
                ctx.beginPath(); ctx.arc(ux + Math.cos(ang) * rad, uy + Math.sin(ang) * rad * 0.72, isPuzzleRune ? 1.7 : 2.2, 0, Math.PI * 2); ctx.fill();
            }
            ctx.globalAlpha = 1;
            const ly = r.id === "rune_cons" ? uy + 20 : uy + 15;
            ctx.font = "bold 10.5px Georgia, serif";
            const tw = ctx.measureText(r.symbol).width;
            ctx.fillStyle = "rgba(12, 16, 30, 0.90)";
            roundRectPath(ctx, ux - tw * 0.5 - 5, ly - 9, tw + 10, 14, 5);
            ctx.fill();
            ctx.strokeStyle = isPuzzleRune ? "rgba(253, 230, 138, 0.78)" : "rgba(192, 132, 252, 0.88)";
            ctx.lineWidth = 1;
            ctx.stroke();
            ctx.fillStyle = isPuzzleRune ? (r.id === "rune_study" ? "#99f6e4" : "#fde68a") : "#e9d5ff";
            ctx.textAlign = "center";
            ctx.fillText(r.symbol, ux, ly + 1.5);
            ctx.textAlign = "left";
        }

        // 14. Walls & crisp room labels above twilight veil
        for (const w of staticData.walls) {
            const [x, y, ww, wh] = rectPx(w.bounds);
            ctx.fillStyle = w.isExterior ? "#1e243a" : "#28304d"; ctx.fillRect(x, y, ww, wh);
            ctx.strokeStyle = "#485480"; ctx.lineWidth = 1.4; ctx.strokeRect(x, y, ww, wh);
        }
        ctx.font = "bold 10.5px Georgia, serif";
        for (const r of staticData.rooms) {
            const [rx0, ry0] = rectPx(r.bounds);
            const label = r.displayName.toUpperCase();
            const lw = ctx.measureText(label).width;
            ctx.fillStyle = "rgba(10, 14, 26, 0.72)";
            roundRectPath(ctx, rx0 + 6, ry0 + 5, lw + 10, 15, 4);
            ctx.fill();
            ctx.fillStyle = "rgba(255,245,220,0.82)";
            ctx.fillText(label, rx0 + 11, ry0 + 16);
        }

        // 15. Doors
        const barred = new Set(frame.barredDoorIds || []);
        const frozen = new Set(frame.frozenDoorIds || []);
        for (const d of staticData.doors) {
            const [x, y, dw, dh] = rectPx(d.bounds);
            if (d.isSecret) {
                if (barred.has(d.id)) {
                    ctx.fillStyle = "#4c3224"; ctx.fillRect(x, y, dw, dh);
                    ctx.strokeStyle = "#a78bfa"; ctx.lineWidth = 1.8; ctx.strokeRect(x, y, dw, dh);
                } else {
                    ctx.fillStyle = "rgba(110,231,183,0.22)"; ctx.fillRect(x, y, dw, dh);
                }
            } else if (frozen.has(d.id)) {
                ctx.fillStyle = "rgba(103,232,249,0.58)"; ctx.fillRect(x, y, dw, dh);
                ctx.strokeStyle = "#e0f2fe"; ctx.lineWidth = 2.2; ctx.strokeRect(x, y, dw, dh);
                ctx.beginPath(); ctx.moveTo(x + 2, y + dh * 0.5); ctx.lineTo(x + dw - 2, y + dh * 0.5);
                ctx.moveTo(x + dw * 0.5, y + 2); ctx.lineTo(x + dw * 0.5, y + dh - 2); ctx.stroke();
            } else if (barred.has(d.id)) {
                ctx.fillStyle = "#8a4224"; ctx.fillRect(x, y, dw, dh);
                ctx.strokeStyle = "#f6be73"; ctx.lineWidth = 2; ctx.strokeRect(x, y, dw, dh);
                ctx.beginPath(); ctx.moveTo(x + 2, y + 2); ctx.lineTo(x + dw - 2, y + dh - 2); ctx.moveTo(x + 2, y + dh - 2); ctx.lineTo(x + dw - 2, y + 2); ctx.stroke();
            } else {
                ctx.fillStyle = "rgba(244,214,152,0.22)"; ctx.fillRect(x, y, dw, dh);
                ctx.strokeStyle = d.requiresUvUnlock && !frame.puzzles.uvLockRevealed ? "#c084fc" : "rgba(244,214,152,0.60)";
                ctx.lineWidth = 1.5; ctx.strokeRect(x, y, dw, dh);
            }
        }

        // 16. Trap (painted BellNet / PrismLight / ChimeJar sprites inside dashed trigger radius!)
        if (frame.trap.state !== "Carried") {
            const [tx, ty] = toPx(frame.trap.x, frame.trap.y);
            const tr = frame.trap.radius * scale;
            const col = frame.trap.state === "Triggered" ? "#6ee7b7"
                : frame.trap.kind === "PrismLight" ? "#c084fc"
                : frame.trap.kind === "ChimeJar" ? "#67e8f9" : "#fbbf24";
            const tKey = trapKeyForKind(frame.trap.kind);
            const glowCol = frame.trap.state === "Triggered" ? "rgba(110,231,183,A)"
                : frame.trap.kind === "PrismLight" ? "rgba(192,132,252,A)"
                : frame.trap.kind === "ChimeJar" ? "rgba(103,232,249,A)" : "rgba(251,191,36,A)";
            drawWarmGlow(ctx, tx, ty, tr * 0.95, glowCol, frame.trap.state === "Triggered" ? 0.34 : 0.18);
            ctx.save(); ctx.translate(tx, ty); ctx.rotate(animT * 0.45);
            ctx.setLineDash([8, 5]); ctx.strokeStyle = col; ctx.lineWidth = 2.5;
            ctx.beginPath(); ctx.arc(0, 0, tr, 0, Math.PI * 2); ctx.stroke(); ctx.restore();
            const spriteSize = Math.max(36, Math.min(tr * 1.48, 1.8 * scale));
            if (!drawFittedSprite(ctx, tKey, tx, ty, spriteSize, spriteSize, animT * 0.18)) {
                ctx.fillStyle = col; ctx.beginPath(); ctx.arc(tx, ty, 5, 0, Math.PI * 2); ctx.fill();
            }
        }

        // Soft golden click-to-walk target indicator
        if (frame.mouseGoal && frame.runStatus === "Playing") {
            const [gx, gy] = toPx(frame.mouseGoal.x, frame.mouseGoal.y);
            const pulse = 0.5 + 0.5 * Math.sin(animT * 6.5);
            ctx.strokeStyle = `rgba(252,216,125,${0.48 + pulse * 0.35})`;
            ctx.lineWidth = 2;
            ctx.beginPath(); ctx.arc(gx, gy, (0.28 + pulse * 0.14) * scale, 0, Math.PI * 2); ctx.stroke();
            ctx.fillStyle = "rgba(252,216,125,0.75)";
            ctx.beginPath(); ctx.arc(gx, gy, 3, 0, Math.PI * 2); ctx.fill();
        }

        // Soft highlight ring when hovering a clickable interactable on desktop
        if (frame.hoverTarget && frame.runStatus === "Playing") {
            const [hx, hy] = toPx(frame.hoverTarget.x, frame.hoverTarget.y);
            ctx.save();
            ctx.strokeStyle = "rgba(110, 231, 183, 0.78)";
            ctx.lineWidth = 2;
            ctx.setLineDash([5, 4]);
            ctx.beginPath(); ctx.arc(hx, hy, 0.62 * scale, 0, Math.PI * 2); ctx.stroke();
            ctx.restore();
        }

        // Dust motes, ghost, players
        for (const m of dustMotes) {
            const mx = ((m.x + m.vx * animT) % staticData.width + staticData.width) % staticData.width;
            const my = ((m.y + m.vy * animT) % staticData.height + staticData.height) % staticData.height;
            const [sx, sy] = toPx(mx, my);
            ctx.fillStyle = m.gold ? "rgba(255,226,150,0.3)" : "rgba(180,235,240,0.3)";
            ctx.beginPath(); ctx.arc(sx, sy, m.size * scale, 0, Math.PI * 2); ctx.fill();
        }
        drawGhost(ctx, frame.ghost, toPx, scale, animT);
        for (const p of frame.players) drawPlayer(ctx, p, toPx, scale, animT, frame.runStatus, frame);

        // Celebratory sparkles around the caught ghost (HTML Victory Modal renders the interactive banner!)
        if (frame.runStatus === "Caught") {
            const [gx, gy] = toPx(frame.ghost.x, frame.ghost.y);
            for (const sp of sparkles) {
                const wave = 0.55 + 0.45 * Math.sin(animT * 3.2 + sp.phase);
                const rad = (sp.dist + 0.35 * Math.sin(animT * 1.9 + sp.phase)) * scale;
                const sx = gx + Math.cos(sp.ang + animT * 0.45) * rad;
                const sy = gy + Math.sin(sp.ang + animT * 0.45) * rad;
                ctx.globalAlpha = wave;
                ctx.fillStyle = sp.color;
                ctx.beginPath(); ctx.arc(sx, sy, 2.2 + wave * 2.4, 0, Math.PI * 2); ctx.fill();
            }
            ctx.globalAlpha = 1;
        }

        // Quick co-op "Hier!" ping beacons (4s pulsing lantern ring)
        for (const pg of frame.pings || []) {
            const [pgx, pgy] = toPx(pg.x, pg.y);
            const t = Math.min(1, Math.max(0, pg.age / 4.0));
            const pulse = (pg.age * 1.8) % 1;
            const col = pg.role === "Tinkerer" ? "94,234,212" : "252,216,125";
            ctx.save();
            ctx.strokeStyle = `rgba(${col},${(1 - pulse) * (1 - t) * 0.92})`;
            ctx.lineWidth = 2.8;
            ctx.beginPath(); ctx.arc(pgx, pgy, (0.35 + pulse * 1.6) * scale, 0, Math.PI * 2); ctx.stroke();
            const txt = frame.lang === "de" ? "HIER!" : "HERE!";
            const hasNearbyPrompt = (frame.players || []).some(p => p.prompt && Math.hypot(p.x - pg.x, p.y - pg.y) < 0.9);
            const ly = pgy - Math.max(30, 0.72 * scale) - (hasNearbyPrompt ? 22 : 0) - Math.sin(pg.age * 6) * 3;
            ctx.font = "bold 10px system-ui, sans-serif";
            const tw = ctx.measureText(txt).width;
            ctx.globalAlpha = 1 - t;
            ctx.fillStyle = "rgba(12,16,30,0.88)";
            ctx.strokeStyle = `rgba(${col},0.92)`;
            ctx.lineWidth = 1.4;
            roundRectPath(ctx, pgx - tw * 0.5 - 6, ly - 10, tw + 12, 15, 5);
            ctx.fill(); ctx.stroke();
            ctx.fillStyle = `rgb(${col})`;
            ctx.textAlign = "center";
            ctx.fillText(txt, pgx, ly + 1);
            ctx.textAlign = "left";
            ctx.restore();
        }

        // Cozy atmospheric viewport edge vignettes (freezing cold cyan / spotted rose)
        const anyCold = (frame.players || []).some(p => p.tempC <= 2.5 && !p.isHidden);
        const anySeen = (frame.players || []).some(p => p.seenByGhost && !p.isHidden);
        if (anySeen && frame.runStatus === "Playing") {
            const pulse = 0.14 + 0.08 * Math.sin(animT * 8);
            const vg = ctx.createRadialGradient(vw * 0.5, vh * 0.5, Math.min(vw, vh) * 0.34, vw * 0.5, vh * 0.5, Math.max(vw, vh) * 0.65);
            vg.addColorStop(0, "rgba(0,0,0,0)");
            vg.addColorStop(1, `rgba(244,63,94,${pulse})`);
            ctx.fillStyle = vg; ctx.fillRect(0, 0, vw, vh);
        } else if (anyCold && frame.runStatus === "Playing") {
            const vg = ctx.createRadialGradient(vw * 0.5, vh * 0.5, Math.min(vw, vh) * 0.36, vw * 0.5, vh * 0.5, Math.max(vw, vh) * 0.68);
            vg.addColorStop(0, "rgba(0,0,0,0)");
            vg.addColorStop(1, "rgba(103,232,249,0.16)");
            ctx.fillStyle = vg; ctx.fillRect(0, 0, vw, vh);
        }

        ctx.restore();
    }

    return {
        drawFrame,
        screenToWorld: (canvas, staticData, clientX, clientY) => {
            if (!canvas || !staticData) return null;
            const rect = canvas.getBoundingClientRect();
            const pad = 3;
            const scale = Math.min((rect.width - pad * 2) / staticData.width, (rect.height - pad * 2) / staticData.height);
            const ox = (rect.width - staticData.width * scale) * 0.5;
            const oy = (rect.height - staticData.height * scale) * 0.5;
            return [(clientX - rect.left - ox) / scale, staticData.height - (clientY - rect.top - oy) / scale];
        }
    };
})();
