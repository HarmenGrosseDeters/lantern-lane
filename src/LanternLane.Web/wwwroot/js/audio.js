// Procedural cozy-spooky Web Audio engine for Lantern Lane (ages 10-12).
// Features a procedurally generated stereo manor-hall convolution reverb, a 3-section (A-B-C)
// D-minor celesta/felt-piano/cello score, adaptive cold/EMF/chase/music-box layers,
// a D-major victory cadence, ambient night wind + distant creaks, footsteps, heartbeat, and layered SFX.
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
    let victoryPlayed = false;

    let lastEmfBeep = 0;
    let lastStepMs = 0;
    let lastHeartbeatMs = 0;
    let lastMusicTickMs = 0;
    let lastCreakMs = 0;
    let lastGlassMs = 0;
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
        cold: false,
        emf: 0
    };

    // 3-section chord progression (12 bars, 4 steps/bar = 48 steps -> loop over 96 with variations):
    // A (Lantern Hall): Dm -> Bb -> Gm -> A7
    // B (Moonlit Library): F -> C -> Dm -> Am
    // C (Whispering Attic): Gm -> Dm -> Bb -> A7
    const CHORDS = [
        // Section A
        { root: 146.83, notes: [220.00, 293.66, 349.23, 440.00] }, // Dm
        { root: 116.54, notes: [233.08, 293.66, 349.23, 466.16] }, // Bb
        { root: 98.00,  notes: [196.00, 233.08, 293.66, 392.00] }, // Gm
        { root: 110.00, notes: [220.00, 277.18, 329.63, 392.00] }, // A7
        // Section B
        { root: 174.61, notes: [261.63, 349.23, 440.00, 523.25] }, // F
        { root: 130.81, notes: [261.63, 329.63, 392.00, 523.25] }, // C
        { root: 146.83, notes: [220.00, 293.66, 349.23, 440.00] }, // Dm
        { root: 110.00, notes: [220.00, 261.63, 329.63, 440.00] }, // Am
        // Section C
        { root: 98.00,  notes: [196.00, 233.08, 293.66, 392.00] }, // Gm
        { root: 146.83, notes: [220.00, 293.66, 349.23, 440.00] }, // Dm
        { root: 116.54, notes: [233.08, 293.66, 349.23, 466.16] }, // Bb
        { root: 110.00, notes: [220.00, 277.18, 329.63, 440.00] }  // A7
    ];

    // Expressive celesta melody across 48 eighth-ish steps (0 = rest for breathing room!)
    const MELODY = [
        // A: Lantern Hall
        440.00, 0, 523.25, 440.00,   466.16, 0, 392.00, 0,
        392.00, 440.00, 466.16, 0,   523.25, 0, 440.00, 0,
        // B: Moonlit Library
        523.25, 0, 659.25, 587.33,   523.25, 0, 392.00, 0,
        440.00, 523.25, 587.33, 0,   523.25, 440.00, 392.00, 0,
        // C: Whispering Attic
        466.16, 0, 587.33, 466.16,   523.25, 0, 440.00, 0,
        392.00, 466.16, 587.33, 659.25, 523.25, 0, 440.00, 0
    ];

    const COUNTER_CELLO = [
        146.83, 174.61, 196.00, 164.81,
        174.61, 196.00, 146.83, 130.81,
        196.00, 146.83, 116.54, 110.00
    ];

    const CHASE_ARP = [293.66, 311.13, 440.00, 349.23, 293.66, 466.16, 440.00, 329.63];
    const BOX_MELODY = [587.33, 698.46, 880.00, 1046.50, 932.33, 880.00, 698.46, 659.25];

    function createNoiseBuffer(ac) {
        const len = ac.sampleRate * 2;
        const buf = ac.createBuffer(1, len, ac.sampleRate);
        const data = buf.getChannelData(0);
        let last = 0;
        for (let i = 0; i < len; i++) {
            const w = Math.random() * 2 - 1;
            last = (last + 0.04 * w) / 1.04;
            data[i] = last * 2.8;
        }
        return buf;
    }

    // Lush 1.9 s stereo manor-hall impulse response (warm decaying diffuse reflections)
    function createReverbImpulse(ac) {
        const duration = 1.9;
        const len = Math.floor(ac.sampleRate * duration);
        const buf = ac.createBuffer(2, len, ac.sampleRate);
        for (let ch = 0; ch < 2; ch++) {
            const data = buf.getChannelData(ch);
            let lp = 0;
            for (let i = 0; i < len; i++) {
                const t = i / len;
                const env = Math.pow(1 - t, 2.7) * (1 - Math.exp(-i / (ac.sampleRate * 0.015)));
                const white = Math.random() * 2 - 1;
                lp += 0.28 * (white - lp); // warm wooden hall damping
                data[i] = lp * env * 0.9;
            }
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
            musicGain.gain.value = musicMuted ? 0 : 0.26;
            musicGain.connect(masterGain);

            sfxGain = ctx.createGain();
            sfxGain.gain.value = sfxMuted ? 0 : 0.90;
            sfxGain.connect(masterGain);

            // Stereo manor-hall convolution reverb fed softly by melodic voices
            reverbIn = ctx.createGain();
            reverbIn.gain.value = 0.42;
            const convolver = ctx.createConvolver();
            convolver.buffer = createReverbImpulse(ctx);
            const revOut = ctx.createGain();
            revOut.gain.value = 0.45;
            reverbIn.connect(convolver);
            convolver.connect(revOut);
            revOut.connect(musicGain);

            noiseBuffer = createNoiseBuffer(ctx);
            startWindBed();
        }
        if (ctx.state === "suspended") ctx.resume().catch(() => {});
        if (!startedMusic && ctx) {
            startedMusic = true;
            lastMusicTickMs = performance.now();
            lastCreakMs = performance.now() + 7000;
            lastGlassMs = performance.now() + 500;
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

        const lfo = ctx.createOscillator();
        const lfoGain = ctx.createGain();
        lfo.frequency.value = 0.085;
        lfoGain.gain.value = 115;
        lfo.connect(lfoGain);
        lfoGain.connect(filter.frequency);
        lfo.start();

        windGain = ctx.createGain();
        windGain.gain.value = 0.024;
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

    function playCelesta(freq, gainVal, dur = 0.85, delay = 0) {
        const jitter = (Math.random() - 0.5) * 0.008;
        tone(freq, freq, dur, "sine", gainVal, delay + Math.max(0, jitter), musicGain, true);
        tone(freq * 2, freq * 2.002, dur * 0.42, "triangle", gainVal * 0.20, delay, musicGain, true);
        tone(freq * 3, freq * 3.004, dur * 0.22, "sine", gainVal * 0.07, delay, musicGain, true);
    }

    function playFeltPiano(freq, gainVal, dur = 1.1, delay = 0) {
        const c = ensureContext();
        if (!c) return;
        const t0 = c.currentTime + delay;
        const lp = c.createBiquadFilter();
        lp.type = "lowpass";
        lp.frequency.setValueAtTime(1450, t0);
        lp.frequency.exponentialRampToValueAtTime(340, t0 + dur);
        const g = c.createGain();
        g.gain.setValueAtTime(0.0001, t0);
        g.gain.linearRampToValueAtTime(gainVal, t0 + 0.018);
        g.gain.exponentialRampToValueAtTime(0.0001, t0 + dur);

        const o1 = c.createOscillator();
        o1.type = "triangle"; o1.frequency.setValueAtTime(freq, t0);
        const o2 = c.createOscillator();
        o2.type = "sine"; o2.frequency.setValueAtTime(freq * 1.0018, t0);
        o1.connect(lp); o2.connect(lp);
        lp.connect(g);
        g.connect(musicGain);
        if (reverbIn) g.connect(reverbIn);
        o1.start(t0); o2.start(t0);
        o1.stop(t0 + dur + 0.05); o2.stop(t0 + dur + 0.05);
    }

    function playCello(freq, gainVal, dur = 1.85, delay = 0) {
        const c = ensureContext();
        if (!c) return;
        const t0 = c.currentTime + delay;
        const lp = c.createBiquadFilter();
        lp.type = "lowpass";
        lp.frequency.setValueAtTime(520, t0);
        const g = c.createGain();
        g.gain.setValueAtTime(0.0001, t0);
        g.gain.linearRampToValueAtTime(gainVal, t0 + 0.14);
        g.gain.exponentialRampToValueAtTime(0.0001, t0 + dur);
        const o = c.createOscillator();
        o.type = "sawtooth"; o.frequency.setValueAtTime(freq, t0);
        const vib = c.createOscillator();
        const vibG = c.createGain();
        vib.frequency.value = 4.6; vibG.gain.value = 1.4;
        vib.connect(vibG); vibG.connect(o.frequency);
        o.connect(lp); lp.connect(g);
        g.connect(musicGain);
        if (reverbIn) g.connect(reverbIn);
        o.start(t0); vib.start(t0);
        o.stop(t0 + dur + 0.05); vib.stop(t0 + dur + 0.05);
    }

    function playPizzicato(freq, gainVal, delay = 0) {
        tone(freq * 1.01, freq * 0.99, 0.16, "triangle", gainVal, delay, musicGain, true);
    }

    function playVictoryCadence() {
        // Warm resolved D-major celesta & felt-piano cadence
        [293.66, 369.99, 440.00, 587.33, 739.99, 880.00].forEach((f, i) => {
            playFeltPiano(f * 0.5, 0.11, 2.2, i * 0.09);
            playCelesta(f, 0.16, 1.45, i * 0.10 + 0.04);
        });
    }

    function tickMusic(now) {
        if (!ctx || ctx.state !== "running" || muted) return;

        if (state.runStatus === "Caught") {
            if (!victoryPlayed) {
                victoryPlayed = true;
                playVictoryCadence();
            }
            return;
        }
        victoryPlayed = false;

        const tense = state.ghostState === "Spotted" || state.scare > 0.35;
        const stepMs = tense ? 225 : 430;
        if (now - lastMusicTickMs >= stepMs) {
            lastMusicTickMs = now;
            const bar = Math.floor((musicStep % 48) / 4);
            const beat = musicStep % 4;
            const chord = CHORDS[bar];

            if (state.musicBoxActive) {
                const f = BOX_MELODY[musicStep % BOX_MELODY.length];
                playCelesta(f, 0.24, 0.62);
                if (beat === 0) playCelesta(chord.notes[0] * 2, 0.11, 0.9);
            } else if (tense) {
                const f = CHASE_ARP[musicStep % CHASE_ARP.length];
                playPizzicato(f, beat === 0 ? 0.20 : 0.13);
                if (beat % 2 === 0) {
                    const root = bar % 2 === 0 ? 73.42 : 77.78; // D2 <-> Eb2 Phrygian pulse
                    tone(root, root * 0.97, 0.22, "sawtooth", 0.075, 0, musicGain, false);
                }
                if (beat === 0) playFeltPiano(chord.notes[2], 0.09, 0.45);
            } else {
                // Warm felt-piano broken arpeggio bed
                playFeltPiano(chord.notes[beat % chord.notes.length], beat === 0 ? 0.11 : 0.07, 1.15);

                // Expressive bowed cello bass on downbeats (counter-melody in Section C)
                if (beat === 0) {
                    const cFreq = bar >= 8 ? COUNTER_CELLO[bar] : chord.root;
                    playCello(cFreq, bar >= 8 ? 0.075 : 0.06, 1.9);
                }

                // Celesta melody (with natural phrasing rests & octave sparkle on second pass)
                const mel = MELODY[musicStep % 48];
                if (mel > 0) {
                    const secondPass = musicStep >= 48;
                    playCelesta(secondPass && beat === 0 ? mel * 2 : mel, beat === 0 ? 0.17 : 0.11, 0.92);
                }

                // Subtle tension shimmer when EMF >= 3
                if (state.emf >= 3 && beat % 2 === 1) {
                    playCelesta(chord.notes[3] * 2, 0.045, 0.35);
                }

                // Soft grandfather-clock tick
                if (beat === 0 || beat === 2) {
                    noiseBurst(0.028, 1850, 3.2, 0.032, 0, musicGain, "bandpass");
                }
            }
            musicStep = (musicStep + 1) % 96;
        }

        // Airy glass-harmonica pad in freezing cold zones
        if (state.cold && !tense && now - lastGlassMs >= 2600) {
            lastGlassMs = now;
            tone(880.0, 882.0, 2.5, "sine", 0.028, 0, musicGain, true);
            tone(1318.5, 1316.0, 2.5, "sine", 0.022, 0.12, musicGain, true);
        }

        // Occasional distant floorboard creak
        if (now - lastCreakMs >= 11000 + Math.random() * 8000) {
            lastCreakMs = now;
            tone(185 + Math.random() * 55, 120 + Math.random() * 35, 0.42, "sawtooth", 0.014, 0, musicGain, true);
        }

        // Footsteps synced to movement speed
        if (state.moving) {
            const stepInt = state.running ? 210 : state.sneaking ? 490 : 340;
            if (now - lastStepMs >= stepInt) {
                lastStepMs = now;
                const vol = state.running ? 0.15 : state.sneaking ? 0.035 : 0.08;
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
            const target = state.cold ? 0.06 : (tense ? 0.044 : 0.022);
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
            if (musicGain && ctx) musicGain.gain.setTargetAtTime(musicMuted ? 0 : 0.26, ctx.currentTime, 0.04);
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
                cold: Math.min(p0?.tempC ?? 18, p1?.tempC ?? 18) <= 2.5,
                emf: Math.max(p0?.emf ?? 0, p1?.emf ?? 0)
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
                case "frost":
                    [1174.66, 1567.98, 2093.0].forEach((f, i) =>
                        tone(f, f * 0.99, 0.28, "sine", 0.08, i * 0.05, sfxGain, true));
                    noiseBurst(0.16, 4200, 2.2, 0.06, 0, sfxGain, "highpass");
                    break;
                case "hide":
                    noiseBurst(0.18, 950, 1.2, 0.12);
                    tone(240, 160, 0.11, "sine", 0.11, 0.05);
                    break;
                case "mirror":
                    tone(1046.5, 1318.5, 0.18, "sine", 0.10, 0, sfxGain, true);
                    tone(1568.0, 1568.0, 0.24, "sine", 0.06, 0.04, sfxGain, true);
                    break;
                case "mirror_lock":
                    [987.77, 1318.5, 1975.5].forEach((f, i) =>
                        tone(f, f * 1.02, 0.30, "triangle", 0.11, i * 0.04, sfxGain, true));
                    break;
                case "ping":
                    tone(783.99, 1046.5, 0.14, "sine", 0.09, 0, sfxGain, true);
                    tone(1174.66, 1174.66, 0.16, "sine", 0.05, 0.06, sfxGain, true);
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
                        playCelesta(f, 0.22, 0.55, i * 0.075));
                    break;
                case "uv":
                    tone(520, 760, 0.16, "sine", 0.09, 0, sfxGain, true);
                    tone(1040, 1320, 0.14, "sine", 0.045, 0.04, sfxGain, true);
                    break;
                case "puzzle":
                    [392.0, 493.88, 587.33, 783.99].forEach((f, i) =>
                        playFeltPiano(f, 0.16, 0.9, i * 0.065));
                    break;
                case "clue":
                    [440.0, 523.25, 659.25, 880.0].forEach((f, i) =>
                        playCelesta(f, 0.15, 0.72, i * 0.075));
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
                    playVictoryCadence();
                    break;
            }
        }
    };
})();
