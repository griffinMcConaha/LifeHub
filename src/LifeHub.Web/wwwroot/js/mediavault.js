// MediaVault's browser-side behaviour. Everything here is visual and runs without a server
// round-trip: cover size, grid/list layout, and (later) the detail flip and spinning disc.

const PREFIX = "lifehub.media.";
const read = (key) => { try { return localStorage.getItem(PREFIX + key); } catch { return null; } };
const write = (key, value) => { try { localStorage.setItem(PREFIX + key, value); } catch { /* private mode */ } };

export function getLibraryPrefs() {
  return [read("group"), read("sort")];
}

export function setLibraryPrefs(group, sort) {
  write("group", group);
  write("sort", sort);
}

/**
 * Wires the cover-size slider and the grid/list buttons inside the library root.
 * Uses event delegation, so it survives Blazor re-rendering the toolbar.
 */
export function attachLibrary(selector) {
  const root = document.querySelector(selector);
  if (!root) return null;

  const applySize = (px) => {
    root.style.setProperty("--tile-size", px + "px");
    root.querySelectorAll("[data-mv-size]").forEach((s) => {
      if (s.value !== String(px)) s.value = px;
      s.setAttribute("aria-valuetext", px + " pixels");
    });
  };
  const applyView = (view) => {
    root.dataset.view = view;
    root.querySelectorAll("[data-mv-view]").forEach((b) =>
      b.setAttribute("aria-pressed", b.dataset.mvView === view ? "true" : "false"));
  };

  const size = Number(read("tileSize")) || 168;
  applySize(Math.min(260, Math.max(120, size)));
  applyView(read("view") === "list" ? "list" : "grid");

  const onInput = (e) => {
    if (!e.target.matches("[data-mv-size]")) return;
    applySize(e.target.value);
    write("tileSize", e.target.value);
  };
  const onClick = (e) => {
    const button = e.target.closest("[data-mv-view]");
    if (!button || !root.contains(button)) return;
    applyView(button.dataset.mvView);
    write("view", button.dataset.mvView);
  };
  root.addEventListener("input", onInput);
  root.addEventListener("click", onClick);

  // Blazor replaces toolbar nodes on re-render (e.g. after switching tabs); keep them in sync.
  const observer = new MutationObserver(() => {
    applySize(Number(read("tileSize")) || 168);
    applyView(root.dataset.view || "grid");
  });
  observer.observe(root, { childList: true, subtree: false });

  return {
    dispose() {
      root.removeEventListener("input", onInput);
      root.removeEventListener("click", onClick);
      observer.disconnect();
    },
  };
}
