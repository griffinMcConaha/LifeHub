// Motion for the glass controls (decision 090). Two things, both cosmetic; without this script the controls
// still work and still show which item is selected.
//  1. The sliding lens. For each track (the phone's tab bar, a section's tab row, a segmented control) it
//     measures the selected item and sets --lens-x/-y/-w/-h on the track, which glass.css draws as one lens
//     that slides when the selection moves. Blazor re-renders these, so a MutationObserver re-measures.
//  2. The phone's tab bar shrinks while scrolling down and grows back on scrolling up (data-tabbar="small").
(function () {
  "use strict";
  var root = document.documentElement;
  var TRACKS = [
    [".tabbar", ".tab-link.active"],
    [".page-tabs", '.page-tab[aria-current="page"]'],
    [".fin-seg, .cv-seg, .segmented", '.btn[aria-pressed="true"], .btn[aria-current="page"]']
  ];

  function place() {
    for (var t = 0; t < TRACKS.length; t++) {
      var tracks = document.querySelectorAll(TRACKS[t][0]);
      for (var i = 0; i < tracks.length; i++) {
        var track = tracks[i];
        var sel = track.querySelector(":scope > " + TRACKS[t][1].split(", ").join(", :scope > "));
        if (!sel || sel.offsetWidth === 0) { track.removeAttribute("data-lens"); continue; }
        var s = track.style;
        s.setProperty("--lens-x", sel.offsetLeft + "px");
        s.setProperty("--lens-y", sel.offsetTop + "px");
        s.setProperty("--lens-w", sel.offsetWidth + "px");
        s.setProperty("--lens-h", sel.offsetHeight + "px");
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

  // Tab bar size on scroll. Small once you've scrolled down a little way; full size on any scroll up, near
  // the top, or when focus moves into the bar (so a keyboard user always sees the labels).
  var lastY = window.scrollY;
  function onScroll() {
    var y = window.scrollY, dy = y - lastY;
    if (Math.abs(dy) < 6) return;
    var small = y > 160 && dy > 0;
    if (small !== (root.getAttribute("data-tabbar") === "small")) {
      if (small) root.setAttribute("data-tabbar", "small"); else root.removeAttribute("data-tabbar");
    }
    lastY = y;
  }
  window.addEventListener("scroll", onScroll, { passive: true });
  document.addEventListener("focusin", function (e) {
    if (e.target.closest && e.target.closest(".tabbar")) root.removeAttribute("data-tabbar");
  });

  if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", start); else start();
})();
