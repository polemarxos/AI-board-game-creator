/* Board Game Studio — expression language.
   Small, safe, JS-like expressions used inside game definitions:
     count('hand', me) == 0 && !me.protected
     filter(others(), p => !p.out && !p.protected)
     max(zone('hand', me), c => c.value)
   No access to JavaScript globals: names resolve only through the engine environment. */
(function (G) {
  'use strict';
  const cache = new Map();

  function tokenize(src) {
    const t = []; let i = 0;
    const isId = ch => /[A-Za-z_$Ͱ-Ͽ]/.test(ch), isIdc = ch => /[A-Za-z0-9_$Ͱ-Ͽ]/.test(ch);
    while (i < src.length) {
      const ch = src[i];
      if (/\s/.test(ch)) { i++; continue; }
      if (/[0-9]/.test(ch) || (ch === '.' && /[0-9]/.test(src[i + 1] || ''))) {
        let j = i; while (j < src.length && /[0-9.]/.test(src[j])) j++;
        t.push({ k: 'n', v: parseFloat(src.slice(i, j)) }); i = j; continue;
      }
      if (ch === '"' || ch === "'") {
        let j = i + 1, s = '';
        while (j < src.length && src[j] !== ch) { if (src[j] === '\\') { j++; s += src[j] === 'n' ? '\n' : src[j]; } else s += src[j]; j++; }
        if (j >= src.length) throw new Error('Unclosed string in: ' + src);
        t.push({ k: 's', v: s }); i = j + 1; continue;
      }
      if (isId(ch)) { let j = i; while (j < src.length && isIdc(src[j])) j++; t.push({ k: 'i', v: src.slice(i, j) }); i = j; continue; }
      const two = src.substr(i, 3) === '===' || src.substr(i, 3) === '!==' ? src.substr(i, 3) : src.substr(i, 2);
      if (['===', '!==', '==', '!=', '<=', '>=', '&&', '||', '=>', '??'].includes(two)) { t.push({ k: 'o', v: two.length === 3 ? two.slice(0, 2) : two }); i += two.length; continue; }
      if ('+-*/%<>!?:.,()[]{}'.includes(ch)) { t.push({ k: 'o', v: ch }); i++; continue; }
      throw new Error("Unexpected character '" + ch + "' in: " + src);
    }
    t.push({ k: 'e' });
    return t;
  }

  function parse(src) {
    const t = tokenize(src); let p = 0;
    const peek = () => t[p], next = () => t[p++];
    const isO = v => t[p].k === 'o' && t[p].v === v;
    const expect = v => { if (!isO(v)) throw new Error("Expected '" + v + "' in: " + src); p++; };
    function lambdaAhead() {
      if (t[p].k === 'i' && t[p + 1].k === 'o' && t[p + 1].v === '=>') return true;
      if (isO('(')) { let q = p + 1; while (t[q].k === 'i' || (t[q].k === 'o' && t[q].v === ',')) q++; return t[q].k === 'o' && t[q].v === ')' && t[q + 1].k === 'o' && t[q + 1].v === '=>'; }
      return false;
    }
    function expr() {
      if (lambdaAhead()) {
        const params = [];
        if (isO('(')) { p++; while (!isO(')')) { params.push(next().v); if (isO(',')) p++; } p++; } else params.push(next().v);
        expect('=>');
        return { t: 'fn', params, body: expr() };
      }
      return ternary();
    }
    function ternary() {
      const c = bin(0);
      if (isO('?')) { p++; const a = expr(); expect(':'); const b = expr(); return { t: '?', c, a, b }; }
      return c;
    }
    const levels = [['??'], ['||'], ['&&'], ['==', '!='], ['<', '<=', '>', '>='], ['+', '-'], ['*', '/', '%']];
    function bin(l) {
      if (l >= levels.length) return unary();
      let a = bin(l + 1);
      while (t[p].k === 'o' && levels[l].includes(t[p].v)) { const op = next().v; a = { t: 'b', op, a, b: bin(l + 1) }; }
      return a;
    }
    function unary() {
      if (isO('!')) { p++; return { t: 'u', op: '!', a: unary() }; }
      if (isO('-')) { p++; return { t: 'u', op: '-', a: unary() }; }
      return postfix();
    }
    function postfix() {
      let a = primary();
      for (;;) {
        if (isO('.')) { p++; const n = next(); if (n.k !== 'i') throw new Error('Expected name after . in: ' + src); a = { t: 'm', o: a, n: n.v }; }
        else if (isO('[')) { p++; const i = expr(); expect(']'); a = { t: 'x', o: a, i }; }
        else if (isO('(')) {
          p++; const args = [];
          while (!isO(')')) { args.push(expr()); if (isO(',')) p++; else if (!isO(')')) throw new Error("Expected ',' or ')' in: " + src); }
          p++;
          if (a.t !== 'id') throw new Error('Only named functions can be called: ' + src);
          a = { t: 'c', f: a.n, args };
        } else return a;
      }
    }
    function primary() {
      const k = next();
      if (k.k === 'n' || k.k === 's') return { t: 'l', v: k.v };
      if (k.k === 'i') {
        if (k.v === 'true') return { t: 'l', v: true };
        if (k.v === 'false') return { t: 'l', v: false };
        if (k.v === 'null') return { t: 'l', v: null };
        return { t: 'id', n: k.v };
      }
      if (k.k === 'o' && k.v === '(') { const e = expr(); expect(')'); return e; }
      if (k.k === 'o' && k.v === '[') {
        const items = [];
        while (!isO(']')) { items.push(expr()); if (isO(',')) p++; else if (!isO(']')) throw new Error("Expected ',' or ']' in: " + src); }
        p++; return { t: 'a', items };
      }
      throw new Error('Unexpected ' + (k.k === 'e' ? 'end' : "'" + k.v + "'") + ' in: ' + src);
    }
    const ast = expr();
    if (t[p].k !== 'e') throw new Error("Unexpected '" + (t[p].v) + "' in: " + src);
    return ast;
  }

  function compile(src) {
    if (typeof src !== 'string') return { t: 'l', v: src };
    let a = cache.get(src);
    if (!a) { a = parse(src); cache.set(src, a); if (cache.size > 5000) cache.clear(); }
    return a;
  }

  /* env: { get(name, locals) , member(obj, name), call(name, args) } ; locals: plain object chain via proto */
  function ev(a, env, L) {
    switch (a.t) {
      case 'l': return a.v;
      case 'id': if (L && Object.prototype.hasOwnProperty.call(L, a.n)) return L[a.n];
        if (L && a.n in L) return L[a.n];
        return env.get(a.n);
      case 'a': return a.items.map(x => ev(x, env, L));
      case 'm': return env.member(ev(a.o, env, L), a.n);
      case 'x': { const o = ev(a.o, env, L), i = ev(a.i, env, L); if (o == null) return null; if (typeof o === 'object') { const v = o[i]; return v === undefined ? null : v; } return env.member(o, String(i)); }
      case 'u': { const v = ev(a.a, env, L); return a.op === '!' ? !truthy(v) : -num(v); }
      case '?': return truthy(ev(a.c, env, L)) ? ev(a.a, env, L) : ev(a.b, env, L);
      case 'fn': return { __fn: true, call: (...args) => { const N = Object.create(L || null); a.params.forEach((n, i) => { N[n] = args[i] === undefined ? null : args[i]; }); return ev(a.body, env, N); } };
      case 'c': return env.call(a.f, a.args.map(x => ev(x, env, L)), L);
      case 'b': {
        if (a.op === '&&') { const x = ev(a.a, env, L); return truthy(x) ? ev(a.b, env, L) : x; }
        if (a.op === '||') { const x = ev(a.a, env, L); return truthy(x) ? x : ev(a.b, env, L); }
        if (a.op === '??') { const x = ev(a.a, env, L); return x == null ? ev(a.b, env, L) : x; }
        const x = ev(a.a, env, L), y = ev(a.b, env, L);
        switch (a.op) {
          case '+': return (typeof x === 'string' || typeof y === 'string') ? String(x == null ? '' : x) + String(y == null ? '' : y) : num(x) + num(y);
          case '-': return num(x) - num(y);
          case '*': return num(x) * num(y);
          case '/': return num(y) === 0 ? 0 : num(x) / num(y);
          case '%': return num(y) === 0 ? 0 : num(x) % num(y);
          case '==': return eq(x, y);
          case '!=': return !eq(x, y);
          case '<': return num(x) < num(y);
          case '<=': return num(x) <= num(y);
          case '>': return num(x) > num(y);
          case '>=': return num(x) >= num(y);
        }
      }
    }
    throw new Error('Bad expression node');
  }
  function truthy(v) { return Array.isArray(v) ? v.length > 0 : !!v; }
  function num(v) { if (typeof v === 'number') return v; if (typeof v === 'boolean') return v ? 1 : 0; if (v == null) return 0; if (Array.isArray(v)) return v.length; const n = parseFloat(v); return isNaN(n) ? 0 : n; }
  function eq(x, y) { if (x == null && y == null) return true; if (Array.isArray(x) && Array.isArray(y)) return x.length === y.length && x.every((v, i) => eq(v, y[i])); return x === y; }

  G.BGSExpr = { compile, ev, truthy, num, eq, parse };
})(typeof window !== 'undefined' ? window : globalThis);
