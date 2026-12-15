/* Board Game Studio — voice chat. 8 kHz IMA-ADPCM, 100 ms frames, relayed through the host.
   Modes: off, ptt (push to talk), open (always on with a voice gate). */
(function (G) {
  'use strict';
  const STEP = [7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97, 107, 118, 130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371, 408, 449, 494, 544, 598, 658, 724, 796, 876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358, 5894, 6484, 7132, 7845, 8630, 9493, 10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767];
  const IDX = [-1, -1, -1, -1, 2, 4, 6, 8];
  function encode(pcm) { // Int16Array -> Uint8Array (4 header bytes + n/2)
    let pred = pcm[0], idx = 0; const out = new Uint8Array(4 + Math.ceil(pcm.length / 2));
    out[0] = pred & 255; out[1] = (pred >> 8) & 255; out[2] = idx; out[3] = 0;
    for (let i = 0; i < pcm.length; i++) {
      let step = STEP[idx], diff = pcm[i] - pred, code = 0;
      if (diff < 0) { code = 8; diff = -diff; }
      let vd = step >> 3;
      if (diff >= step) { code |= 4; diff -= step; vd += step; } step >>= 1;
      if (diff >= step) { code |= 2; diff -= step; vd += step; } step >>= 1;
      if (diff >= step) { code |= 1; vd += step; }
      pred += (code & 8) ? -vd : vd; pred = Math.max(-32768, Math.min(32767, pred));
      idx = Math.max(0, Math.min(88, idx + IDX[code & 7]));
      if (i & 1) out[4 + (i >> 1)] |= code << 4; else out[4 + (i >> 1)] = code;
    }
    return out;
  }
  function decode(b, n) {
    let pred = (b[0] | (b[1] << 8)) << 16 >> 16, idx = b[2]; const out = new Float32Array(n);
    for (let i = 0; i < n; i++) {
      const code = (b[4 + (i >> 1)] >> ((i & 1) * 4)) & 15; const step = STEP[idx];
      let vd = step >> 3; if (code & 4) vd += step; if (code & 2) vd += step >> 1; if (code & 1) vd += step >> 2;
      pred += (code & 8) ? -vd : vd; pred = Math.max(-32768, Math.min(32767, pred));
      idx = Math.max(0, Math.min(88, idx + IDX[code & 7]));
      out[i] = pred / 32768;
    }
    return out;
  }
  const b64 = u => { let s = ''; for (let i = 0; i < u.length; i++) s += String.fromCharCode(u[i]); return btoa(s); };
  const unb64 = s => { const b = atob(s), u = new Uint8Array(b.length); for (let i = 0; i < b.length; i++) u[i] = b.charCodeAt(i); return u; };

  const V = {
    mode: 'off', hear: true, vol: 1, talking: false, send: null, onSpeak: null, peers: {}, ctx: null, stream: null,
    load() { try { const s = JSON.parse(localStorage.getItem('bgs_voice') || '{}'); V.mode = s.mode || 'off'; V.hear = s.hear !== false; V.vol = s.vol == null ? 1 : s.vol; } catch (e) { } },
    saveSet() { try { localStorage.setItem('bgs_voice', JSON.stringify({ mode: V.mode, hear: V.hear, vol: V.vol })); } catch (e) { } },
    ensureCtx() { if (!V.ctx) { V.ctx = new (G.AudioContext || G.webkitAudioContext)(); V.out = V.ctx.createGain(); V.out.connect(V.ctx.destination); } if (V.ctx.state === 'suspended') V.ctx.resume(); V.out.gain.value = V.vol * 1.6; },
    async setMode(m) {
      V.mode = m; V.saveSet();
      if (m === 'off') { V.stopMic(); return; }
      await V.startMic();
    },
    async startMic() {
      if (V.stream) return true;
      try {
        if (G.AndroidBridge && G.AndroidBridge.voiceOn) G.AndroidBridge.voiceOn(true);
        V.ensureCtx();
        V.stream = await navigator.mediaDevices.getUserMedia({ audio: { echoCancellation: true, noiseSuppression: true, autoGainControl: true } });
        const src = V.ctx.createMediaStreamSource(V.stream);
        const proc = V.ctx.createScriptProcessor(4096, 1, 1);
        const ratio = V.ctx.sampleRate / 8000; let acc = [], pos = 0, hang = 0;
        proc.onaudioprocess = e => {
          const inp = e.inputBuffer.getChannelData(0);
          for (; pos < inp.length; pos += ratio) acc.push(inp[Math.floor(pos)]);
          pos -= inp.length;
          while (acc.length >= 800) {
            const fr = acc.splice(0, 800);
            let rms = 0; for (const x of fr) rms += x * x; rms = Math.sqrt(rms / fr.length);
            let on = V.mode === 'ptt' ? V.talking : V.mode === 'open' && !V.muted ? (rms > 0.012 ? (hang = 6, true) : hang-- > 0) : false;
            if (on && V.send) { const pcm = new Int16Array(800); for (let i = 0; i < 800; i++) pcm[i] = Math.max(-1, Math.min(1, fr[i] * 1.5)) * 32767; V.send(b64(encode(pcm))); }
            if (V.onSpeak) V.onSpeak(-1, on);
          }
          e.outputBuffer.getChannelData(0).fill(0);
        };
        src.connect(proc); const z = V.ctx.createGain(); z.gain.value = 0; proc.connect(z); z.connect(V.ctx.destination);
        V.proc = proc; V.src = src;
        return true;
      } catch (e) { V.stream = null; V.mode = 'off'; V.saveSet(); return false; }
    },
    stopMic() {
      if (V.stream) { V.stream.getTracks().forEach(t => t.stop()); V.stream = null; }
      if (V.proc) { try { V.proc.disconnect(); V.src.disconnect(); } catch (e) { } V.proc = null; }
      if (G.AndroidBridge && G.AndroidBridge.voiceOn) G.AndroidBridge.voiceOn(false);
    },
    receive(seat, d) {
      if (!V.hear) return;
      V.ensureCtx();
      const pcm = decode(unb64(d), 800);
      const buf = V.ctx.createBuffer(1, 800, 8000); buf.getChannelData(0).set(pcm);
      const P = V.peers[seat] || (V.peers[seat] = { t: 0 });
      const now = V.ctx.currentTime;
      if (P.t < now + 0.05) P.t = now + 0.15; // jitter buffer
      if (P.t > now + 0.8) P.t = now + 0.15;  // too far behind: drop the lag
      const s = V.ctx.createBufferSource(); s.buffer = buf; s.connect(V.out); s.start(P.t); P.t += 0.1;
      if (V.onSpeak) { V.onSpeak(seat, true); clearTimeout(P.tm); P.tm = setTimeout(() => V.onSpeak(seat, false), 400); }
    },
    encode, decode
  };
  V.load();
  G.Voice = V;
})(window);
