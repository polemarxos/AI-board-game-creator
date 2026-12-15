/* Minimal MQTT 3.1.1 client over WebSocket (QoS 0, retained messages, last will). */
(function (G) {
  'use strict';
  const enc = new TextEncoder(), dec = new TextDecoder();
  function str(s) { const b = enc.encode(s); const o = new Uint8Array(b.length + 2); o[0] = b.length >> 8; o[1] = b.length & 255; o.set(b, 2); return o; }
  function cat(parts) { let n = 0; parts.forEach(p => n += p.length); const o = new Uint8Array(n); let k = 0; parts.forEach(p => { o.set(p, k); k += p.length; }); return o; }
  function packet(type, flags, body) {
    const len = []; let x = body.length;
    do { let b = x % 128; x = Math.floor(x / 128); if (x > 0) b |= 128; len.push(b); } while (x > 0);
    return cat([new Uint8Array([(type << 4) | flags].concat(len)), body]);
  }
  class Mqtt {
    constructor(url, opts) {
      this.url = url; this.o = opts || {}; this.subs = new Set(); this.buf = new Uint8Array(0); this.ok = false; this.closed = false; this.mid = 1;
      this.onmessage = null; this.onstate = null; this.backoff = 1000;
      this.connect();
    }
    connect() {
      if (this.closed) return;
      let ws;
      try { ws = new WebSocket(this.url, ['mqtt']); } catch (e) { this.retry(); return; }
      ws.binaryType = 'arraybuffer'; this.ws = ws; this.buf = new Uint8Array(0);
      const to = setTimeout(() => { try { ws.close(); } catch (e) { } }, 9000);
      ws.onopen = () => {
        const cid = this.o.clientId || ('bgs' + Math.random().toString(36).slice(2, 12));
        let flags = 0x02; const parts = [str('MQTT'), new Uint8Array([4]), null, new Uint8Array([0, 30]), str(cid)];
        if (this.o.will) { flags |= 0x04 | (this.o.will.retain ? 0x20 : 0); parts.push(str(this.o.will.topic)); const p = enc.encode(this.o.will.payload); parts.push(new Uint8Array([p.length >> 8, p.length & 255]), p); }
        parts[2] = new Uint8Array([flags]);
        ws.send(packet(1, 0, cat(parts)));
      };
      ws.onmessage = ev => { const d = new Uint8Array(ev.data); const b = new Uint8Array(this.buf.length + d.length); b.set(this.buf); b.set(d, this.buf.length); this.buf = b; this.parse(to); };
      ws.onclose = () => { clearTimeout(to); const was = this.ok; this.ok = false; clearInterval(this.ping); if (was && this.onstate) this.onstate(false); this.retry(); };
      ws.onerror = () => { };
    }
    retry() { if (this.closed) return; setTimeout(() => this.connect(), this.backoff); this.backoff = Math.min(this.backoff * 1.7, 15000); }
    parse(to) {
      for (;;) {
        const b = this.buf; if (b.length < 2) return;
        let mult = 1, len = 0, i = 1, byte;
        do { if (i >= b.length) return; byte = b[i++]; len += (byte & 127) * mult; mult *= 128; } while (byte & 128);
        if (b.length < i + len) return;
        const type = b[0] >> 4, body = b.subarray(i, i + len);
        this.buf = b.slice(i + len);
        if (type === 2) { clearTimeout(to); if (body[1] === 0) { this.ok = true; this.backoff = 1000; this.ping = setInterval(() => this.raw(packet(12, 0, new Uint8Array(0))), 20000); this.subs.forEach(t => this.sendSub(t)); if (this.onstate) this.onstate(true); } }
        else if (type === 3) {
          const tl = (body[0] << 8) | body[1]; const topic = dec.decode(body.subarray(2, 2 + tl));
          let k = 2 + tl; if (((b[0] >> 1) & 3) > 0) k += 2;
          const payload = dec.decode(body.subarray(k));
          if (this.onmessage) try { this.onmessage(topic, payload, !!(b[0] & 1)); } catch (e) { console.error(e); }
        }
      }
    }
    raw(p) { if (this.ws && this.ws.readyState === 1) try { this.ws.send(p); } catch (e) { } }
    sendSub(t) { const id = this.mid++ & 0xffff || 1; this.raw(packet(8, 2, cat([new Uint8Array([id >> 8, id & 255]), str(t), new Uint8Array([0])]))); }
    subscribe(t) { this.subs.add(t); if (this.ok) this.sendSub(t); }
    unsubscribe(t) { this.subs.delete(t); if (this.ok) { const id = this.mid++ & 0xffff || 1; this.raw(packet(10, 2, cat([new Uint8Array([id >> 8, id & 255]), str(t)]))); } }
    publish(t, payload, retain) { if (!this.ok) return false; this.raw(packet(3, retain ? 1 : 0, cat([str(t), enc.encode(payload)]))); return true; }
    close() { this.closed = true; clearInterval(this.ping); try { if (this.ok) this.raw(packet(14, 0, new Uint8Array(0))); this.ws.close(); } catch (e) { } }
  }
  G.Mqtt = Mqtt;
})(window);
