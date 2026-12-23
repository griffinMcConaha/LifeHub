// Motion for the glass controls (decision 090). Two things, both cosmetic; without this script the controls
// still work and still show which item is selected.
//  1. The sliding lens. For each track (the phone's tab bar, a section's tab row, a segmented control) it
//     measures the selected item and sets --lens-x/-y/-w/-h on the track, which glass.css draws as one lens
//     that slides when the selection moves. Blazor re-renders these, so a MutationObserver re-measures.
//  2. The phone's tab bar shrinks while scrolling down and grows back on scrolling up (data-tabbar="small").
//  3. Decision 094: the tab bar's lens takes the selected tab's colour, and a finger can drag it to a tab.
//  6. Decision 099: a section's tab row carries over from page to page, so its lens slides to the tapped tab at
//     once instead of the row appearing again with the lens already in place.
//  4. Decision 097: after the iPhone's keyboard closes, the page is put back inside its own end, so the fixed
//     bars come back to the top and bottom of the screen.
//  5. Decision 098: a sheet with a handle closes when it's pulled down.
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
        // A tapped section tab whose page is still on its way keeps the lens.
        var sel = track.querySelector(":scope > .page-tab[data-pending]") || track.querySelector(":scope > " + TRACKS[t][1].split(", ").join(", :scope > "));
        if (sel) watch(sel);
        if (!sel || sel.offsetWidth === 0) { track.removeAttribute("data-lens"); continue; }
        if (track.getAttribute("data-lens") === "dragging") continue;
        var s = track.style;
        // Decision 099: each page draws its own tab row, so a page change brings a new row. It starts where the
        // last row's lens was, and from the same sideways scroll, and then slides to the new tab.
        if (!track.hasAttribute("data-lens") && carry && carry.key === keyOf(track) && Date.now() - carry.at < 4000) {
          var c = carry; carry = null;
          track.scrollLeft = c.scroll;
          // Decision 102: on a phone talking to a real server the next page can take a few hundred
          // milliseconds, while the old row's lens was already sliding. So the new row picks the slide up
          // where it had got to by now, and finishes it in the time that's left, instead of starting again
          // from the old tab or jumping straight to the new one.
          var LENS_MS = 460, gone = Date.now() - c.at;
          var p = c.to ? Math.min(1, gone / LENS_MS) : 0, e = 1 - Math.pow(1 - p, 3);
          var from = c.to ? { x: c.x + (c.to.x - c.x) * e, y: c.y + (c.to.y - c.y) * e, w: c.w + (c.to.w - c.w) * e, h: c.h + (c.to.h - c.h) * e } : c;
          // Decision 102: the rest of the slide runs on the browser's own animation engine, started right here
          // before the new page is first painted. A phone can be busy for a few hundred milliseconds putting the
          // new page together; a slide driven from the page's script pauses for that and shows as a jump, while
          // this one keeps moving and is timed from now.
          var to = { x: sel.offsetLeft, y: sel.offsetTop, w: sel.offsetWidth, h: sel.offsetHeight };
          slideLens(track, from, to, p >= 1 ? 0 : Math.max(160, LENS_MS - gone));
          var ctint = getComputedStyle(sel).getPropertyValue("--tab-color").trim();
          if (ctint) s.setProperty("--lens-tint", ctint); else s.removeProperty("--lens-tint");
          track.__shown = sel;
          revealTab(track, false);
          continue;
        }
        s.setProperty("--lens-x", sel.offsetLeft + "px");
        s.setProperty("--lens-y", sel.offsetTop + "px");
        s.setProperty("--lens-w", sel.offsetWidth + "px");
        s.setProperty("--lens-h", sel.offsetHeight + "px");
        // Decision 094: the lens takes the selected tab's own colour, and blends to the next as it slides.
        var tint = getComputedStyle(sel).getPropertyValue("--tab-color").trim();
        if (tint) s.setProperty("--lens-tint", tint); else s.removeProperty("--lens-tint");
        // Decision 102: a section's tab row that scrolls sideways shows its current tab, whenever a page opens
        // or the current tab changes, instead of keeping wherever the last page's row was scrolled to.
        if (track.classList.contains("page-tabs") && track.__shown !== sel && !sel.hasAttribute("data-pending")) {
          var first = !track.__shown; track.__shown = sel;
          revealTab(track, first);
        }
        // Placed without a slide the first time, then it slides on every change after.
        if (!track.hasAttribute("data-lens")) {
          track.setAttribute("data-lens", "still");
          (function (el) { requestAnimationFrame(function () { requestAnimationFrame(function () { if (el.getAttribute("data-lens") === "still") el.setAttribute("data-lens", "moving"); }); }); })(track);
        }
      }
    }
  }

  // Decision 099: where a section's tab row's lens is, carried from the row a page change takes away to the row
  // the next page brings. A tap on a tab moves the lens there straight away, before the next page arrives.
  var carry = null;
  // Slide a track's lens from one place to another with the Web Animations API, which a browser can run on its
  // own while the page's script is busy. The lens's resting place is set straight away (data-lens "still", so
  // the CSS transition stays out of the way); the animation shows the way there and then hands back.
  function slideLens(track, from, to, ms) {
    var st = track.style;
    track.setAttribute("data-lens", "still");
    st.setProperty("--lens-x", to.x + "px"); st.setProperty("--lens-y", to.y + "px");
    st.setProperty("--lens-w", to.w + "px"); st.setProperty("--lens-h", to.h + "px");
    var reduce = window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    var back = function () { if (track.getAttribute("data-lens") === "still") track.setAttribute("data-lens", "moving"); };
    if (!ms || reduce || !track.animate) { requestAnimationFrame(function () { requestAnimationFrame(back); }); return; }
    try {
      if (track.__slide) track.__slide.cancel();
      var anim = track.animate([
        { transform: "translate(" + from.x + "px, " + from.y + "px)", width: from.w + "px", height: from.h + "px" },
        { transform: "translate(" + to.x + "px, " + to.y + "px)", width: to.w + "px", height: to.h + "px" }
      ], { duration: ms, easing: "cubic-bezier(.32, 1.32, .44, 1)", pseudoElement: "::before" });
      track.__slide = anim;
      anim.onfinish = function () { if (track.__slide === anim) { track.__slide = null; back(); } };
      anim.oncancel = function () { if (track.__slide === anim) track.__slide = null; };
    } catch (e) { back(); }
  }
  function keyOf(track) { return track.className.split(" ")[0] + "|" + (track.getAttribute("aria-label") || ""); }
  function lensOf(track) {
    var st = track.style;
    return { key: keyOf(track), x: parseFloat(st.getPropertyValue("--lens-x")) || 0, y: parseFloat(st.getPropertyValue("--lens-y")) || 0,
             w: parseFloat(st.getPropertyValue("--lens-w")) || 0, h: parseFloat(st.getPropertyValue("--lens-h")) || 0, scroll: track.scrollLeft, at: Date.now() };
  }
  function revealTab(track, now) {
    var sel = track.querySelector(':scope > .page-tab[data-pending]') || track.querySelector(':scope > .page-tab[aria-current="page"]');
    if (!sel || track.scrollWidth <= track.clientWidth) return;
    // Only when the tab isn't fully in view already: then it is brought to the middle of the row.
    var pad = 12, x = sel.offsetLeft - track.scrollLeft;
    if (x >= pad && x + sel.offsetWidth <= track.clientWidth - pad) return;
    var still = now || (window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches);
    var left = sel.offsetLeft - (track.clientWidth - sel.offsetWidth) / 2;
    track.scrollTo({ left: Math.max(0, Math.min(track.scrollWidth - track.clientWidth, left)), behavior: still ? "auto" : "smooth" });
  }
  document.addEventListener("click", function (e) {
    if (e.defaultPrevented || e.button > 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) return;
    var tab = e.target.closest && e.target.closest(".page-tabs > .page-tab");
    if (!tab || tab.getAttribute("aria-current") === "page") return;
    var track = tab.parentElement;
    if (!track.hasAttribute("data-lens")) return;
    // The row the next page brings starts from here, where the lens was before the tap, and knows where it
    // was going and since when, so it can carry on from the same point of the slide.
    carry = lensOf(track);
    carry.to = { x: tab.offsetLeft, y: tab.offsetTop, w: tab.offsetWidth, h: tab.offsetHeight };
    var old = track.querySelector(":scope > [data-pending]"); if (old) old.removeAttribute("data-pending");
    tab.setAttribute("data-pending", "");
    slideLens(track, { x: carry.x, y: carry.y, w: carry.w, h: carry.h }, carry.to, 460);
  }, true);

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
        // Decision 099: a page change's new tab row is placed before it is first painted, so it never shows
        // the lens on the new tab for a frame before sliding there.
        if (carry) { place(); return; }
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

  // Decision 101: while the bar shrinks or grows, its highlight follows it frame by frame (the size watcher
  // measures it again on every frame) instead of sliding on its own slower curve, so the bar, the tabs and the
  // highlight change size as one piece. It slides as usual again once the bar has settled.
  var settle = 0;
  function resizing() {
    var bar = document.querySelector(".tabbar");
    if (!bar || !bar.hasAttribute("data-lens") || bar.getAttribute("data-lens") === "dragging") return;
    bar.setAttribute("data-lens", "still");
    clearTimeout(settle);
    settle = setTimeout(function () { if (bar.getAttribute("data-lens") === "still") bar.setAttribute("data-lens", "moving"); schedule(); }, 380);
  }

  // Tab bar size on scroll. Small once you've scrolled down a little way; full size on any scroll up, near
  // the top, or when focus moves into the bar (so a keyboard user always sees the labels).
  var lastY = window.scrollY;
  function onScroll() {
    var y = window.scrollY, dy = y - lastY;
    if (Math.abs(dy) < 6) return;
    var small = y > 160 && dy > 0;
    if (small !== (root.getAttribute("data-tabbar") === "small")) {
      resizing();
      if (small) root.setAttribute("data-tabbar", "small"); else root.removeAttribute("data-tabbar");
      schedule();
    }
    lastY = y;
  }
  window.addEventListener("scroll", onScroll, { passive: true });
  document.addEventListener("focusin", function (e) {
    if (e.target.closest && e.target.closest(".tabbar") && root.hasAttribute("data-tabbar")) { resizing(); root.removeAttribute("data-tabbar"); schedule(); }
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
  // Decision 098: pull a sheet down to close it, as on an iPhone. Every sheet comes from Shared/Sheet.razor and
  // shows a handle, but none had the swipe. Pulling down on the handle or the title moves the sheet with the
  // finger, and so does pulling down on the content once the sheet is scrolled to its top; otherwise the content
  // scrolls as usual. Let go far enough down, or with a quick flick, and the sheet slides away and closes
  // through its own Close button, so focus goes back where it came from; let go early and it springs back.
  // Touch only: a mouse or a keyboard still uses the X, the backdrop or Escape.
  var pull = null;
  function sheetOf(t) { return t && t.closest ? t.closest(".sheet") : null; }
  // True when everything that could scroll between the finger and the sheet is at its top.
  function atTop(el, sheet) {
    for (; el && el !== sheet.parentElement; el = el.parentElement) {
      if (el.scrollTop > 0) return false;
      if (el === sheet) break;
    }
    return true;
  }
  document.addEventListener("touchstart", function (e) {
    if (e.touches.length !== 1) { pull = null; return; }
    var sheet = sheetOf(e.target);
    if (!sheet || !sheet.querySelector(".sheet-handle") || getComputedStyle(sheet.querySelector(".sheet-handle")).display === "none") return;
    var onTop = !!(e.target.closest(".sheet-handle, .sheet-header") && !e.target.closest("button, a, input, textarea, select"));
    // A field or a sideways scroller inside the sheet keeps its own gestures.
    if (!onTop && e.target.closest("input, textarea, select, [contenteditable]")) return;
    var t = e.touches[0];
    pull = { sheet: sheet, target: e.target, x0: t.clientX, y0: t.clientY, t0: Date.now(), onTop: onTop, dy: 0, active: false, last: t.clientY, lastT: Date.now(), v: 0 };
  }, { passive: true });
  document.addEventListener("touchmove", function (e) {
    if (!pull) return;
    var t = e.touches[0], dx = t.clientX - pull.x0, dy = t.clientY - pull.y0, now = Date.now();
    if (!pull.active) {
      if (Math.abs(dy) < 8 && Math.abs(dx) < 8) return;
      // Only a downward pull that is mostly vertical, and on the content only from the very top.
      if (dy <= 0 || Math.abs(dx) > Math.abs(dy) || (!pull.onTop && !atTop(pull.target, pull.sheet))) { pull = null; return; }
      pull.active = true; pull.y0 = t.clientY; dy = 0;
      pull.sheet.style.transition = "none";
      pull.sheet.setAttribute("data-pulling", "");
    }
    e.preventDefault(); // the page and the sheet don't scroll or bounce while it's being pulled
    pull.dy = Math.max(0, dy);
    var dt = Math.max(1, now - pull.lastT); pull.v = (t.clientY - pull.last) / dt; pull.last = t.clientY; pull.lastT = now;
    pull.sheet.style.transform = "translateY(" + pull.dy + "px)";
    var bd = pull.sheet.previousElementSibling;
    if (bd && bd.classList.contains("sheet-backdrop")) bd.style.opacity = String(Math.max(0.2, 1 - pull.dy / (pull.sheet.offsetHeight || 1)));
  }, { passive: false });
  function endPull(cancel) {
    var p = pull; pull = null;
    if (!p || !p.active) return;
    var sheet = p.sheet, bd = sheet.previousElementSibling;
    var still = window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    var close = !cancel && (p.dy > Math.min(140, sheet.offsetHeight * 0.3) || (p.v > 0.6 && p.dy > 24));
    sheet.removeAttribute("data-pulling");
    sheet.style.transition = still ? "none" : "transform 220ms cubic-bezier(.2, .8, .2, 1)";
    if (bd && bd.classList.contains("sheet-backdrop")) { bd.style.transition = sheet.style.transition.replace("transform", "opacity"); bd.style.opacity = close ? "0" : ""; }
    if (!close) { sheet.style.transform = ""; return; }
    sheet.style.transform = "translateY(" + (sheet.offsetHeight + 40) + "px)";
    var btn = sheet.querySelector(".sheet-header button[aria-label='Close']");
    setTimeout(function () { if (btn && document.contains(btn)) btn.click(); else { sheet.style.transform = ""; if (bd) bd.style.opacity = ""; } }, still ? 0 : 200);
  }
  document.addEventListener("touchend", function () { endPull(false); });
  document.addEventListener("touchcancel", function () { endPull(true); });

  if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", start); else start();
})();
