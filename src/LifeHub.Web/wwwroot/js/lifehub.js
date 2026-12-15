// Shell behaviour that must not cost a server round-trip: hotkeys, focus trapping,
// persisted sidebar state and palette keyboard handling.

const traps = new WeakMap();

export function registerHotkeys(dotnetRef) {
  const handler = (e) => {
    const key = e.key?.toLowerCase();
    if ((e.ctrlKey || e.metaKey) && key === "k") {
      e.preventDefault();
      dotnetRef.invokeMethodAsync("OpenPalette");
    } else if (e.altKey && !e.ctrlKey && !e.metaKey && e.code === "KeyN") {
      e.preventDefault();
      dotnetRef.invokeMethodAsync("OpenOverlay", "QuickAdd");
    } else if (e.altKey && !e.ctrlKey && !e.metaKey && e.code === "KeyA") {
      e.preventDefault();
      dotnetRef.invokeMethodAsync("OpenOverlay", "Ask");
    } else if (e.altKey && !e.ctrlKey && !e.metaKey && e.code === "KeyP") {
      e.preventDefault();
      dotnetRef.invokeMethodAsync("OpenOverlay", "PlayedThis");
    }
  };
  document.addEventListener("keydown", handler);
  return { dispose: () => document.removeEventListener("keydown", handler) };
}

/** Keeps a chat scrolled to its newest message. */
export function scrollToEnd(el) {
  if (el) el.scrollTop = el.scrollHeight;
}

export function isMac() {
  return /Mac|iPhone|iPad/.test(navigator.platform || navigator.userAgent);
}

export function getSidebarCollapsed() {
  return localStorage.getItem("lifehub.sidebarCollapsed") === "true";
}

export function setSidebarCollapsed(value) {
  localStorage.setItem("lifehub.sidebarCollapsed", value ? "true" : "false");
}

export function getPreference(key) { return localStorage.getItem("lifehub." + key); }
export function setPreference(key, value) { localStorage.setItem("lifehub." + key, value); }

/** Keeps Tab focus inside a dialog, closes on Escape, restores focus on release. */
export function trapFocus(container, dotnetRef) {
  if (!container) return;
  const previous = document.activeElement;
  const selector = 'a[href],button:not([disabled]),input:not([disabled]),select,textarea,[tabindex]:not([tabindex="-1"])';
  const onKey = (e) => {
    if (e.key === "Escape") {
      e.preventDefault();
      dotnetRef?.invokeMethodAsync("RequestClose");
      return;
    }
    if (e.key !== "Tab") return;
    const items = [...container.querySelectorAll(selector)].filter(el => el.offsetParent !== null);
    if (items.length === 0) { e.preventDefault(); return; }
    const first = items[0], last = items[items.length - 1];
    if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last.focus(); }
    else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first.focus(); }
  };
  container.addEventListener("keydown", onKey);
  const autofocus = container.querySelector("[autofocus]") || container.querySelector(selector);
  autofocus?.focus();
  traps.set(container, { onKey, previous });
}

export function releaseFocus(container) {
  const t = container && traps.get(container);
  if (!t) return;
  container.removeEventListener("keydown", t.onKey);
  traps.delete(container);
  if (t.previous && document.contains(t.previous)) t.previous.focus();
}

/** Palette input: arrows/Enter/Escape go to .NET without moving the caret. */
export function attachPalette(input, dotnetRef) {
  if (!input) return;
  const onKey = (e) => {
    if (["ArrowDown", "ArrowUp", "Enter", "Escape"].includes(e.key)) {
      e.preventDefault();
      dotnetRef.invokeMethodAsync("OnPaletteKey", e.key);
    } else if (e.key === "Tab") {
      e.preventDefault(); // the palette has one focusable control; options use aria-activedescendant
    }
  };
  input.addEventListener("keydown", onKey);
  input.focus();
  input._lifehubKey = onKey;
}

export function scrollOptionIntoView(id) {
  document.getElementById(id)?.scrollIntoView({ block: "nearest" });
}

export function focusElement(selectorOrElement) {
  const el = typeof selectorOrElement === "string" ? document.querySelector(selectorOrElement) : selectorOrElement;
  el?.focus();
}

export function prefersReducedMotion() {
  return window.matchMedia("(prefers-reduced-motion: reduce)").matches;
}
