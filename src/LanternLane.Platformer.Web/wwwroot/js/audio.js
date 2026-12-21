window.PlatformerAudio = (() => {
    let ctx = null;
    let master = null;
    let muted = false;
    let musicTimer = null;
    let step = 0;

    // Upbeat D-minor cozy-spooky boss motif (echoes Lantern Lane's celesta Leitmotif!)
    const melody = [587.33, 0, 698.46, 659.25, 587.33, 523.25, 0, 659.25, 587.33, 0, 880.0, 783.99, 698.46, 659.25, 523.25, 0];
    const bass   = [146.83, 146.83, 110.0, 146.83, 116.54, 116.54, 130.81, 130.81];

    function ensureCtx() {
        if (ctx) {
            if (ctx.state === "suspended") ctx.resume().catch(() => {});
            return ctx;
        }
        const AC = window.AudioContext || window.webkitAudioContext;
        if (!AC) return null;
        ctx = new AC();
        master = ctx.createGain();
        master.gain.value = muted ? 0 : 0.32;
        master.connect(ctx.destination);
        startMusic();
        return ctx;
    }

    function tone(freq, dur, type = "triangle", vol = 0.25, slideTo = null) {
        if (muted || !ctx || !master) return;
        const t = ctx.currentTime;
        const osc = ctx.createOscillator();
        const gain = ctx.createGain();
        osc.type = type;
        osc.frequency.setValueAtTime(freq, t);
        if (slideTo) osc.frequency.exponentialRampToValueAtTime(Math.max(40, slideTo), t + dur);
        gain.gain.setValueAtTime(0.001, t);
        gain.gain.linearRampToValueAtTime(vol, t + 0.012);
        gain.gain.exponentialRampToValueAtTime(0.001, t + dur);
        osc.connect(gain);
        gain.connect(master);
        osc.start(t);
        osc.stop(t + dur + 0.02);
    }

    function noiseBurst(dur, vol = 0.16, filterFreq = 1800) {
        if (muted || !ctx || !master) return;
        const len = Math.max(1, Math.floor(ctx.sampleRate * dur));
        const buf = ctx.createBuffer(1, len, ctx.sampleRate);
        const data = buf.getChannelData(0);
        for (let i = 0; i < len; i++) data[i] = (Math.random() * 2 - 1) * (1 - i / len);
        const src = ctx.createBufferSource();
        src.buffer = buf;
        const filt = ctx.createBiquadFilter();
        filt.type = "bandpass";
        filt.frequency.value = filterFreq;
        const gain = ctx.createGain();
        gain.gain.value = vol;
        src.connect(filt); filt.connect(gain); gain.connect(master);
        src.start();
    }

    function startMusic() {
        if (musicTimer) return;
        musicTimer = setInterval(() => {
            if (muted || !ctx || ctx.state !== "running") return;
            const m = melody[step % melody.length];
            if (m > 0) tone(m, 0.20, "sine", 0.085);
            if (step % 2 === 0) {
                const b = bass[(step / 2) % bass.length];
                tone(b, 0.26, "triangle", 0.11);
            }
            step++;
        }, 190);
    }

    function play(sfx) {
        if (muted || !ctx) return;
        switch (sfx) {
            case "jump":     tone(290, 0.14, "sine", 0.20, 520); break;
            case "dash":     noiseBurst(0.14, 0.20, 2400); tone(420, 0.12, "triangle", 0.12, 180); break;
            case "pulse":    tone(660, 0.12, "triangle", 0.16, 420); break;
            case "salt":     noiseBurst(0.08, 0.14, 3400); tone(520, 0.08, "sine", 0.10, 320); break;
            case "parry":    tone(980, 0.26, "sine", 0.28, 1480); tone(1470, 0.18, "triangle", 0.14); break;
            case "grapple":  tone(380, 0.16, "sawtooth", 0.09, 760); break;
            case "bell":     tone(784, 0.55, "sine", 0.26); tone(1568, 0.35, "sine", 0.12); break;
            case "carve":    noiseBurst(0.18, 0.22, 900); tone(220, 0.15, "triangle", 0.16, 110); break;
            case "shatter":  noiseBurst(0.28, 0.26, 4200); tone(1680, 0.22, "sine", 0.12, 920); break;
            case "trap":     tone(523.25, 0.14, "square", 0.09, 659.25); break;
            case "musicbox": [587.33, 783.99, 880.0, 1174.66].forEach((f, i) => setTimeout(() => tone(f, 0.28, "sine", 0.14), i * 85)); break;
            case "seal":     [440, 554.37, 659.25, 880].forEach((f, i) => setTimeout(() => tone(f, 0.42, "triangle", 0.18), i * 45)); break;
            case "reveal":   tone(520, 0.25, "sine", 0.18, 1040); break;
            case "melt":     noiseBurst(0.22, 0.14, 1500); break;
            case "clue":     [659.25, 880, 1174.66].forEach((f, i) => setTimeout(() => tone(f, 0.22, "sine", 0.18), i * 70)); break;
            case "revive":   [523.25, 659.25, 783.99, 1046.5].forEach((f, i) => setTimeout(() => tone(f, 0.24, "sine", 0.18), i * 60)); break;
            case "hit":      tone(220, 0.10, "square", 0.10, 140); break;
            case "big_hit":  noiseBurst(0.20, 0.22, 700); tone(180, 0.28, "sawtooth", 0.16, 75); break;
            case "shield":   tone(340, 0.12, "triangle", 0.14, 240); break;
            case "hurt":     tone(200, 0.22, "sawtooth", 0.14, 90); break;
            case "victory":  [587.33, 698.46, 880, 1174.66].forEach((f, i) => setTimeout(() => tone(f, 0.48, "sine", 0.22), i * 110)); break;
        }
    }

    function setMuted(m) {
        muted = !!m;
        if (master) master.gain.value = muted ? 0 : 0.32;
        return muted;
    }

    return { unlock: ensureCtx, play, setMuted, isMuted: () => muted };
})();
