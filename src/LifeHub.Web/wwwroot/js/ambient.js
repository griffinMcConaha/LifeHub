// Decision 100: the colour behind the page follows what's on screen, as Health's does behind Heart and Sleep.
// One fixed layer (.ambient) holds three soft glows: near the top, the middle and the bottom of the screen.
// Each glow takes the colour of the thing that fills most of that part of the screen: a record's or game's
// cover (its main colour, worked out once per cover and remembered), a card with its own accent (Today is
// green, Finance blue, Media purple), or anything marked data-ambient (reminders are amber). With nothing
// coloured in view, a glow takes the page's own accent. The colours fade from one to the next as you scroll.
// It only looks again when the page has moved, at most about eight times a second, so it costs little power.
(function () {
  "use strict";
  var root = document.documentElement;
  var layer = null, probe = null;
  var REGIONS = [[0, 0.42], [0.3, 0.72], [0.6, 1]];
  // A card takes its own accent, which is its module's (Finance blue, LifeOS green) unless it names another.
  var SOURCES = "body [data-ambient], .cover img, .card, body [data-module]:not(main)";

  // ---- Cover colours, once per cover ----
  var covers = new Map();
  var STORE = "lifehub.ambient.covers";
  try { var saved = JSON.parse(localStorage.getItem(STORE) || "{}"); for (var k in saved) covers.set(k, saved[k]); } catch (e) { /* none saved */ }
  function remember() {
    try {
      var o = {}, n = 0;
      covers.forEach(function (v, k) { if (v && n++ < 400) o[k] = v; });
      localStorage.setItem(STORE, JSON.stringify(o));
    } catch (e) { /* storage full or private: keep it for this visit only */ }
  }
  var canvas = null;
  function coverColour(img) {
    var key = img.currentSrc || img.src;
    if (!key) return null;
    if (covers.has(key)) return covers.get(key);
    if (!img.complete || !img.naturalWidth) return null;
    var rgb = null;
    try {
      canvas = canvas || document.createElement("canvas");
      canvas.width = canvas.height = 16;
      var cx = canvas.getContext("2d", { willReadFrequently: true });
      cx.drawImage(img, 0, 0, 16, 16);
      var d = cx.getImageData(0, 0, 16, 16).data;
      // The cover's main colour: pixels grouped by hue, each counted by how saturated it is, so a sunset
      // orange wins over a large grey sky. A cover with hardly any colour gives its average instead.
      var bins = [], i, sum = [0, 0, 0, 0];
      for (i = 0; i < 12; i++) bins.push([0, 0, 0, 0]);
      for (i = 0; i < d.length; i += 4) {
        var r = d[i], g = d[i + 1], b = d[i + 2], mx = Math.max(r, g, b), mn = Math.min(r, g, b);
        sum[0] += r; sum[1] += g; sum[2] += b; sum[3]++;
        var sat = mx ? (mx - mn) / mx : 0;
        if (sat < 0.25 || mx < 50) continue;
        var h = mx === mn ? 0 : mx === r ? ((g - b) / (mx - mn) + 6) % 6 : mx === g ? (b - r) / (mx - mn) + 2 : (r - g) / (mx - mn) + 4;
        var bin = bins[Math.floor(h * 2) % 12], w = sat * (mx / 255);
        bin[0] += r * w; bin[1] += g * w; bin[2] += b * w; bin[3] += w;
      }
      var best = null;
      for (i = 0; i < 12; i++) if (!best || bins[i][3] > best[3]) best = bins[i];
      rgb = best && best[3] > 2 ? [best[0] / best[3], best[1] / best[3], best[2] / best[3]] : [sum[0] / sum[3], sum[1] / sum[3], sum[2] / sum[3]];
      rgb = rgb.map(function (v) { return Math.round(v); });
    } catch (e) { rgb = null; /* a cover from another site can't be read: it simply adds no colour */ }
    covers.set(key, rgb);
    remember();
    return rgb;
  }

  // ---- Any CSS colour, including var(...), as [r, g, b] ----
  var parsed = new Map();
  function rgbOf(value) {
    if (!value) return null;
    if (parsed.has(value)) return parsed.get(value);
    probe = probe || (function () { var p = document.createElement("span"); p.setAttribute("aria-hidden", "true"); p.style.cssText = "position:absolute;width:0;height:0;overflow:hidden"; document.body.appendChild(p); return p; })();
    probe.style.color = ""; probe.style.color = value;
    var m = getComputedStyle(probe).color.match(/[\d.]+/g);
    var out = m && m.length >= 3 ? [+m[0], +m[1], +m[2]] : null;
    if (m && m.length >= 4 && +m[3] === 0) out = null;
    parsed.set(value, out);
    return out;
  }
  function colourOf(el) {
    if (el.tagName === "IMG") return coverColour(el);
    var own = el.getAttribute("data-ambient");
    if (own) return rgbOf(own);
    return rgbOf(getComputedStyle(el).getPropertyValue("--accent").trim());
  }

  // ---- Which colour fills each part of the screen ----
  function pageAccent() {
    var main = document.querySelector("main[data-module]") || root;
    return rgbOf(getComputedStyle(main).getPropertyValue("--accent").trim()) || [10, 132, 255];
  }
  function measure() {
    var vh = window.innerHeight, vw = window.innerWidth;
    // Two choices per part of the screen: the biggest cover in it, and the biggest other coloured thing. A
    // cover wins whenever there is one, since it's the most colourful thing on the page and usually sits
    // inside a card of its own.
    var best = REGIONS.map(function () { return { cover: { w: 0, c: null }, other: { w: 0, c: null } }; });
    var els = document.querySelectorAll(SOURCES);
    for (var i = 0; i < els.length; i++) {
      var el = els[i];
      if (el.closest(".sheet, .sheet-backdrop, .tabbar, .topbar, [hidden]")) continue;
      var r = el.getBoundingClientRect();
      if (r.bottom <= 0 || r.top >= vh || r.right <= 0 || r.left >= vw || !r.width) continue;
      var kind = el.tagName === "IMG" ? "cover" : "other";
      var c = null, got = false;
      for (var j = 0; j < REGIONS.length; j++) {
        var top = Math.max(r.top, REGIONS[j][0] * vh), bottom = Math.min(r.bottom, REGIONS[j][1] * vh);
        if (bottom <= top) continue;
        var w = (bottom - top) * (Math.min(r.right, vw) - Math.max(r.left, 0));
        if (w <= best[j][kind].w) continue;
        if (!got) { c = colourOf(el); got = true; }
        if (c) best[j][kind] = { w: w, c: c };
      }
    }
    var base = pageAccent();
    // An empty part takes its neighbour's colour, or the page's accent.
    var cols = best.map(function (b) { return b.cover.c || b.other.c; });
    if (!cols[1]) cols[1] = cols[0] || cols[2];
    if (!cols[0]) cols[0] = cols[1] || base;
    if (!cols[2]) cols[2] = cols[1] || base;
    if (!cols[1]) cols[1] = base;
    return cols;
  }

  var last = "";
  function paint() {
    if (!layer) return;
    var s = getComputedStyle(root);
    var strength = [1, 2, 3].map(function (n) { return parseFloat(s.getPropertyValue("--ambient-" + n)) || 0.3; });
    var cols = measure();
    var key = cols.join("|");
    if (key === last) return;
    last = key;
    for (var i = 0; i < 3; i++) layer.style.setProperty("--amb-" + (i + 1), "rgb(" + cols[i].join(" ") + " / " + strength[i] + ")");
  }

  var timer = 0, lastRun = 0;
  function soon() {
    if (timer) return;
    var wait = Math.max(0, 120 - (Date.now() - lastRun));
    timer = setTimeout(function () { timer = 0; lastRun = Date.now(); requestAnimationFrame(paint); }, wait);
  }

  function start() {
    layer = document.createElement("div");
    layer.className = "ambient";
    layer.setAttribute("aria-hidden", "true");
    // At the end of <body>, after the scripts, outside anything Blazor renders, so a page change never drops it.
    document.body.appendChild(layer);
    root.setAttribute("data-ambient-on", "");
    paint();
    window.addEventListener("scroll", soon, { passive: true });
    window.addEventListener("resize", soon);
    // Covers arriving, and page changes.
    document.addEventListener("load", function (e) { if (e.target && e.target.tagName === "IMG") soon(); }, true);
    new MutationObserver(function () { if (!layer.isConnected) document.body.appendChild(layer); soon(); }).observe(document.body, { childList: true, subtree: true });
    // A theme change changes how strong the glows are.
    new MutationObserver(function () { last = ""; parsed.clear(); soon(); }).observe(root, { attributes: true, attributeFilter: ["data-theme"] });
  }
  window.lifehubAmbient = { measure: measure, colourOf: colourOf };
  if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", start); else start();
})();
