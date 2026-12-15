/* Tema Craciun - decor (Setari -> Teme / Setari afisare -> Tema mea). Se porneste singur cand <html data-decor="craciun"> (randat de server).
   Versiunea de mockup: docs/mockup-tema-craciun/craciun.js. Autonom: nu depinde de aplicatie.
   Face trei lucruri:
   1) fulgi de zapada pe fundal (canvas in spatele continutului);
   2) dupa ce mouse-ul sta nemiscat, zapada se depune de jos in sus, in troiene, max 10% din inaltime;
      la prima miscare de mouse zapada depusa dispare;
   3) dupa 1 minut fara activitate pune clasa "craciun-santa-up" pe <html> (mosul urca / coboara prin CSS). */
(function () {
  'use strict';

  var DEFAULTS = {
    idleSantaMs: 60000,      // fara activitate -> apare mosul
    settleAfterMs: 10000,    // mouse nemiscat -> incepe depunerea zapezii
    maxDriftFraction: 0.10,  // zapada depusa nu urca peste 10% din inaltimea ecranului
    flakeCount: 120,         // jumatate puncte mici, jumatate cristale
    depositBoost: 3,         // multiplicator viteza de depunere
    colWidth: 4,             // latimea unei coloane din harta de inaltimi (px)
    moveThreshold: 3,        // px minimi ca o miscare de mouse sa conteze
    garlandAnchor: '.topbar',// elementul de al carui chenar de jos atarna ghirlandele (apar odata cu mosul)
    santaRiseMs: 3400,       // cat dureaza urcarea mosului (CSS); de aici se numara pasii urmatori
    propStepMs: 10000        // la inca 10 s de inactivitate dupa mos apare bradul, la inca 10 s cadoul
  };

  var cfg, running = false, raf = 0, lastT = 0;
  var cvF, cxF, cvD, cxD, cvG, cxG, W = 0, H = 0, dpr = 1;
  var anchorEl = null, strands = [], cordBulbs = [], bulbSprites = [], gProg = 0, gWidth = 0;
  var flakes = [], heights = [], cols = 0, phases = [0, 0, 0];
  var lastActivity = 0, lastMove = 0, settling = false, santaUp = false, lastX = null, lastY = null;
  var frameNo = 0;
  var handlers = [], wasSettling = false, ignoreMoveUntil = 0, calm = true, snowAlpha = 0, santaUpAt = 0;

  function rnd(a, b) { return a + Math.random() * (b - a); }
  function clamp(v, a, b) { return v < a ? a : v > b ? b : v; }
  function cap() { return H * cfg.maxDriftFraction; }

  function newPhases() { phases = [rnd(0, 6.28), rnd(0, 6.28), rnd(0, 6.28)]; }

  // cat de "primitoare" este zona x pentru zapada (de aici ies troienele)
  function weight(x) {
    var u = x / W, s = 0.5 + 0.3 * Math.sin(u * 6.283 * 2.1 + phases[0]) +
      0.2 * Math.sin(u * 6.283 * 4.3 + phases[1]) + 0.08 * Math.sin(u * 6.283 * 8 + phases[2]);
    return 0.25 + 0.75 * Math.pow(clamp(s, 0, 1), 1.3);
  }

  // ---- fulgi cristal: 6 brate cu ramificatii, 6 variante, desenati o singura data in sprite-uri ----
  var ICE = '#6f9fc4', sprites = [];
  var VARIANTS = [
    { L: 27, br: [{ t: .42, l: 11 }, { t: .68, l: 9 }, { t: .9, l: 6 }], ang: .9, hub: 5 },
    { L: 26, br: [{ t: .5, l: 14 }, { t: .78, l: 7 }], ang: .8, hub: 4 },
    { L: 24, br: [{ t: .35, l: 9 }, { t: .55, l: 9 }, { t: .75, l: 8 }], ang: 1.0, hub: 4 },
    { L: 28, br: [{ t: .6, l: 10 }, { t: .88, l: 9 }], ang: .75, hub: 6 },
    { L: 25, br: [{ t: .3, l: 7 }, { t: .5, l: 11 }, { t: .72, l: 8 }, { t: .92, l: 5 }], ang: .85, hub: 3.5 },
    { L: 27, br: [{ t: .45, l: 13 }], ang: 1.05, hub: 5 }
  ];
  function armPath(x, v) {
    x.beginPath(); x.moveTo(0, -v.hub); x.lineTo(0, -v.L);
    v.br.forEach(function (b) {
      var y = -v.L * b.t, dx = Math.sin(v.ang) * b.l, dy = Math.cos(v.ang) * b.l;
      x.moveTo(0, y); x.lineTo(dx, y - dy); x.moveTo(0, y); x.lineTo(-dx, y - dy);
    });
  }
  function buildSprites() {
    sprites = VARIANTS.map(function (v) {
      var c = document.createElement('canvas'); c.width = c.height = 128;
      var x = c.getContext('2d'); x.scale(2, 2); x.translate(32, 32); x.lineCap = x.lineJoin = 'round';
      for (var pass = 0; pass < 2; pass++) {
        x.strokeStyle = pass ? '#ffffff' : ICE; x.lineWidth = pass ? 2.1 : 4.8;
        for (var i = 0; i < 6; i++) { x.save(); x.rotate(i * Math.PI / 3); armPath(x, v); x.stroke(); x.restore(); }
      }
      x.beginPath(); x.arc(0, 0, v.hub, 0, 6.283); x.fillStyle = '#fff'; x.fill();
      x.lineWidth = 1.8; x.strokeStyle = ICE; x.stroke();
      return c;
    });
  }

  // ---- ghirlande tip "turturi luminosi": atarna de linia de jos a header-ului, apar si dispar odata cu mosul ----
  // ciorchini de fire subtiri, usor ondulate, de lungimi diferite; pe fiecare fir becuri mici; un rand de becuri si pe cablu
  var BULB_SHADES = ['#ff8a1c', '#ffa526', '#ffbf30', '#ffd354', '#ffe488', '#fff1b4'];
  var WIRE = 'rgba(92,70,32,.8)';
  function buildBulbSprites() {
    bulbSprites = BULB_SHADES.map(function (col) {
      var s = 64, c = document.createElement('canvas'); c.width = c.height = s;
      var x = c.getContext('2d'), g = x.createRadialGradient(s / 2, s / 2, 0, s / 2, s / 2, s / 2);
      g.addColorStop(0, '#ffffff'); g.addColorStop(0.12, '#fffbe2'); g.addColorStop(0.24, '#fff0b0');
      g.addColorStop(0.36, col); g.addColorStop(0.55, col + '48'); g.addColorStop(1, col + '00');
      x.fillStyle = g; x.fillRect(0, 0, s, s);
      return c;
    });
  }
  function buildGarland() {
    anchorEl = cfg.garlandAnchor ? document.querySelector(cfg.garlandAnchor) : null;
    strands = []; cordBulbs = [];
    if (!anchorEl) return;
    gWidth = anchorEl.getBoundingClientRect().width;
    var x = 12, i;
    while (x < gWidth - 12) {
      var n = 3 + Math.floor(Math.random() * 4), peak = rnd(30, 52), skew = rnd(0.25, 0.75);   // un ciorchine: lungimile urca spre un varf si coboara
      for (i = 0; i < n && x < gWidth - 12; i++) {
        var u = n === 1 ? 0.5 : i / (n - 1), shape = 1 - Math.pow(Math.abs(u - skew) / Math.max(skew, 1 - skew), 1.6);
        var len = Math.max(9, peak * (0.28 + 0.72 * shape) + rnd(-3, 3)), bulbs = [];
        for (var y = 6; y <= len; y += 7) bulbs.push({ y: y, ph: rnd(0, 6.283), sp: rnd(0.5, 1.3) });
        bulbs.push({ y: len, ph: rnd(0, 6.283), sp: rnd(0.5, 1.3), tip: true });                   // becul de la capat, mai mare
        strands.push({ x: x, len: len, sw: rnd(0, 6.283), wp: rnd(0, 6.283), amp: rnd(1, 2), bulbs: bulbs });
        x += rnd(5, 9);
      }
      x += rnd(12, 24);
    }
    for (var cx = 6; cx < gWidth - 6; cx += 13) cordBulbs.push({ x: cx, ph: rnd(0, 6.283), sp: rnd(0.5, 1.2) });
  }
  function strandX(st, y, t, e) {                  // x al firului la adancimea y: ondulatie fina + legănare lenta
    var f = st.len ? y / st.len : 0;
    return st.x + Math.sin(t / 1700 + st.sw) * 2.4 * f * e + Math.sin(y * 0.42 + st.wp) * st.amp * Math.min(1, y / 7);
  }
  function drawBulb(x, y, r, t, ph, sp) {
    var v = 0.5 + 0.5 * Math.sin(t / 1000 * sp + ph), idx = Math.round(v * (BULB_SHADES.length - 1));
    cxG.globalAlpha = 0.72 + 0.28 * v;
    cxG.drawImage(bulbSprites[idx], x - r, y - r, r * 2, r * 2);
  }
  function drawGarland(t) {
    cxG.clearRect(0, 0, W, H);
    if (gProg < 0.005) return;
    if (!anchorEl || !anchorEl.isConnected) { buildGarland(); if (!anchorEl) return; }   // bara de sus se redeseneaza la navigare
    var a = anchorEl.getBoundingClientRect(), y0 = a.bottom, x0 = a.left;
    if (y0 < -80 || y0 > H + 10) return;
    var e = 1 - Math.pow(1 - gProg, 3), i, k, y;
    cxG.lineCap = 'round'; cxG.lineJoin = 'round';
    // cablul principal: sfoara intunecata + fir auriu subtire
    cxG.strokeStyle = WIRE; cxG.lineWidth = 2; cxG.beginPath(); cxG.moveTo(x0, y0 + 1); cxG.lineTo(x0 + gWidth, y0 + 1); cxG.stroke();
    cxG.strokeStyle = 'rgba(230,185,90,.55)'; cxG.lineWidth = 0.7; cxG.beginPath(); cxG.moveTo(x0, y0 + 0.4); cxG.lineTo(x0 + gWidth, y0 + 0.4); cxG.stroke();
    // firele
    cxG.strokeStyle = WIRE; cxG.lineWidth = 0.8;
    for (i = 0; i < strands.length; i++) {
      var s = strands[i], L = s.len * e;
      cxG.beginPath(); cxG.moveTo(x0 + strandX(s, 0, t, e), y0 + 1);
      for (y = 3; y < L; y += 3) cxG.lineTo(x0 + strandX(s, y / e, t, e), y0 + 1 + y);
      cxG.lineTo(x0 + strandX(s, s.len, t, e), y0 + 1 + L);
      cxG.stroke();
    }
    // becurile de pe cablu
    for (i = 0; i < cordBulbs.length; i++) drawBulb(x0 + cordBulbs[i].x, y0 + 1.5, 4.2, t, cordBulbs[i].ph, cordBulbs[i].sp);
    // becurile de pe fire (pulseaza lent intre nuante)
    for (i = 0; i < strands.length; i++) {
      var st = strands[i];
      for (k = 0; k < st.bulbs.length; k++) {
        var b = st.bulbs[k], by = b.y * e;
        if (b.y > st.len * e + 0.1 && !b.tip) continue;
        if (b.tip && e < 0.98) continue;                       // capatul apare cand firul s-a desfacut
        drawBulb(x0 + strandX(st, b.y, t, e), y0 + 1 + by, b.tip ? 6.2 : 4.4, t, b.ph, b.sp);
      }
    }
    cxG.globalAlpha = 1;
  }


  // ---- legatura cu marcajul din MainLayout (.decor-props, .decor-hat): imaginile se incarca doar cand decorul e activ; luminitele bradului ----
  var TREE_LIGHTS = [[0.4413,0.1559],[0.4678,0.1679],[0.4951,0.1757],[0.5559,0.175],[0.5239,0.1793],[0.6271,0.2843],[0.6029,0.3022],[0.5774,0.3177],[0.5541,0.3286],[0.3349,0.3366],[0.5251,0.3382],[0.365,0.3421],[0.3962,0.347],[0.4922,0.3451],[0.4228,0.3484],[0.4577,0.3493],[0.2786,0.4953],[0.3001,0.5183],[0.3227,0.5396],[0.3452,0.5574],[0.3733,0.5738],[0.3994,0.5883],[0.4251,0.6006],[0.4545,0.612],[0.7983,0.6132],[0.4858,0.6227],[0.7718,0.6283],[0.5189,0.633],[0.5525,0.6386],[0.7428,0.6367],[0.7137,0.6429],[0.5843,0.6447],[0.6812,0.6455],[0.6167,0.6467],[0.6508,0.6479],[0.8376,0.7921],[0.104,0.8018],[0.8093,0.8095],[0.1273,0.8153],[0.7761,0.8222],[0.1549,0.8289],[0.7393,0.8315],[0.7055,0.8397],[0.1918,0.8429],[0.668,0.847],[0.2202,0.8517],[0.6329,0.8547],[0.2517,0.8591],[0.5993,0.8592],[0.2858,0.8655],[0.5601,0.8651],[0.3189,0.8682],[0.3551,0.8703],[0.3945,0.8706],[0.4368,0.8718],[0.4815,0.8708],[0.5221,0.871]];
  var LIGHT_COLORS = ['#ffd24a', '#fff0a0', '#ffb23a', '#ffe27a', '#ffffff', '#ff9d4a'];
  function ensureDom() {
    var imgs = document.querySelectorAll('[data-decor-src]');
    for (var i = 0; i < imgs.length; i++) if (!imgs[i].getAttribute('src')) imgs[i].setAttribute('src', imgs[i].getAttribute('data-decor-src'));
    var box = document.querySelector('.decor-props .tree-lights');
    if (box && !box.firstChild) {
      TREE_LIGHTS.forEach(function (p) {
        var l = document.createElement('i');
        l.style.left = (p[0] * 100) + '%'; l.style.top = (p[1] * 100) + '%';
        l.style.setProperty('--c', LIGHT_COLORS[Math.floor(Math.random() * LIGHT_COLORS.length)]);
        l.style.setProperty('--t', (0.9 + Math.random() * 1.5).toFixed(2) + 's');
        l.style.setProperty('--d', (-Math.random() * 2.5).toFixed(2) + 's');
        box.appendChild(l);
      });
    }
  }

  function makeFlake(initial) {
    var r = rnd(1.1, 3.3), s = 13 + (r - 1.1) / 2.2 * 19;   // dimensiunea sprite-ului in px: 13..32
    var dot = Math.random() < 0.55;                         // restul sunt puncte mici, ca in ninsoarea reala
    if (dot) { r = rnd(0.7, 1.6); s = r * 2; }
    return {
      dot: dot, x: rnd(0, W), y: initial ? rnd(-H, H) : rnd(-30, -4), r: r, s: s,
      v: Math.floor(Math.random() * sprites.length), rot: rnd(0, 6.283), spin: rnd(-0.7, 0.7),
      vy: 22 + r * 14 + rnd(0, 14), sway: rnd(6, 22), sw: rnd(0.4, 1.3), ph: rnd(0, 6.28), a: rnd(0.8, 1)
    };
  }

  function resize() {
    dpr = Math.min(window.devicePixelRatio || 1, 2);
    var nw = window.innerWidth, nh = window.innerHeight;
    var oldCols = cols, old = heights.slice();
    W = nw; H = nh;
    [cvF, cvD, cvG].forEach(function (c) {
      c.width = Math.round(W * dpr); c.height = Math.round(H * dpr);
      c.style.width = W + 'px'; c.style.height = H + 'px';
    });
    cxF.setTransform(dpr, 0, 0, dpr, 0, 0); cxD.setTransform(dpr, 0, 0, dpr, 0, 0); cxG.setTransform(dpr, 0, 0, dpr, 0, 0);
    buildGarland();
    cols = Math.ceil(W / cfg.colWidth) + 1;
    heights = new Array(cols);
    for (var i = 0; i < cols; i++) heights[i] = oldCols ? (old[Math.min(oldCols - 1, Math.round(i * oldCols / cols))] || 0) : 0;
    for (i = 0; i < cols; i++) heights[i] = Math.min(heights[i], cap());
    var target = Math.round(cfg.flakeCount * clamp(W / 1400, 0.5, 1.6));
    while (flakes.length < target) flakes.push(makeFlake(true));
    flakes.length = target;
  }

  function hAt(x) { return heights[clamp(Math.floor(x / cfg.colWidth), 0, cols - 1)]; }

  function deposit(x, amount) {
    var c = Math.floor(x / cfg.colWidth), k = 30, sum = 0, w = [], j;
    for (j = -k; j <= k; j++) { var g = Math.exp(-(j * j) / 260); w.push(g); sum += g; }
    for (j = -k; j <= k; j++) {
      var i = c + j; if (i < 0 || i >= cols) continue;
      heights[i] = Math.min(cap(), heights[i] + amount * 3 * w[j + k] / sum);
    }
  }

  function relax() {
    var maxSlope = cfg.colWidth * 0.5, c = cap();
    for (var pass = 0; pass < 2; pass++) {
      for (var i = 0; i < cols - 1; i++) {
        var d = heights[i] - heights[i + 1];
        if (Math.abs(d) > maxSlope) {
          var m = (Math.abs(d) - maxSlope) * 0.25 * (d > 0 ? 1 : -1);
          heights[i] -= m; heights[i + 1] += m;
        }
      }
    }
    // rotunjeste varfurile: troiene, nu munti ascutiti
    for (i = 1; i < cols - 1; i++) heights[i] += 0.2 * ((heights[i - 1] + heights[i + 1]) / 2 - heights[i]);
    for (i = 0; i < cols; i++) if (heights[i] > c) heights[i] = c;
  }

  function melt(dt) {
    var any = false;
    for (var i = 0; i < cols; i++) {
      var h = heights[i]; if (h <= 0) continue;
      h -= (h * 0.25 + 2.5) * dt;   // topire lenta: ~8 s pentru un troian de 60 px
      if (h < 0.2) h = 0; else any = true;
      heights[i] = h;
    }
    return any;
  }

  function maxH() { var m = 0; for (var i = 0; i < cols; i++) if (heights[i] > m) m = heights[i]; return m; }

  function drawFlakes() {
    cxF.clearRect(0, 0, W, H);
    if (snowAlpha < 0.01) return;
    for (var i = 0; i < flakes.length; i++) {
      var f = flakes[i];
      if (f.dot) {
        cxF.globalAlpha = f.a * snowAlpha;
        cxF.beginPath(); cxF.arc(f.x, f.y, f.r, 0, 6.283);
        cxF.fillStyle = '#ffffff'; cxF.fill();
        cxF.lineWidth = 0.8; cxF.strokeStyle = 'rgba(111,159,196,.85)'; cxF.stroke();
        continue;
      }
      cxF.save(); cxF.globalAlpha = f.a * snowAlpha; cxF.translate(f.x, f.y); cxF.rotate(f.rot);
      cxF.drawImage(sprites[f.v], -f.s / 2, -f.s / 2, f.s, f.s);
      cxF.restore();
    }
  }

  function blur(src, radius) {
    var out = new Array(cols), i, j, s, n;
    for (i = 0; i < cols; i++) {
      s = 0; n = 0;
      for (j = -radius; j <= radius; j++) { var q = i + j; if (q >= 0 && q < cols) { s += src[q]; n++; } }
      out[i] = s / n;
    }
    return out;
  }

  function layer(hs, shift, scale, top, mid, bottom, edge, shade) {
    var cw = cfg.colWidth, i, lm = 1;
    for (i = 0; i < cols; i++) if (hs[i] * scale > lm) lm = hs[i] * scale;
    // degrade propriu fiecarui strat (de la creasta lui in jos): creasta luminoasa se vede pe fondul mai intunecat al stratului din spate
    var grad = cxD.createLinearGradient(0, H - lm, 0, H);
    grad.addColorStop(0, top); grad.addColorStop(0.45, mid); grad.addColorStop(1, bottom);
    cxD.beginPath(); cxD.moveTo(0, H);
    cxD.lineTo(0, H - hs[0] * scale);
    for (i = 1; i < cols; i++) {
      var x0 = (i - 1) * cw + shift, y0 = H - hs[i - 1] * scale, x1 = i * cw + shift, y1 = H - hs[i] * scale;
      cxD.quadraticCurveTo(x0, y0, (x0 + x1) / 2, (y0 + y1) / 2);
    }
    cxD.lineTo(W, H - hs[cols - 1] * scale); cxD.lineTo(W, H); cxD.closePath();
    cxD.fillStyle = grad; cxD.fill();
    // umbre pe panta dinspre dreapta (lumina vine din stanga-sus): benzi moi sub suprafata
    if (shade) {
      for (i = 1; i < cols - 1; i++) {
        var d = (hs[i - 1] - hs[i + 1]) * scale / (2 * cw);          // > 0: suprafata coboara spre dreapta
        var ys = H - hs[i] * scale, x = i * cw + shift - cw / 2, k;
        if (d <= -0.02) {                                              // panta luminata: banda alba pe creasta
          for (k = 0; k < 2; k++) { cxD.fillStyle = 'rgba(255,255,255,' + clamp(-d * 0.9, 0, 0.5) * 0.5 + ')'; cxD.fillRect(x, ys, cw + 1, (8 + -d * 50) * (1 - k * 0.4)); }
          continue;
        }
        if (d <= 0.02) continue;
        var a = clamp(d * 0.8, 0, 0.42) * shade, depth = 10 + d * 70;
        for (k = 0; k < 3; k++) {
          cxD.fillStyle = 'rgba(118,132,182,' + (a * 0.34) + ')';
          cxD.fillRect(x, ys, cw + 1, depth * (1 - k * 0.3));
        }
      }
    }
    if (edge) { cxD.lineWidth = 1; cxD.strokeStyle = edge; cxD.stroke(); }
  }

  // troiene: 3 straturi suprapuse (departe -> aproape); zapada e alba cu umbre cenusiu-liliachii, nu albastra
  function drawDrift() {
    cxD.clearRect(0, 0, W, H);
    if (maxH() < 0.4) return;
    // 4 straturi, fiecare cu alta forma (netezire + decalaj), alta marime si alta nuanta: nu se aduna intr-o masa compacta
    var l1 = blur(heights, 32), l2 = blur(heights, 20), l3 = blur(heights, 10), l4 = blur(heights, 3);
    var rim = 'rgba(255,255,255,.9)';
    layer(l1, 150, 0.58, '#f4f6fb', '#e3e8f2', '#ccd5e6', rim, 1.2);
    layer(l2, -95, 0.72, '#f8f9fd', '#e9eef6', '#d3dbec', rim, 1.1);
    layer(l3, 55, 0.86, '#fbfcfe', '#eff3f9', '#dbe2ef', rim, 1);
    layer(l4, 0, 1, '#ffffff', '#f6f8fc', '#e0e7f1', 'rgba(170,182,205,.35)', 0.9);   // stratul din fata
  }

  // doar pentru mockup: depune instant zapada (ca si cum ar fi trecut mult timp de inactivitate)
  function previewDrift(graceMs) {
    ignoreMoveUntil = performance.now() + (graceMs || 0);
    settling = true; wasSettling = true; lastMove = lastActivity = performance.now() - cfg.settleAfterMs - 1;
    for (var n = 0; n < 6000; n++) {
      var x = rnd(0, W);
      if (Math.random() < weight(x) * clamp(1 - hAt(x) / cap(), 0, 1)) deposit(x, 6);
      if (n % 100 === 0) relax();
    }
    for (var m = 0; m < 20; m++) relax();
  }

  function setSanta(up) {
    if (up === santaUp) return;
    santaUp = up; santaUpAt = performance.now();
    document.documentElement.classList.toggle('craciun-santa-up', up);
    if (!up) { setProp('tree', false); setProp('gift', false); }   // bradul si cadoul coboara odata cu mosul
  }
  function setProp(name, on) { document.documentElement.classList.toggle('craciun-' + name + '-up', on); }

  function frame(t) {
    if (!running) return;
    raf = requestAnimationFrame(frame);
    // simularea merge in pasi fixi, deci viteza nu depinde de rata de cadre (nici pe un ecran lent)
    var total = Math.min(0.6, (t - lastT) / 1000); lastT = t;
    var now = performance.now();
    // fereastra de liniste: dupa orice miscare de mouse, settleAfterMs (10 s) fara ninsoare, fara troiene, fara mos
    var wasCalm = calm;
    calm = now - lastMove < cfg.settleAfterMs;
    settling = !calm;
    if (wasCalm && !calm) for (var q = 0; q < flakes.length; q++) flakes[q].y = rnd(-H, -4); // ninsoarea reincepe de sus, esalonat
    snowAlpha += ((calm ? 0 : 1) - snowAlpha) * Math.min(1, total * (calm ? 3 : 1.2));
    if (!santaUp && now - lastActivity >= cfg.idleSantaMs && !calm) setSanta(true);
    if (santaUp) {   // dupa ce mosul e afisat total: +propStepMs -> bradul, inca +propStepMs -> cadoul
      var since = now - santaUpAt - cfg.santaRiseMs;
      setProp('tree', since >= cfg.propStepMs); setProp('gift', since >= 2 * cfg.propStepMs);
    }
    while (total > 0) { var s = Math.min(total, 1 / 30); step(s, t); total -= s; }
    gProg = clamp(gProg + (santaUp ? 1 / 3.4 : -1 / 3.6) * Math.min(0.6, (t - (frame.prev || t)) / 1000), 0, 1);
    frame.prev = t;
    if ((frameNo++ & 31) === 0) ensureDom();
    drawFlakes(); drawDrift(); drawGarland(t);
  }

  function step(dt, t) {
    for (var i = 0; !calm && i < flakes.length; i++) {
      var f = flakes[i];
      f.y += f.vy * dt; f.rot += f.spin * dt;
      f.x += Math.sin(f.ph + t / 1000 * f.sw) * f.sway * dt + 6 * dt;
      if (f.x > W + 5) f.x = -5;
      var ground = H - hAt(f.x);
      if (f.y + f.r >= ground) {
        if (settling && Math.random() < weight(f.x) * clamp(1 - hAt(f.x) / cap(), 0, 1)) {
          deposit(f.x, f.r * f.r * 0.8 * cfg.depositBoost);
        }
        flakes[i] = makeFlake(false);
      }
    }
    if (settling) { relax(); wasSettling = true; }
    else {
      melt(dt);
      if (wasSettling && maxH() === 0) { newPhases(); wasSettling = false; } // troiene diferite data viitoare
    }
  }

  // Cand mouse-ul vine din afara paginii (alta aplicatie, alt tab, alta fereastra), primul pointermove aterizeaza departe de ultima pozitie:
  // acela nu e o miscare in aplicatie, doar se memoreaza pozitia (altfel animatiile s-ar opri fara ca utilizatorul sa fi atins aplicatia).
  var pointerOutside = false;
  function leave() { pointerOutside = true; }
  function onMove(e) {
    // Fereastra browserului nu e activa (focalizata): un mouse care trece peste ea din alta aplicatie nu e activitate in pagina, deci animatiile nu se opresc; revine la prima miscare dupa ce pagina primeste focusul.
    if (!document.hasFocus()) { pointerOutside = true; return; }
    if (pointerOutside) { pointerOutside = false; lastX = e.clientX; lastY = e.clientY; return; }
    if (performance.now() < ignoreMoveUntil) { lastX = e.clientX; lastY = e.clientY; return; } // doar mockup: perioada de gratie
    if (lastX !== null && Math.hypot(e.clientX - lastX, e.clientY - lastY) < cfg.moveThreshold) return;
    lastX = e.clientX; lastY = e.clientY;
    var now = performance.now();
    lastMove = lastActivity = now;
    settling = false;        // zapada depusa dispare (melt in cadru)
    setSanta(false);         // mosul coboara
  }
  function onActivity() { lastActivity = performance.now(); }

  function on(target, ev, fn) { target.addEventListener(ev, fn, { passive: true }); handlers.push([target, ev, fn]); }

  function start(opts) {
    if (running) stop();
    cfg = {}; var k;
    for (k in DEFAULTS) cfg[k] = DEFAULTS[k];
    for (k in (opts || {})) cfg[k] = opts[k];
    cvF = document.createElement('canvas'); cvF.className = 'craciun-flakes'; cvF.setAttribute('aria-hidden', 'true');
    cvD = document.createElement('canvas'); cvD.className = 'craciun-drift'; cvD.setAttribute('aria-hidden', 'true');
    cvG = document.createElement('canvas'); cvG.className = 'craciun-garland'; cvG.setAttribute('aria-hidden', 'true');
    [cvF, cvD, cvG].forEach(function (c) { c.setAttribute('data-permanent', ''); document.body.appendChild(c); });   // data-permanent: ramane la navigarea Blazor
    cxF = cvF.getContext('2d'); cxD = cvD.getContext('2d'); cxG = cvG.getContext('2d');
    buildBulbSprites(); gProg = 0; ensureDom();
    flakes = []; heights = []; cols = 0; newPhases(); buildSprites();
    resize();
    lastActivity = lastMove = performance.now(); settling = false; lastX = lastY = null; calm = true; snowAlpha = 0;
    on(window, 'resize', resize);
    on(window, 'pointermove', onMove);
    on(window, 'blur', leave); on(document, 'mouseleave', leave); on(document.documentElement, 'mouseleave', leave);
    on(document, 'visibilitychange', function () { if (document.hidden) leave(); });
    ['keydown', 'pointerdown', 'wheel', 'touchstart', 'scroll'].forEach(function (ev) { on(window, ev, onActivity); });
    running = true; lastT = performance.now(); raf = requestAnimationFrame(frame);
  }

  function stop() {
    running = false; cancelAnimationFrame(raf);
    handlers.forEach(function (h) { h[0].removeEventListener(h[1], h[2]); }); handlers = [];
    [cvF, cvD, cvG].forEach(function (c) { if (c && c.parentNode) c.parentNode.removeChild(c); });
    setSanta(false); settling = false;
  }

  // doar pentru mockup: simuleaza ca a trecut timpul de inactivitate
  function forceIdle(graceMs) {
    ignoreMoveUntil = performance.now() + (graceMs || 0);
    var old = performance.now() - Math.max(cfg.idleSantaMs, cfg.settleAfterMs) - 1;
    lastActivity = lastMove = old; lastX = lastY = null;
  }

  function status() {
    var now = performance.now();
    return {
      running: running, santaUp: santaUp, settling: settling, calm: calm,
      idleS: Math.round((now - lastActivity) / 1000), stillS: Math.round((now - lastMove) / 1000),
      driftPct: H ? Math.round(maxH() / H * 1000) / 10 : 0
    };
  }

  window.TemaDecor = { start: start, stop: stop, forceIdle: forceIdle, previewDrift: previewDrift, status: status, defaults: DEFAULTS };

  // ---- pornire automata dupa atributul data-decor al paginii (pus de server si de theme.js) ----
  var root = document.documentElement;
  var reduced = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)');
  function sync() {
    var want = root.getAttribute('data-decor') === 'craciun' && !(reduced && reduced.matches);
    if (want && !running) start();
    else if (!want && running) stop();
  }
  new MutationObserver(sync).observe(root, { attributes: true, attributeFilter: ['data-decor'] });
  document.addEventListener('DOMContentLoaded', sync);
  if (window.Blazor && Blazor.addEventListener) Blazor.addEventListener('enhancedload', sync);
  sync();
})();
