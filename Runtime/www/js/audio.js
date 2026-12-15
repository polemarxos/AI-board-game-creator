/* Board Game Studio — procedural music and sound effects (Web Audio, no files).
   Styles: calm, medieval, war, pirate, mystery, jazz, tango, epic. */
(function (G) {
  'use strict';
  const STY = {
    calm:     { bpm: 72,  root: 62, scale: [0, 2, 4, 7, 9],         prog: [0, 5, 3, 4], lead: 'triangle', pad: 'sine',     drums: 0, swing: 0 },
    medieval: { bpm: 96,  root: 62, scale: [0, 2, 3, 5, 7, 9, 10],  prog: [0, 6, 5, 6], lead: 'square',   pad: 'triangle', drums: 1, swing: 0, drone: 1 },
    war:      { bpm: 108, root: 50, scale: [0, 2, 3, 5, 7, 8, 10],  prog: [0, 5, 6, 4], lead: 'sawtooth', pad: 'sawtooth', drums: 2, swing: 0 },
    pirate:   { bpm: 120, root: 57, scale: [0, 2, 3, 5, 7, 8, 10],  prog: [0, 6, 3, 4], lead: 'square',   pad: 'triangle', drums: 1, swing: 0.12, six8: 1 },
    mystery:  { bpm: 64,  root: 57, scale: [0, 1, 4, 5, 7, 8, 11],  prog: [0, 1, 0, 5], lead: 'sine',     pad: 'sine',     drums: 0, swing: 0, drone: 1 },
    jazz:     { bpm: 92,  root: 53, scale: [0, 2, 4, 5, 7, 9, 10],  prog: [1, 4, 0, 5], lead: 'triangle', pad: 'sine',     drums: 3, swing: 0.33, seventh: 1 },
    tango:    { bpm: 92,  root: 57, scale: [0, 2, 3, 5, 7, 8, 11],  prog: [0, 3, 4, 0], lead: 'sawtooth', pad: 'triangle', drums: 4, swing: 0 },
    epic:     { bpm: 84,  root: 50, scale: [0, 2, 3, 5, 7, 8, 10],  prog: [0, 5, 2, 6], lead: 'sawtooth', pad: 'sawtooth', drums: 2, swing: 0 }
  };
  const A = {
    ctx: null, master: null, mus: null, sfx: null, on: true, musicVol: 0.5, sfxVol: 0.8, style: 'calm', timer: null, bar: 0, duck: 1,
    init() {
      if (A.ctx) return;
      try {
        A.ctx = new (G.AudioContext || G.webkitAudioContext)();
        A.master = A.ctx.createGain(); A.master.connect(A.ctx.destination);
        A.mus = A.ctx.createGain(); A.mus.connect(A.master);
        A.sfx = A.ctx.createGain(); A.sfx.connect(A.master);
        // simple reverb
        const len = A.ctx.sampleRate * 2, buf = A.ctx.createBuffer(2, len, A.ctx.sampleRate);
        for (let c = 0; c < 2; c++) { const d = buf.getChannelData(c); for (let i = 0; i < len; i++) d[i] = (Math.random() * 2 - 1) * Math.pow(1 - i / len, 3); }
        A.rev = A.ctx.createConvolver(); A.rev.buffer = buf; const rg = A.ctx.createGain(); rg.gain.value = 0.25; A.rev.connect(rg); rg.connect(A.mus);
        A.apply();
      } catch (e) { A.ctx = null; }
    },
    load() { try { const s = JSON.parse(localStorage.getItem('bgs_audio') || '{}'); if (s.m != null) A.musicVol = s.m; if (s.s != null) A.sfxVol = s.s; } catch (e) { } },
    save() { try { localStorage.setItem('bgs_audio', JSON.stringify({ m: A.musicVol, s: A.sfxVol })); } catch (e) { } },
    apply() { if (!A.ctx) return; A.mus.gain.value = A.musicVol * 0.35 * A.duck; A.sfx.gain.value = A.sfxVol; },
    setDuck(d) { A.duck = d ? 0.35 : 1; A.apply(); },
    resume() { A.init(); if (A.ctx && A.ctx.state === 'suspended') A.ctx.resume(); },
    note(t, midi, dur, type, vol, dest, attack) {
      const c = A.ctx, o = c.createOscillator(), g = c.createGain();
      o.type = type; o.frequency.value = 440 * Math.pow(2, (midi - 69) / 12);
      g.gain.setValueAtTime(0, t); g.gain.linearRampToValueAtTime(vol, t + (attack || 0.02)); g.gain.exponentialRampToValueAtTime(0.0008, t + dur);
      o.connect(g); g.connect(dest || A.mus); if (A.rev && dest !== A.sfx) g.connect(A.rev);
      o.start(t); o.stop(t + dur + 0.05);
    },
    noise(t, dur, vol, hp, dest) {
      const c = A.ctx, n = c.sampleRate * dur, b = c.createBuffer(1, n, c.sampleRate), d = b.getChannelData(0);
      for (let i = 0; i < n; i++) d[i] = (Math.random() * 2 - 1) * (1 - i / n);
      const s = c.createBufferSource(); s.buffer = b; const f = c.createBiquadFilter(); f.type = 'highpass'; f.frequency.value = hp || 1000;
      const g = c.createGain(); g.gain.value = vol; s.connect(f); f.connect(g); g.connect(dest || A.mus); s.start(t);
    },
    kick(t, vol) { const c = A.ctx, o = c.createOscillator(), g = c.createGain(); o.frequency.setValueAtTime(140, t); o.frequency.exponentialRampToValueAtTime(40, t + 0.15); g.gain.setValueAtTime(vol, t); g.gain.exponentialRampToValueAtTime(0.001, t + 0.3); o.connect(g); g.connect(A.mus); o.start(t); o.stop(t + 0.35); },
    music(style) {
      A.init(); if (!A.ctx) return;
      if (style) A.style = STY[style] ? style : 'calm';
      if (A.timer) return;
      A.bar = 0; A.nextT = A.ctx.currentTime + 0.1;
      A.timer = setInterval(A.tick, 200);
    },
    stopMusic() { if (A.timer) { clearInterval(A.timer); A.timer = null; } },
    tick() {
      if (!A.ctx || A.musicVol <= 0) return;
      while (A.nextT < A.ctx.currentTime + 0.6) { A.playBar(A.nextT); const s = STY[A.style]; A.nextT += (60 / s.bpm) * 4; A.bar++; }
    },
    playBar(t) {
      const s = STY[A.style], beat = 60 / s.bpm, sc = s.scale, deg = s.prog[A.bar % s.prog.length];
      const pitch = (d, oct) => s.root + 12 * (oct || 0) + sc[((d % sc.length) + sc.length) % sc.length] + 12 * Math.floor(d / sc.length);
      // pad chord
      const chord = [deg, deg + 2, deg + 4].concat(s.seventh ? [deg + 6] : []);
      chord.forEach(d => A.note(t, pitch(d, -1), beat * 4.2, s.pad, 0.05, A.mus, beat));
      if (s.drone) A.note(t, s.root - 24, beat * 4.2, 'sawtooth', 0.025, A.mus, 0.4);
      // bass
      const bassPat = s.six8 ? [0, 1.5, 2, 3.5] : s.drums === 4 ? [0, 1.5, 2] : [0, 2];
      bassPat.forEach((b, i) => A.note(t + b * beat, pitch(deg, -2) + (i === 1 && s.drums === 3 ? 7 : 0), beat * 0.9, 'triangle', 0.12));
      // melody (seeded per bar so it repeats every 8 bars)
      let r = (A.bar % 8) * 9301 + 49297;
      const rnd = () => { r = (r * 9301 + 49297) % 233280; return r / 233280; };
      let d = deg + 4 + Math.floor(rnd() * 3);
      const steps = s.six8 ? [0, 0.75, 1.5, 2, 2.75, 3.5] : [0, 1, 1.5, 2, 3, 3.5];
      for (const b of steps) {
        if (rnd() < 0.3) continue;
        d += Math.floor(rnd() * 5) - 2;
        const sw = (b % 1 === 0.5 ? s.swing * beat : 0);
        A.note(t + b * beat + sw, pitch(d, 1), beat * (rnd() < 0.3 ? 1.4 : 0.7), s.lead, s.lead === 'sawtooth' || s.lead === 'square' ? 0.03 : 0.07);
      }
      // drums
      if (s.drums) {
        for (let b = 0; b < 4; b++) {
          if (s.drums === 2) { A.kick(t + b * beat, b % 2 ? 0.25 : 0.45); A.noise(t + b * beat + beat / 2, 0.08, 0.05, 3000); if (b === 3) for (let k = 0; k < 4; k++) A.noise(t + b * beat + k * beat / 4, 0.06, 0.06, 1500); }
          else if (s.drums === 3) { A.noise(t + b * beat, 0.12, 0.03, 6000); A.noise(t + b * beat + beat * (0.5 + s.swing / 2), 0.05, 0.02, 6000); }
          else if (s.drums === 4) { if (b === 0 || b === 2) A.kick(t + b * beat, 0.3); if (b === 1 || b === 3) A.noise(t + b * beat, 0.1, 0.04, 2500); }
          else { if (b % 2 === 0) A.kick(t + b * beat, 0.2); A.noise(t + b * beat + beat / 2, 0.05, 0.03, 4000); }
        }
      }
    },
    play(name) {
      A.init(); if (!A.ctx || A.sfxVol <= 0) return;
      const t = A.ctx.currentTime + 0.01, X = A.sfx;
      switch (name) {
        case 'card': A.noise(t, 0.08, 0.35, 2500, X); break;
        case 'shuffle': for (let i = 0; i < 8; i++) A.noise(t + i * 0.04, 0.05, 0.2, 3000, X); break;
        case 'dice': for (let i = 0; i < 6; i++) A.noise(t + i * 0.07 + Math.random() * 0.03, 0.03, 0.4, 1500, X); break;
        case 'turn': A.note(t, 79, 0.6, 'sine', 0.25, X); A.note(t + 0.12, 84, 0.8, 'sine', 0.2, X); break;
        case 'reveal': [72, 76, 79].forEach((m, i) => A.note(t + i * 0.06, m, 0.5, 'triangle', 0.15, X)); break;
        case 'good': [72, 76, 79, 84].forEach((m, i) => A.note(t + i * 0.08, m, 0.6, 'triangle', 0.18, X)); break;
        case 'bad': [67, 63, 60].forEach((m, i) => A.note(t + i * 0.15, m, 0.5, 'sawtooth', 0.08, X)); break;
        case 'out': A.note(t, 48, 1.2, 'sawtooth', 0.15, X); A.noise(t, 0.4, 0.2, 200, X); break;
        case 'win': [60, 64, 67, 72, 67, 72, 76].forEach((m, i) => A.note(t + i * 0.13, m, 0.9, 'square', 0.08, X)); break;
        case 'lose': [67, 66, 65, 64].forEach((m, i) => A.note(t + i * 0.3, m - 12, 0.5, 'sawtooth', 0.08, X)); break;
        case 'click': A.note(t, 90, 0.05, 'square', 0.05, X); break;
        case 'join': A.note(t, 76, 0.3, 'sine', 0.2, X); A.note(t + 0.1, 83, 0.4, 'sine', 0.2, X); break;
        case 'coin': A.note(t, 88, 0.15, 'square', 0.06, X); A.note(t + 0.07, 93, 0.4, 'square', 0.06, X); break;
        default: A.note(t, 80, 0.2, 'sine', 0.15, X);
      }
    }
  };
  A.load();
  G.Audio2 = A;
})(window);
