/* Board Game Studio — transports.
   Internet: MQTT over secure WebSockets on 3 public brokers (lobby list = retained messages).
   Wi-Fi:    the Android side (Lan.java) does UDP discovery + TCP; JS talks to it through AndroidBridge. */
(function (G) {
  'use strict';
  const BROKERS = G.BGS_BROKERS || ['wss://broker.hivemq.com:8884/mqtt', 'wss://broker.emqx.io:8084/mqtt', 'wss://test.mosquitto.org:8081/mqtt'];
  const Net = { prefix: 'bgs/game/v1' };
  Net.setGame = id => { Net.prefix = 'bgs/' + String(id).replace(/[^a-zA-Z0-9_-]/g, '') + '/v1'; };
  Net.hasLan = () => !!(G.AndroidBridge && G.AndroidBridge.lanHost);
  const LanCb = G.LanCb = G.LanCb || {};

  /* ---------- Internet ---------- */
  Net.hostInternet = function (room, info, onMsg) {
    const P = Net.prefix, lob = P + '/lobbies/' + room, inT = P + '/r/' + room + '/h';
    let cur = info;
    const cl = BROKERS.map((url, i) => {
      const c = new G.Mqtt(url, { will: { topic: lob, payload: '', retain: true } });
      c.onstate = up => { if (up) { c.subscribe(inT); c.publish(lob, JSON.stringify(Object.assign({}, cur, { t: Date.now() })), true); } };
      c.onmessage = (t, p) => { if (t !== inT) return; let m; try { m = JSON.parse(p); } catch (e) { return; } if (m && m.cid) onMsg(m.cid, m, 'm' + i); };
      return c;
    });
    const refresh = setInterval(() => cl.forEach(c => c.publish(lob, JSON.stringify(Object.assign({}, cur, { t: Date.now() })), true)), 15000);
    return {
      kind: 'internet',
      send(addr, cid, msg) {
        const s = JSON.stringify(msg), t = P + '/r/' + room + '/c/' + cid;
        const i = addr && addr[0] === 'm' ? +addr.slice(1) : -1;
        if (i >= 0 && cl[i] && cl[i].publish(t, s, false)) return;
        cl.forEach(c => c.publish(t, s, false));
      },
      setInfo(inf) { cur = inf; cl.forEach(c => c.publish(lob, JSON.stringify(Object.assign({}, cur, { t: Date.now() })), true)); },
      close() { clearInterval(refresh); cl.forEach(c => { c.publish(lob, '', true); setTimeout(() => c.close(), 300); }); },
      online() { return cl.some(c => c.ok); }
    };
  };

  Net.browseInternet = function (onList) {
    const P = Net.prefix, found = {};
    const cl = BROKERS.map((url, i) => {
      const c = new G.Mqtt(url);
      c.onstate = up => { if (up) c.subscribe(P + '/lobbies/+'); };
      c.onmessage = (t, p) => {
        const room = t.split('/').pop();
        if (!p) { if (found[room]) { found[room].via.delete(i); if (!found[room].via.size) delete found[room]; } emit(); return; }
        let inf; try { inf = JSON.parse(p); } catch (e) { return; }
        if (!inf || Date.now() - (inf.t || 0) > 120000) return;
        const f = found[room] || (found[room] = { room, via: new Set(), mode: 'internet' });
        f.info = inf; f.seen = Date.now(); f.via.add(i); emit();
      };
      return c;
    });
    function emit() { onList(Object.values(found).filter(f => Date.now() - f.seen < 50000).map(f => ({ room: f.room, info: f.info, via: [...f.via], mode: 'internet' }))); }
    const tm = setInterval(emit, 5000);
    return { stop() { clearInterval(tm); cl.forEach(c => c.close()); } };
  };

  Net.joinInternet = function (lobby, cid, onMsg, onState) {
    const P = Net.prefix, myT = P + '/r/' + lobby.room + '/c/' + cid, hT = P + '/r/' + lobby.room + '/h';
    const order = (lobby.via && lobby.via.length ? lobby.via : [0, 1, 2]).concat([0, 1, 2]).filter((v, i, a) => a.indexOf(v) === i);
    let up = false;
    const cl = order.map(i => {
      const c = new G.Mqtt(BROKERS[i]); c.idx = i;
      c.onstate = s => { if (s) c.subscribe(myT); check(); };
      c.onmessage = (t, p) => { if (t !== myT) return; let m; try { m = JSON.parse(p); } catch (e) { return; } onMsg(m); };
      return c;
    });
    function check() { const u = cl.some(c => c.ok); if (u !== up) { up = u; onState(u); } }
    const tm = setInterval(check, 1500);
    return {
      send(msg) { msg.cid = cid; const s = JSON.stringify(msg); const c = cl.find(c => c.ok); if (c) c.publish(hT, s, false); },
      close() { clearInterval(tm); cl.forEach(c => c.close()); }
    };
  };

  /* ---------- Wi-Fi (Android) ---------- */
  Net.hostLan = function (room, info, onMsg) {
    const B = G.AndroidBridge;
    LanCb.onHostMsg = (conn, text) => { let m; try { m = JSON.parse(text); } catch (e) { return; } if (m && m.cid) onMsg(m.cid, m, 'l' + conn); };
    LanCb.onHostConn = () => { };
    B.lanHost(room, JSON.stringify(info));
    return {
      kind: 'wifi',
      send(addr, cid, msg) { if (addr && addr[0] === 'l') B.lanSend(+addr.slice(1), JSON.stringify(msg)); },
      setInfo(inf) { B.lanInfo(JSON.stringify(inf)); },
      close() { B.lanStop(); },
      online() { return true; }
    };
  };
  Net.browseLan = function (onList) {
    const B = G.AndroidBridge, found = {};
    LanCb.onFound = (ip, port, text) => {
      let inf; try { inf = JSON.parse(text); } catch (e) { return; }
      if (!inf || !inf.room) return;
      found[inf.room] = { room: inf.room, info: inf, ip, port, mode: 'wifi', seen: Date.now() };
      onList(Object.values(found).filter(f => Date.now() - f.seen < 8000));
    };
    B.lanDiscover();
    const tm = setInterval(() => { B.lanDiscover(); onList(Object.values(found).filter(f => Date.now() - f.seen < 8000)); }, 2000);
    return { stop() { clearInterval(tm); LanCb.onFound = null; } };
  };
  Net.joinLan = function (lobby, cid, onMsg, onState) {
    const B = G.AndroidBridge;
    let closed = false, up = false, target = { ip: lobby.ip, port: lobby.port };
    LanCb.onClientMsg = text => { let m; try { m = JSON.parse(text); } catch (e) { return; } onMsg(m); };
    LanCb.onClientState = s => { up = !!s; onState(up); if (!up && !closed) setTimeout(rediscover, 1500); };
    LanCb.onFound = (ip, port, text) => { let inf; try { inf = JSON.parse(text); } catch (e) { return; } if (inf && inf.room === lobby.room) target = { ip, port }; };
    function rediscover() { if (closed || up) return; B.lanDiscover(); setTimeout(() => { if (!closed && !up) B.lanJoin(target.ip, target.port); }, 900); }
    B.lanJoin(target.ip, target.port);
    return {
      send(msg) { msg.cid = cid; B.lanClientSend(JSON.stringify(msg)); },
      close() { closed = true; B.lanLeave(); }
    };
  };

  G.Net = Net;
})(window);
