// Procedural cozy-spooky Web Audio engine for Lantern Lane (ages 10-12).
// Features a manor-hall delay reverb, D-minor celesta/music-box theme, adaptive scare/chase tension,
// ambient night wind + distant creaks, footsteps, heartbeat, EMF radar, and layered event SFX.
// Zero external audio files required; unlocks cleanly on first click/touch (including iPad Safari).
window.LanternAudio = (() => {
    let ctx = null;
    let masterGain = null;
    let musicGain = null;
    let sfxGain = null;
    let reverbIn = null;
    let noiseBuffer = null;
    let muted = false;
    let musicMuted = false;
    let sfxMuted = false;
    let startedMusic = false;

    let lastEmfBeep = 0;
    let lastStepMs = 0;
    let lastHeartbeatMs = 0;
    let lastMusicTickMs = 0;
    let lastCreakMs = 0;
    let musicStep = 0;
    let windGain = null;

    // Live game state fed by updateAmbience(frame)
    let state = {
        scare: 0,
        ghostState: "Patrol",
        runStatus: "Playing",
        musicBoxActive: false,
        moving: false,
        running: false,
        sneaking: false,
        cold: false
    };

    // Haunting-cozy D-minor manor motif (celesta/harp)
    const MELODY_NOTES = [
        293.66, 349.23, 440.00, 523.25, // D4 F4 A4 C5
        466.16, 440.00, 392.00, 329.63, // Bb4 A4 G4 E4
        293.66, 349.23, 440.00, 587.33, // D4 F4 A4 D5
        523.25, 466.16, 440.00, 392.00  // C5 Bb4 A4 G4
    ];
    const BASS_NOTES = [
        146.83, 146.83, 116.54, 116.54, // D3 Bb2
        130.81, 130.81, 110.00, 110.00  // C3 A2
    ];
    const CHASE_ARP = [293.66, 311.13, 440.00, 349.23, 293.66, 466.16, 440.00, 329.63]; // tense D minor + b2
    const BOX_MELODY = [587.33, 698.46, 880.00, 1046.50, 932.33, 880.00, 698.46, 659.25];

    function createNoiseBuffer(ac) {
        const len = ac.sampleRate * 2;
        const buf = ac.createBuffer(1, len, ac.sampleRate);
        const data = buf.getChannelData(0);
        let last = 0;
        for (let i = 0; i < len; i++) {
            const w = Math.random() * 2 - 1;
            last = (last + 0.04 * w) / 1.04; // soft pink/brownish noise
            data[i] = last * 2.8;
        }
        return buf;
    }

    function ensureContext() {
        if (muted) return null;
        if (!ctx) {
            const AC = window.AudioContext || window.webkitAudioContext;
            if (!AC) return null;
            ctx = new AC();

            masterGain = ctx.createGain();
            masterGain.gain.value = muted ? 0 : 0.85;
            masterGain.connect(ctx.destination);

            musicGain = ctx.createGain();
            musicGain.gain.value = musicMuted ? 0 : 0.24;
            musicGain.connect(masterGain);

            sfxGain = ctx.createGain();
            sfxGain.gain.value = sfxMuted ? 0 : 0.90;
            sfxGain.connect(masterGain);

            // Soft manor-hall feedback delay ("reverb")
            reverbIn = ctx.createGain();
            reverbIn.gain.value = 0.34;
            const delayL = ctx.createDelay(0.5);
            delayL.delayTime.value = 0.26;
            const lp = ctx.createBiquadFilter();
            lp.type = "lowpass";
            lp.frequency.value = 1800;
            const fb = ctx.createGain();
            fb.gain.value = 0.38;
            reverbIn.connect(delayL);
            delayL.connect(lp);
            lp.connect(fb);
            fb.connect(delayL);
            lp.connect(masterGain);

            noiseBuffer = createNoiseBuffer(ctx);
            startWindBed();
        }
        if (ctx.state === "suspended") ctx.resume().catch(() => {});
        if (!startedMusic && ctx) {
            startedMusic = true;
            lastMusicTickMs = performance.now();
            lastCreakMs = performance.now() + 6000;
        }
        return ctx;
    }

    function startWindBed() {
        if (!ctx || !noiseBuffer) return;
        const src = ctx.createBufferSource();
        src.buffer = noiseBuffer;
        src.loop = true;

        const filter = ctx.createBiquadFilter();
        filter.type = "bandpass";
        filter.frequency.value = 340;
        filter.Q.value = 1.4;

        // Gentle wind swell LFO
        const lfo = ctx.createOscillator();
        const lfoGain = ctx.createGain();
        lfo.frequency.value = 0.09;
        lfoGain.gain.value = 120;
        lfo.connect(lfoGain);
        lfoGain.connect(filter.frequency);
        lfo.start();

        windGain = ctx.createGain();
        windGain.gain.value = 0.025;
        src.connect(filter);
        filter.connect(windGain);
        windGain.connect(musicGain);
        src.start();
    }

    function tone(freqStart, freqEnd, duration, type, gainVal, delay = 0, bus = null, wet = false) {
        const c = ensureContext();
        if (!c) return;
        const t0 = c.currentTime + delay;
        const osc = c.createOscillator();
        const gain = c.createGain();
        osc.type = type;
        osc.frequency.setValueAtTime(Math.max(30, freqStart), t0);
        osc.frequency.exponentialRampToValueAtTime(Math.max(30, freqEnd), t0 + duration);
        gain.gain.setValueAtTime(0.0001, t0);
        gain.gain.linearRampToValueAtTime(gainVal, t0 + 0.012);
        gain.gain.exponentialRampToValueAtTime(0.0001, t0 + duration);
        osc.connect(gain);
        gain.connect(bus || sfxGain);
        if (wet && reverbIn) gain.connect(reverbIn);
        osc.start(t0);
        osc.stop(t0 + duration + 0.03);
    }

    function noiseBurst(duration, freq, q, gainVal, delay = 0, bus = null, type = "bandpass") {
        const c = ensureContext();
        if (!c || !noiseBuffer) return;
        const t0 = c.currentTime + delay;
        const src = c.createBufferSource();
        src.buffer = noiseBuffer;
        const filter = c.createBiquadFilter();
        filter.type = type;
        filter.frequency.setValueAtTime(freq, t0);
        filter.Q.value = q;
        const gain = c.createGain();
        gain.gain.setValueAtTime(0.0001, t0);
        gain.gain.linearRampToValueAtTime(gainVal, t0 + 0.01);
        gain.gain.exponentialRampToValueAtTime(0.0001, t0 + duration);
        src.connect(filter);
        filter.connect(gain);
        gain.connect(bus || sfxGain);
        src.start(t0, Math.random() * 0.8, duration + 0.02);
    }

    function playCelesta(freq, gainVal, dur = 0.65, delay = 0) {
        tone(freq, freq, dur, "sine", gainVal, delay, musicGain, true);
        tone(freq * 2, freq * 2.002, dur * 0.45, "triangle", gainVal * 0.22, delay, musicGain, true);
    }

    function tickMusic(now) {
        if (!ctx || ctx.state !== "running" || muted) return;
        if (state.runStatus === "Caught") return;

        const tense = state.ghostState === "Spotted" || state.scare > 0.35;
        const stepMs = tense ? 240 : 480;
        if (now - lastMusicTickMs >= stepMs) {
            lastMusicTickMs = now;
            if (state.musicBoxActive) {
                const f = BOX_MELODY[musicStep % BOX_MELODY.length];
                playCelesta(f, 0.26, 0.48);
                if (musicStep % 2 === 0) playCelesta(f * 0.5, 0.14, 0.6);
            } else if (tense) {
                const f = CHASE_ARP[musicStep % CHASE_ARP.length];
                tone(f, f * 0.995, 0.22, "triangle", 0.16, 0, musicGain, true);
                if (musicStep % 2 === 0) {
                    const b = BASS_NOTES[Math.floor(musicStep / 2) % BASS_NOTES.length];
                    tone(b * 0.5, b * 0.48, 0.26, "sawtooth", 0.08, 0, musicGain, false);
                }
            } else {
                const f = MELODY_NOTES[musicStep % MELODY_NOTES.length];
                playCelesta(f, musicStep % 4 === 0 ? 0.19 : 0.12, 0.72);
                if (musicStep % 4 === 0) {
                    const b = BASS_NOTES[Math.floor(musicStep / 4) % BASS_NOTES.length];
                    tone(b, b * 0.995, 1.4, "sine", 0.16, 0, musicGain, true);
                }
                // Subtle grandfather clock tick
                if (musicStep % 2 === 0) {
                    noiseBurst(0.03, 1900, 3.0, 0.04, 0, musicGain, "bandpass");
                }
            }
            musicStep = (musicStep + 1) % 64;
        }

        // Occasional distant floorboard creak
        if (now - lastCreakMs >= 10000 + Math.random() * 8000) {
            lastCreakMs = now;
            tone(190 + Math.random() * 60, 125 + Math.random() * 40, 0.38, "sawtooth", 0.018, 0, musicGain, true);
        }

        // Footsteps synced to movement speed
        if (state.moving) {
            const stepInt = state.running ? 210 : state.sneaking ? 490 : 340;
            if (now - lastStepMs >= stepInt) {
                lastStepMs = now;
                const vol = state.running ? 0.16 : state.sneaking ? 0.035 : 0.085;
                const pitch = (state.cold ? 1200 : 420) + Math.random() * 140;
                noiseBurst(0.065, pitch, 2.2, vol, 0, sfxGain, "bandpass");
            }
        }

        // Heartbeat pulse when scare meter rises
        if (state.scare > 0.32 || state.ghostState === "Spotted") {
            const hbInt = Math.max(380, 920 - state.scare * 500);
            if (now - lastHeartbeatMs >= hbInt) {
                lastHeartbeatMs = now;
                const v = Math.min(0.28, 0.09 + state.scare * 0.22);
                tone(68, 42, 0.12, "sine", v, 0, sfxGain, false);
                tone(58, 38, 0.11, "sine", v * 0.72, 0.15, sfxGain, false);
            }
        }

        if (windGain && ctx) {
            const target = state.cold ? 0.065 : (tense ? 0.048 : 0.025);
            windGain.gain.setTargetAtTime(target, ctx.currentTime, 0.35);
        }
    }

    return {
        unlock: () => ensureContext(),
        setMuted: (m) => {
            muted = !!m;
            if (masterGain && ctx) masterGain.gain.setTargetAtTime(muted ? 0 : 0.85, ctx.currentTime, 0.04);
        },
        setMusicMuted: (m) => {
            musicMuted = !!m;
            if (musicGain && ctx) musicGain.gain.setTargetAtTime(musicMuted ? 0 : 0.24, ctx.currentTime, 0.04);
        },
        setSfxMuted: (m) => {
            sfxMuted = !!m;
            if (sfxGain && ctx) sfxGain.gain.setTargetAtTime(sfxMuted ? 0 : 0.90, ctx.currentTime, 0.04);
        },
        updateAmbience: (frame) => {
            if (!frame) return;
            const p0 = frame.players?.[0], p1 = frame.players?.[1];
            const p0Move = !!(p0 && p0.noise && p0.noise.length >= 3);
            const p1Move = !!(p1 && p1.noise && p1.noise.length >= 3);
            const anyMove = p0Move || p1Move;
            state = {
                scare: frame.scareMeter || 0,
                ghostState: frame.ghost?.state || "Patrol",
                runStatus: frame.runStatus || "Playing",
                musicBoxActive: !!frame.musicBox?.active,
                moving: anyMove,
                running: !!(p0?.running || p1?.running),
                sneaking: !!(p0Move && p0?.sneaking && !p1Move),
                cold: Math.min(p0?.tempC ?? 18, p1?.tempC ?? 18) <= 2.5
            };
            tickMusic(performance.now());
        },
        tickEmf: (level) => {
            if (muted || sfxMuted || level < 2 || !ctx || ctx.state !== "running") return;
            const now = performance.now();
            const interval = level >= 5 ? 150 : level === 4 ? 250 : level === 3 ? 400 : 660;
            if (now - lastEmfBeep >= interval) {
                lastEmfBeep = now;
                const f = 500 + level * 150;
                tone(f, f * 1.04, 0.055, "sine", 0.03 + level * 0.008, 0, sfxGain, level >= 5);
                if (level >= 5) tone(f * 1.5, f * 1.48, 0.09, "triangle", 0.028, 0.02, sfxGain, true);
            }
        },
        playEvent: (kind) => {
            if (muted || sfxMuted) return;
            switch (kind) {
                case "door":
                    tone(145, 58, 0.16, "triangle", 0.24);
                    noiseBurst(0.11, 680, 1.8, 0.10, 0.02);
                    tone(360, 210, 0.18, "sawtooth", 0.03, 0.06, sfxGain, true);
                    break;
                case "hide":
                    noiseBurst(0.18, 950, 1.2, 0.12);
                    tone(240, 160, 0.11, "sine", 0.11, 0.05);
                    break;
                case "mirror":
                    tone(1046.5, 1318.5, 0.18, "sine", 0.10, 0, sfxGain, true);
                    tone(1568.0, 1568.0, 0.24, "sine", 0.06, 0.04, sfxGain, true);
                    break;
                case "crate":
                    noiseBurst(0.26, 260, 1.6, 0.22);
                    tone(96, 62, 0.24, "sawtooth", 0.07);
                    break;
                case "salt":
                    noiseBurst(0.14, 3400, 0.9, 0.11, 0, sfxGain, "highpass");
                    break;
                case "battery":
                    tone(440, 659.25, 0.11, "sine", 0.12);
                    tone(659.25, 987.77, 0.16, "triangle", 0.10, 0.08, sfxGain, true);
                    break;
                case "music":
                    [587.33, 698.46, 880.0, 1046.5, 932.33, 880.0].forEach((f, i) =>
                        playCelesta(f, 0.24, 0.45, i * 0.075));
                    break;
                case "uv":
                    tone(520, 760, 0.16, "sine", 0.09, 0, sfxGain, true);
                    tone(1040, 1320, 0.14, "sine", 0.045, 0.04, sfxGain, true);
                    break;
                case "puzzle":
                    [392.0, 493.88, 587.33, 783.99].forEach((f, i) =>
                        tone(f, f, 0.34, "triangle", 0.12, i * 0.065, sfxGain, true));
                    break;
                case "clue":
                    [440.0, 523.25, 659.25, 880.0].forEach((f, i) =>
                        tone(f, f * 1.004, 0.36, "sine", 0.13, i * 0.075, sfxGain, true));
                    break;
                case "trap":
                    tone(520, 340, 0.09, "triangle", 0.14);
                    tone(880, 1175, 0.18, "sine", 0.09, 0.04, sfxGain, true);
                    break;
                case "scare":
                    noiseBurst(0.32, 420, 1.0, 0.18);
                    tone(320, 130, 0.36, "sawtooth", 0.09, 0, sfxGain, true);
                    tone(240, 92, 0.40, "triangle", 0.14, 0.03, sfxGain, true);
                    break;
                case "caught":
                    [523.25, 659.25, 783.99, 1046.5, 1318.5].forEach((f, i) =>
                        tone(f, f * 1.006, 0.55, "sine", 0.14, i * 0.085, sfxGain, true));
                    [261.63, 329.63, 392.0].forEach((f) =>
                        tone(f, f, 0.72, "triangle", 0.08, 0.16, sfxGain, true));
                    break;
            }
        }
    };
})();
