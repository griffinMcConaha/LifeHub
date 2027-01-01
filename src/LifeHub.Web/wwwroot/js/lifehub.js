// Shell behaviour that must not cost a server round-trip: hotkeys, focus trapping,
// persisted sidebar state and palette keyboard handling.

const traps = new Map(); // sheet id → its trap; entries go when the sheet closes

const TYPED_IN = 'textarea, [contenteditable]:not([contenteditable="false"]), input:not([type=checkbox], [type=radio], [type=button], [type=submit], [type=file], [type=range], [type=color])';

/** On a Mac, Option with a letter types a character (Option+A is å), which belongs to the field being typed in. */
function typesCharacter(e) {
  return e.code !== `Key${e.key?.toUpperCase()}` && !!e.target?.closest?.(TYPED_IN);
}

/** Escape closes the bell's list, wherever focus is, and leaves focus on the bell. */
function closeNotifications(e, dotnetRef) {
  const bell = document.querySelector('[aria-controls="notifications-panel"][aria-expanded="true"]');
  if (!bell) return;
  e.preventDefault();
  bell.focus();
  dotnetRef.invokeMethodAsync("CloseNotifications");
}

export function registerHotkeys(dotnetRef) {
  let closingNotifications = false;
  const outsideNotifications = (e) => {
    const panel = document.getElementById("notifications-panel");
    const bell = document.querySelector('[aria-controls="notifications-panel"]');
    if (!panel || closingNotifications || panel.contains(e.target) || bell?.contains(e.target)) return;
    // Do not prevent the outside action or move focus: a tap on another control still activates it.
    closingNotifications = true;
    dotnetRef.invokeMethodAsync("CloseNotifications").catch(() => {}).finally(() => { closingNotifications = false; });
  };
  const handler = (e) => {
    if (e.defaultPrevented) return;
    if (e.key === "Escape") return closeNotifications(e, dotnetRef);
    if (e.altKey && typesCharacter(e)) return;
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
  document.addEventListener("pointerdown", outsideNotifications, true);
  document.addEventListener("click", outsideNotifications, true);
  return { dispose: () => {
    document.removeEventListener("keydown", handler);
    document.removeEventListener("pointerdown", outsideNotifications, true);
    document.removeEventListener("click", outsideNotifications, true);
  } };
}

/** Keeps a chat scrolled to its newest message. */
export function scrollToEnd(el) {
  if (el) el.scrollTop = el.scrollHeight;
}

export function getSidebarCollapsed() {
  return localStorage.getItem("lifehub.sidebarCollapsed") === "true";
}

export function setSidebarCollapsed(value) {
  localStorage.setItem("lifehub.sidebarCollapsed", value ? "true" : "false");
}

/**
 * Keeps Tab inside an open sheet, closes it on Escape, and remembers what had focus before.
 * `key` names the sheet, because by the time it closes Blazor has removed its element.
 */
export function trapFocus(container, dotnetRef, key) {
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
  traps.set(key ?? container, { container, onKey, previous });
}

/**
 * Undoes trapFocus and gives focus back to what had it, such as the button that opened the sheet. When focus
 * has already moved on (a link in the sheet went to a page that focused its heading), it is left there.
 */
export function releaseFocus(key) {
  const t = key && traps.get(key);
  if (!t) return;
  t.container.removeEventListener("keydown", t.onKey);
  traps.delete(key);
  const lost = !document.activeElement || document.activeElement === document.body || !document.contains(document.activeElement) || t.container.contains(document.activeElement);
  if (lost && t.previous && document.contains(t.previous)) t.previous.focus();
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

/**
 * Swipe a row aside to clear it (notifications). Rows carry data-swipe-dismiss; the swipe ends by
 * clicking the row's own [data-swipe-action] button, so a tap on that button does the same thing
 * for anyone who can't swipe. Vertical scrolling is left alone.
 */
export function attachSwipeDismiss(container) {
  if (!container) return null;
  let row = null, startX = 0, startY = 0, dx = 0, horizontal = null;
  const reset = (el) => { el.style.transition = "transform .2s ease, opacity .2s ease"; el.style.transform = ""; el.style.opacity = ""; };
  const onDown = (e) => {
    row = e.target.closest("[data-swipe-dismiss]");
    if (!row || e.target.closest("[data-swipe-action]")) { row = null; return; }
    startX = e.clientX; startY = e.clientY; dx = 0; horizontal = null;
    row.style.transition = "none";
    try { row.setPointerCapture(e.pointerId); } catch { /* not supported */ }
  };
  const onMove = (e) => {
    if (!row) return;
    const x = e.clientX - startX, y = e.clientY - startY;
    if (horizontal === null && (Math.abs(x) > 8 || Math.abs(y) > 8)) horizontal = Math.abs(x) > Math.abs(y);
    if (!horizontal) return;
    dx = x;
    row.style.transform = `translateX(${dx}px)`;
    row.style.opacity = String(Math.max(0.2, 1 - Math.abs(dx) / 240));
  };
  const onUp = () => {
    if (!row) return;
    const el = row; row = null;
    if (horizontal && Math.abs(dx) > 90) {
      el.style.transition = "transform .18s ease, opacity .18s ease";
      el.style.transform = `translateX(${dx > 0 ? 120 : -120}%)`;
      el.style.opacity = "0";
      swallowNextClick(el);
      setTimeout(() => el.querySelector("[data-swipe-action]")?.click(), 170);
    } else {
      if (horizontal) swallowNextClick(el);
      reset(el);
    }
  };
  // The click a drag ends with must not open the link; only that one, right after the drag.
  const swallowNextClick = (el) => {
    const block = (ev) => { if (ev.isTrusted) { ev.preventDefault(); ev.stopPropagation(); } };
    el.addEventListener("click", block, { capture: true, once: true });
    setTimeout(() => el.removeEventListener("click", block, { capture: true }), 350);
  };
  container.addEventListener("pointerdown", onDown);
  container.addEventListener("pointermove", onMove);
  container.addEventListener("pointerup", onUp);
  container.addEventListener("pointercancel", onUp);
  return {
    dispose() {
      container.removeEventListener("pointerdown", onDown);
      container.removeEventListener("pointermove", onMove);
      container.removeEventListener("pointerup", onUp);
      container.removeEventListener("pointercancel", onUp);
    },
  };
}
