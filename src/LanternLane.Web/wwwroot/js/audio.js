window.LanternAudio = (() => {
    let ctx = null;
    let muted = false;
    let lastEmfBeep = 0;

    function ensureContext() {
        if (muted) return null;
        if (!ctx) {
            const AC = window.AudioContext || window.webkitAudioContext;
            if (!AC) return null;
            ctx = new AC();
        }
        if (ctx.state === "suspended") ctx.resume().catch(() => {});
        return ctx;
    }

    function tone(freqStart, freqEnd, duration, type, gainVal, delay = 0) {
        const c = ensureContext();
        if (!c) return;
        const t0 = c.currentTime + delay;
        const osc = c.createOscillator();
        const gain = c.createGain();
        osc.type = type;
        osc.frequency.setValueAtTime(freqStart, t0);
        osc.frequency.exponentialRampToValueAtTime(Math.max(40, freqEnd), t0 + duration);
        gain.gain.setValueAtTime(0.0001, t0);
        gain.gain.linearRampToValueAtTime(gainVal, t0 + 0.015);
        gain.gain.exponentialRampToValueAtTime(0.0001, t0 + duration);
        osc.connect(gain);
        gain.connect(c.destination);
        osc.start(t0);
        osc.stop(t0 + duration + 0.02);
    }

    return {
        unlock: () => ensureContext(),
        setMuted: (m) => { muted = !!m; },
        tickEmf: (level) => {
            if (muted || level < 2) return;
            const now = performance.now();
            const interval = level >= 5 ? 160 : level === 4 ? 260 : level === 3 ? 420 : 680;
            if (now - lastEmfBeep >= interval) {
                lastEmfBeep = now;
                const f = 520 + level * 140;
                tone(f, f * 1.03, 0.055, "sine", 0.025 + level * 0.008);
            }
        },
        playEvent: (kind) => {
            if (muted) return;
            switch (kind) {
                case "door": tone(150, 68, 0.16, "triangle", 0.22); break;
                case "hide": tone(260, 175, 0.12, "sine", 0.12); break;
                case "mirror": tone(880, 1175, 0.10, "sine", 0.09); break;
                case "crate": tone(120, 72, 0.22, "sawtooth", 0.08); break;
                case "salt": tone(1400, 900, 0.09, "triangle", 0.05); break;
                case "battery": tone(440, 880, 0.18, "sine", 0.11); break;
                case "music":
                    [587.3, 698.5, 880.0, 1046.5].forEach((f, i) => tone(f, f, 0.14, "sine", 0.08, i * 0.09));
                    break;
                case "uv": tone(620, 780, 0.14, "sine", 0.08); break;
                case "puzzle":
                    [523.25, 659.25, 783.99].forEach((f, i) => tone(f, f, 0.18, "triangle", 0.11, i * 0.07));
                    break;
                case "clue":
                    [523.25, 659.25, 783.99].forEach((f, i) => tone(f, f, 0.20, "sine", 0.12, i * 0.08));
                    break;
                case "trap": tone(440, 587.33, 0.14, "triangle", 0.12); break;
                case "scare":
                    tone(320, 155, 0.30, "sawtooth", 0.08);
                    tone(240, 110, 0.32, "triangle", 0.12, 0.04);
                    break;
                case "caught":
                    [523.25, 659.25, 783.99, 1046.5].forEach((f, i) => tone(f, f * 1.01, 0.32, "sine", 0.12, i * 0.085));
                    break;
            }
        }
    };
})();
