// Applies the light or dark token set before first paint (loaded in <head>, not deferred).
// The choice lives in localStorage as "lifehub.theme": "system" (default), "light" or "dark".
// "system" follows the device and keeps following it when the device switches.
(function () {
  "use strict";
  var KEY = "lifehub.theme";
  var root = document.documentElement;
  var media = window.matchMedia ? window.matchMedia("(prefers-color-scheme: light)") : null;

  function read() {
    try {
      var v = localStorage.getItem(KEY);
      return v === "light" || v === "dark" ? v : "system";
    } catch (e) { return "system"; }
  }

  function apply() {
    var choice = read();
    var theme = choice === "system" ? (media && media.matches ? "light" : "dark") : choice;
    root.setAttribute("data-theme", theme);
    var bar = getComputedStyle(root).getPropertyValue("--shell-theme-color").trim();
    var meta = document.querySelector('meta[name="theme-color"]');
    if (meta && bar) meta.setAttribute("content", bar);
    // Decision 100: an installed iPhone app reads this when it opens. Translucent lets the dark page run up
    // behind the clock (its text is white); light mode keeps a plain bar so the clock stays dark and readable.
    var status = document.querySelector('meta[name="apple-mobile-web-app-status-bar-style"]');
    if (status) status.setAttribute("content", theme === "light" ? "default" : "black-translucent");
    return theme;
  }

  function set(choice) {
    try {
      if (choice === "light" || choice === "dark") localStorage.setItem(KEY, choice);
      else localStorage.removeItem(KEY);
    } catch (e) { /* private mode: applies for this page only */ }
    return apply();
  }

  if (media) {
    if (media.addEventListener) media.addEventListener("change", apply);
    else if (media.addListener) media.addListener(apply);
  }
  // Other tabs and the installed app pick up a change made in Settings.
  window.addEventListener("storage", function (e) { if (e.key === KEY) apply(); });

  window.lifehubTheme = { get: read, set: set, apply: apply };
  apply();

  // Decision 090: cards are solid (the default, as Apple's guidance has it) or glass. Stored per browser as
  // "lifehub.cards"; glass.css reads data-cards on <html>.
  var CARDS = "lifehub.cards";
  function readCards() {
    try { return localStorage.getItem(CARDS) === "glass" ? "glass" : "solid"; } catch (e) { return "solid"; }
  }
  function applyCards() {
    if (readCards() === "glass") root.setAttribute("data-cards", "glass"); else root.removeAttribute("data-cards");
  }
  function setCards(choice) {
    try {
      if (choice === "glass") localStorage.setItem(CARDS, "glass"); else localStorage.removeItem(CARDS);
    } catch (e) { /* private mode: applies for this page only */ }
    if (choice === "glass") root.setAttribute("data-cards", "glass"); else root.removeAttribute("data-cards");
    return choice === "glass" ? "glass" : "solid";
  }
  window.addEventListener("storage", function (e) { if (e.key === CARDS) applyCards(); });
  window.lifehubCards = { get: readCards, set: setCards };
  applyCards();

  // Decision 088: like an iPhone navigation bar, the phone's top bar shows the page's small title only once
  // the big title has scrolled up under it. CSS reads data-scrolled; nothing else changes on scroll.
  var scrolled = false;
  function onScroll() {
    var now = window.scrollY > 48;
    if (now !== scrolled) { scrolled = now; root.toggleAttribute("data-scrolled", now); }
  }
  window.addEventListener("scroll", onScroll, { passive: true });
  onScroll();
})();
