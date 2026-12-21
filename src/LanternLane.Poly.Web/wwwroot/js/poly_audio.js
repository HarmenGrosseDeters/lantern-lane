// Procedural Web Audio API synthesizer for Lantern Lane Variant 2 (no external audio files).
// Cozy-spooky D-minor celesta / music-box ostinato that adapts per Act & Phase 2,
// plus synthesized foley for every geometry event (carve, shatter, blob union/split, mirror beam, salt seal).
window.LanternPolyAudio = (() => {
    let ctx = null;
    let master = null;
    let muted = false;
    let musicTimer = null;
    let step = 0;
    let currentAct = 0;
    let currentPhase = 1;

    // D minor / Dorian cozy-spooky celesta melodies per Act (MIDI notes)
    const motifs = [
        [62, 65, 69, 72, 70, 69, 65, 64, 62, 67, 69, 74, 72, 69, 65, 64], // Act I: Dustwick music box
        [57, 60, 64, 67, 65, 64, 60, 59, 57, 62, 65, 69, 67, 64, 60, 59], // Act II: Hushmire misty waltz
        [62, 69, 74, 76, 77, 74, 72, 69, 65, 69, 72, 74, 70, 69, 65, 64]  // Act III: Frostbell belfry chime
    ];
    const bassLine = [38, 38, 41, 41, 34, 34, 36, 36];

    function midiToHz(m) { return 440 * Math.pow(2, (m - 69) / 12); }

    function ensure() {
        if (muted) return false;
        if (!ctx) {
            const AC = window.AudioContext || window.webkitAudioContext;
            if (!AC) return false;
            ctx = new AC();
            master = ctx.createGain();
            master.gain.value = 0.28;
            master.connect(ctx.destination);
        }
        if (ctx.state === "suspended") ctx.resume().catch(() => {});
        return true;
    }

    function playBell(freq, dur, vol, type = "sine", delay = 0) {
        if (!ensure()) return;
        const now = ctx.currentTime + delay;
        const o = ctx.createOscillator();
        const g = ctx.createGain();
        o.type = type;
        o.frequency.setValueAtTime(freq, now);
        g.gain.setValueAtTime(0.0001, now);
        g.gain.exponentialRampToValueAtTime(vol, now + 0.012);
        g.gain.exponentialRampToValueAtTime(0.0001, now + dur);
        o.connect(g); g.connect(master);
        o.start(now); o.stop(now + dur + 0.02);
    }

    function playNoise(dur, vol, freqStart, freqEnd) {
        if (!ensure()) return;
        const now = ctx.currentTime;
        const len = Math.max(1, Math.floor(ctx.sampleRate * dur));
        const buf = ctx.createBuffer(1, len, ctx.sampleRate);
        const data = buf.getChannelData(0);
        for (let i = 0; i < len; i++) data[i] = Math.random() * 2 - 1;
        const src = ctx.createBufferSource();
        src.buffer = buf;
        const filter = ctx.createBiquadFilter();
        filter.type = "bandpass";
        filter.frequency.setValueAtTime(freqStart, now);
        filter.frequency.exponentialRampToValueAtTime(freqEnd, now + dur);
        filter.Q.value = 1.6;
        const g = ctx.createGain();
        g.gain.setValueAtTime(vol, now);
        g.gain.exponentialRampToValueAtTime(0.0001, now + dur);
        src.connect(filter); filter.connect(g); g.connect(master);
        src.start(now); src.stop(now + dur + 0.02);
    }

    function startMusic() {
        if (musicTimer) return;
        musicTimer = setInterval(() => {
            if (muted || !ctx || ctx.state !== "running") return;
            const motif = motifs[currentAct % motifs.length];
            const n = motif[step % motif.length];
            const vol = currentPhase === 2 ? 0.10 : 0.075;
            playBell(midiToHz(n), 0.72, vol, "triangle");
            playBell(midiToHz(n + 12), 0.42, vol * 0.35, "sine");
            if (step % 4 === 0) {
                const b = bassLine[Math.floor(step / 4) % bassLine.length];
                playBell(midiToHz(b), 1.35, 0.07, "sine");
            }
            if (currentPhase === 2 && step % 2 === 1) {
                playBell(midiToHz(n - 5), 0.25, 0.04, "sine", 0.12);
            }
            step++;
        }, 380);
    }

    function setMood(act, phase) {
        currentAct = act | 0;
        currentPhase = phase | 0;
    }

    function unlock() {
        if (ensure()) startMusic();
    }

    function toggleMute() {
        muted = !muted;
        if (master) master.gain.value = muted ? 0.0 : 0.28;
        if (!muted) unlock();
        return muted;
    }

    function playSfx(kind, param = 0) {
        if (muted || !ensure()) return;
        startMusic();
        switch (kind) {
            case "carve":
                playNoise(0.22, 0.24, 920, 260);
                playBell(180 + param * 110, 0.18, 0.11, "sine");
                break;
            case "shatter": {
                const n = Math.min(9, Math.max(4, Math.round((param || 16) / 3)));
                playNoise(0.18, 0.20, 3200, 900);
                for (let i = 0; i < n; i++)
                    playBell(1200 + Math.random() * 2400, 0.28 + Math.random() * 0.18, 0.055, "triangle", i * 0.022);
                break;
            }
            case "blob_merge":
                playBell(220, 0.24, 0.14, "sine");
                playBell(310, 0.26, 0.12, "sine", 0.06);
                break;
            case "blob_split":
                playBell(420, 0.16, 0.12, "sine");
                playBell(290, 0.16, 0.12, "sine", 0.04);
                break;
            case "seal_hit":
                [587.33, 698.46, 880.0, 1046.5, 1318.5].forEach((f, i) => playBell(f, 0.65, 0.09, "triangle", i * 0.045));
                break;
            case "seal_miss":
                playBell(440, 0.22, 0.06, "sine");
                break;
            case "beam_hit":
                playBell(660, 0.16, 0.06, "sine");
                playBell(990, 0.16, 0.05, "triangle", 0.02);
                break;
            case "jump":
                playBell(param > 0.5 ? 490 : 340, 0.14, 0.08, "sine");
                break;
            case "dash":
                playNoise(0.16, 0.18, 1600, 420);
                break;
            case "pulse":
                playBell(640, 0.12, 0.08, "triangle");
                break;
            case "pulse_hit":
                playBell(520, 0.14, 0.09, "triangle");
                break;
            case "hurt":
                playBell(150, 0.28, 0.14, "sawtooth");
                break;
            case "phase2":
                playBell(196, 1.2, 0.18, "sawtooth");
                playBell(293.66, 1.1, 0.12, "triangle", 0.05);
                break;
            case "victory":
                [587.33, 739.99, 880.0, 1174.66, 1479.98].forEach((f, i) => playBell(f, 0.95, 0.12, "triangle", i * 0.08));
                break;
        }
    }

    return { unlock, toggleMute, isMuted: () => muted, setMood, playSfx };
})();
