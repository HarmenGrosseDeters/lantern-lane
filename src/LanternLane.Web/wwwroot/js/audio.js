window.LanternAudio = (() => {
    let ctx = null;
    let muted = false;

    function ensureContext() {
        if (muted) return null;
        if (!ctx) {
            const AC = window.AudioContext || window.webkitAudioContext;
            if (!AC) return null;
            ctx = new AC();
        }
        if (ctx.state === "suspended") {
            ctx.resume().catch(() => {});
        }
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
        playEvent: (kind) => {
            if (muted) return;
            switch (kind) {
                case "door":
                    tone(150, 68, 0.16, "triangle", 0.22);
                    tone(90, 52, 0.12, "sine", 0.14, 0.03);
                    break;
                case "hide":
                    tone(260, 175, 0.12, "sine", 0.12);
                    tone(190, 220, 0.09, "triangle", 0.06, 0.05);
                    break;
                case "clue":
                    tone(523.25, 523.25, 0.16, "sine", 0.12, 0);
                    tone(659.25, 659.25, 0.18, "sine", 0.12, 0.08);
                    tone(783.99, 783.99, 0.28, "sine", 0.11, 0.16);
                    break;
                case "trap":
                    tone(440, 587.33, 0.14, "triangle", 0.12);
                    tone(880, 660, 0.22, "sine", 0.08, 0.04);
                    break;
                case "scare":
                    tone(320, 155, 0.30, "sawtooth", 0.08);
                    tone(240, 110, 0.32, "triangle", 0.12, 0.04);
                    break;
                case "caught":
                    [523.25, 659.25, 783.99, 1046.5].forEach((f, i) => {
                        tone(f, f * 1.01, 0.30, "sine", 0.12, i * 0.085);
                    });
                    break;
            }
        }
    };
})();
