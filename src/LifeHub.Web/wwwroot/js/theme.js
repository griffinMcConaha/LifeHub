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
})();
