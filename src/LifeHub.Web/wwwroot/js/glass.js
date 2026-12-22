// Motion for the glass controls (decision 090). Two things, both cosmetic; without this script the controls
// still work and still show which item is selected.
//  1. The sliding lens. For each track (the phone's tab bar, a section's tab row, a segmented control) it
//     measures the selected item and sets --lens-x/-y/-w/-h on the track, which glass.css draws as one lens
//     that slides when the selection moves. Blazor re-renders these, so a MutationObserver re-measures.
//  2. The phone's tab bar shrinks while scrolling down and grows back on scrolling up (data-tabbar="small").
//  3. Decision 094: the tab bar's lens takes the selected tab's colour, and a finger can drag it to a tab.
//  4. Decision 097: after the iPhone's keyboard closes, the page is put back inside its own end, so the fixed
//     bars come back to the top and bottom of the screen.
(function () {
  "use strict";
  var root = document.documentElement;
  var TRACKS = [
    [".tabbar", ".tab-link.active"],
    [".page-tabs", '.page-tab[aria-current="page"]'],
    [".fin-seg, .cv-seg, .segmented", '.btn[aria-pressed="true"], .btn[aria-current="page"]']
  ];

  // Any change in a track's or its selected item's size (the tab bar shrinking or growing on scroll, a font
  // arriving, the window turning) measures again. A transition's end isn't enough: with Reduce motion on there
  // is no transition, so the lens kept its old size when the bar shrank.
  var watched = typeof WeakSet === "function" ? new WeakSet() : null;
  var sizes = typeof ResizeObserver === "function" ? new ResizeObserver(function () { schedule(); }) : null;
  function watch(el) {
    if (!sizes || !watched || watched.has(el)) return;
    watched.add(el); sizes.observe(el);
  }

  function place() {
    for (var t = 0; t < TRACKS.length; t++) {
      var tracks = document.querySelectorAll(TRACKS[t][0]);
      for (var i = 0; i < tracks.length; i++) {
        var track = tracks[i];
        watch(track);
        var sel = track.querySelector(":scope > " + TRACKS[t][1].split(", ").join(", :scope > "));
        if (sel) watch(sel);
        if (!sel || sel.offsetWidth === 0) { track.removeAttribute("data-lens"); continue; }
        if (track.getAttribute("data-lens") === "dragging") continue;
        var s = track.style;
        s.setProperty("--lens-x", sel.offsetLeft + "px");
        s.setProperty("--lens-y", sel.offsetTop + "px");
        s.setProperty("--lens-w", sel.offsetWidth + "px");
        s.setProperty("--lens-h", sel.offsetHeight + "px");
        // Decision 094: the lens takes the selected tab's own colour, and blends to the next as it slides.
        var tint = getComputedStyle(sel).getPropertyValue("--tab-color").trim();
        if (tint) s.setProperty("--lens-tint", tint); else s.removeProperty("--lens-tint");
        // Placed without a slide the first time, then it slides on every change after.
        if (!track.hasAttribute("data-lens")) {
          track.setAttribute("data-lens", "still");
          (function (el) { requestAnimationFrame(function () { requestAnimationFrame(function () { if (el.getAttribute("data-lens") === "still") el.setAttribute("data-lens", "moving"); }); }); })(track);
        }
      }
    }
  }

  var queued = false;
  function schedule() {
    if (queued) return;
    queued = true;
    requestAnimationFrame(function () { queued = false; place(); });
  }

  function start() {
    place();
    new MutationObserver(function (list) {
      for (var i = 0; i < list.length; i++) {
        var m = list[i];
        // Only our own style changes on a track are ignored, so measuring never triggers itself.
        if (m.type === "attributes" && (m.attributeName === "style" || m.attributeName === "data-lens")) continue;
        schedule();
        return;
      }
    }).observe(document.body, { subtree: true, childList: true, attributes: true, attributeFilter: ["class", "aria-pressed", "aria-current"] });
    window.addEventListener("resize", schedule);
    document.addEventListener("transitionend", function (e) { if (e.target.classList && e.target.classList.contains("tabbar")) schedule(); });
    if (document.fonts && document.fonts.ready) document.fonts.ready.then(schedule);
  }

  // Decision 094: drag the lens across the phone's tab bar, as on an iPhone. Press a tab, slide along the bar,
  // and let go over another tab to open it. A press that barely moves stays an ordinary tap. The lens follows
  // the finger, and the tab under it shows its colour.
  var drag = null;
  function tabAt(bar, x) {
    var tabs = bar.querySelectorAll(":scope > .tab-link");
    for (var i = 0; i < tabs.length; i++) {
      var r = tabs[i].getBoundingClientRect();
      if (x >= r.left && x <= r.right) return tabs[i];
    }
    return null;
  }
  function markUnder(bar, tab) {
    var old = bar.querySelector(":scope > [data-under]");
    if (old && old !== tab) old.removeAttribute("data-under");
    if (tab) {
      tab.setAttribute("data-under", "");
      var tint = getComputedStyle(tab).getPropertyValue("--tab-color").trim();
      if (tint) bar.style.setProperty("--lens-tint", tint);
    }
  }
  document.addEventListener("pointerdown", function (e) {
    var link = e.target.closest && e.target.closest(".tabbar > .tab-link");
    if (!link || e.button > 0) return;
    var bar = link.parentElement;
    if (!bar.hasAttribute("data-lens")) return;
    drag = { bar: bar, x0: e.clientX, id: e.pointerId, moved: false, start: link };
  });
  document.addEventListener("pointermove", function (e) {
    if (!drag || e.pointerId !== drag.id) return;
    var bar = drag.bar;
    if (!drag.moved) {
      if (Math.abs(e.clientX - drag.x0) < 8) return;
      drag.moved = true;
      bar.setAttribute("data-lens", "dragging");
      try { bar.setPointerCapture(e.pointerId); } catch (err) { /* not capturable: still tracked on document */ }
    }
    var r = bar.getBoundingClientRect();
    var w = parseFloat(bar.style.getPropertyValue("--lens-w")) || 0;
    var x = Math.max(4, Math.min(r.width - w - 4, e.clientX - r.left - w / 2));
    bar.style.setProperty("--lens-x", x + "px");
    markUnder(bar, tabAt(bar, e.clientX));
  });
  function endDrag(e, cancel) {
    if (!drag || (e && e.pointerId !== drag.id)) return;
    var d = drag; drag = null;
    if (!d.moved) return;
    var target = cancel ? null : tabAt(d.bar, e.clientX);
    markUnder(d.bar, null);
    var under = d.bar.querySelector(":scope > [data-under]"); if (under) under.removeAttribute("data-under");
    d.bar.setAttribute("data-lens", "moving");
    // The press that started the drag must not also open the tab it began on.
    // The browser's own click comes straight after this, before any timer, so it is swallowed here and the
    // swallowing stops before the drop target is opened.
    function swallow(ev) { ev.preventDefault(); ev.stopPropagation(); }
    d.bar.addEventListener("click", swallow, true);
    setTimeout(function () {
      d.bar.removeEventListener("click", swallow, true);
      place();
      if (target && !target.classList.contains("active")) target.click();
    }, 0);
  }
  document.addEventListener("pointerup", function (e) { endDrag(e, false); });
  document.addEventListener("pointercancel", function (e) { endDrag(e, true); });
  document.addEventListener("dragstart", function (e) { if (e.target.closest && e.target.closest(".tabbar")) e.preventDefault(); });

  // Tab bar size on scroll. Small once you've scrolled down a little way; full size on any scroll up, near
  // the top, or when focus moves into the bar (so a keyboard user always sees the labels).
  var lastY = window.scrollY;
  function onScroll() {
    var y = window.scrollY, dy = y - lastY;
    if (Math.abs(dy) < 6) return;
    var small = y > 160 && dy > 0;
    if (small !== (root.getAttribute("data-tabbar") === "small")) {
      if (small) root.setAttribute("data-tabbar", "small"); else root.removeAttribute("data-tabbar");
      schedule();
    }
    lastY = y;
  }
  window.addEventListener("scroll", onScroll, { passive: true });
  document.addEventListener("focusin", function (e) {
    if (e.target.closest && e.target.closest(".tabbar") && root.hasAttribute("data-tabbar")) { root.removeAttribute("data-tabbar"); schedule(); }
  });

  // Decision 097: the keyboard leaves the bars partway up the screen. While the keyboard is open the page can
  // scroll further than its end, by the keyboard's height, and an installed web app on an iPhone can keep that
  // extra scroll after the keyboard closes. Everything fixed (the tab bar, the fade behind it, the top bar)
  // stays with the layout viewport, so it ends up that far up the screen, with empty space below the page.
  // Once nothing is being typed in, any scroll past the end is taken back, and a visual viewport left below
  // the layout viewport (not from pinch zoom) is folded back into the page's own scroll.
  function typing() {
    var a = document.activeElement;
    return !!a && (a.isContentEditable || /^(INPUT|TEXTAREA|SELECT)$/.test(a.tagName));
  }
  // Never while a finger is down, while the page is still moving (a scroll or the bounce at either end), or
  // while a field has focus: it waits until the page has been still for a moment and then looks again.
  var touching = false, lastMove = 0;
  document.addEventListener("touchstart", function () { touching = true; }, { passive: true, capture: true });
  document.addEventListener("touchend", function () { touching = false; }, { passive: true, capture: true });
  document.addEventListener("touchcancel", function () { touching = false; }, { passive: true, capture: true });
  window.addEventListener("scroll", function () { lastMove = Date.now(); }, { passive: true });
  function settleViewport() {
    if (typing()) return false;
    if (touching || Date.now() - lastMove < 250) { settleSoon(300); return false; }
    var vv = window.visualViewport;
    var max = Math.max(0, root.scrollHeight - window.innerHeight);
    var y = window.scrollY;
    var offset = vv && Math.abs(vv.scale - 1) < 0.01 ? vv.offsetTop : 0;
    var want = Math.min(max, y + (offset > 1 ? offset : 0));
    if (y > max + 1 || offset > 1) { window.scrollTo(window.scrollX, want); return true; }
    return false;
  }
  var settleTimer = 0;
  function settleSoon(ms) { clearTimeout(settleTimer); settleTimer = setTimeout(settleViewport, ms || 120); }
  if (window.visualViewport) window.visualViewport.addEventListener("resize", function () { settleSoon(); });
  // The keyboard takes about a quarter of a second to slide away after the field loses focus.
  document.addEventListener("focusout", function () { settleSoon(350); });
  window.addEventListener("pageshow", function () { settleSoon(); });
  window.addEventListener("orientationchange", function () { settleSoon(400); });
  window.lifehubViewport = { settle: settleViewport };

  if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", start); else start();
})();
