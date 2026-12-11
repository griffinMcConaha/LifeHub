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
  const transitions = attachTileTransitions(selector);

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
      transitions?.dispose();
    },
  };
}

const reducedMotion = () => window.matchMedia("(prefers-reduced-motion: reduce)").matches;

/**
 * Detail view: Pause/Spin and Flip sleeve (pure CSS state on data attributes), plus arrow-key
 * navigation for the tab list. Reduced motion: the record slides out without animation and
 * stays still.
 */
export function attachDetail(selector) {
  const root = document.querySelector(selector);
  if (!root) return null;
  const hero = root.querySelector("[data-mv-hero]");
  if (hero && reducedMotion()) hero.dataset.spinning = "false";
  const sync = () => {
    root.querySelectorAll("[data-mv-spin]").forEach((b) => b.setAttribute("aria-pressed", hero?.dataset.spinning === "true" ? "true" : "false"));
    root.querySelectorAll("[data-mv-flip]").forEach((b) => b.setAttribute("aria-pressed", hero?.dataset.flipped === "true" ? "true" : "false"));
  };
  sync();

  const onClick = (e) => {
    const hero = root.querySelector("[data-mv-hero]");
    if (!hero) return;
    if (e.target.closest("[data-mv-spin]")) {
      hero.dataset.spinning = hero.dataset.spinning === "true" ? "false" : "true";
      sync();
    } else if (e.target.closest("[data-mv-flip]")) {
      hero.dataset.flipped = hero.dataset.flipped === "true" ? "false" : "true";
      sync();
    }
  };
  const onKey = (e) => {
    const tab = e.target.closest('[role="tab"]');
    if (!tab) return;
    const tabs = [...tab.closest('[role="tablist"]').querySelectorAll('[role="tab"]')];
    const i = tabs.indexOf(tab);
    const next = { ArrowRight: i + 1, ArrowLeft: i - 1, Home: 0, End: tabs.length - 1 }[e.key];
    if (next === undefined) return;
    e.preventDefault();
    const target = tabs[(next + tabs.length) % tabs.length];
    target.focus();
    target.click();
  };
  root.addEventListener("click", onClick);
  root.addEventListener("keydown", onKey);

  // Move focus to the title so screen readers announce the new page.
  root.querySelector("[data-mv-title]")?.focus({ preventScroll: true });

  return {
    dispose() {
      root.removeEventListener("click", onClick);
      root.removeEventListener("keydown", onKey);
    },
  };
}

/**
 * Library → detail: the clicked cover grows into the detail hero using the View Transitions API
 * where the browser has it. Everywhere else (or with reduced motion) it's a normal navigation.
 */
export function attachTileTransitions(selector) {
  const root = document.querySelector(selector);
  if (!root || !document.startViewTransition) return null;
  const onClick = (e) => {
    const link = e.target.closest(".tile-link");
    if (!link || e.defaultPrevented || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) return;
    if (reducedMotion() || !window.Blazor?.navigateTo) return;
    e.preventDefault();
    e.stopPropagation();
    const cover = link.querySelector(".cover");
    if (cover) cover.style.viewTransitionName = "mv-cover";
    const href = link.getAttribute("href");
    document.startViewTransition(() => new Promise((resolve) => {
      const done = () => { observer.disconnect(); clearTimeout(timer); resolve(); };
      const observer = new MutationObserver(() => {
        const hero = document.querySelector("[data-mv-hero] .hero-cover");
        if (hero) { hero.style.viewTransitionName = "mv-cover"; done(); }
      });
      const timer = setTimeout(done, 1200);
      observer.observe(document.body, { childList: true, subtree: true });
      window.Blazor.navigateTo(href);
    })).finished.finally(() => {
      document.querySelectorAll("[style*='view-transition-name']").forEach((el) => { el.style.viewTransitionName = ""; });
    });
  };
  root.addEventListener("click", onClick, true);
  return { dispose() { root.removeEventListener("click", onClick, true); } };
}

// ---------- Barcode scanning (decoded on the device; the camera image never leaves it) ----------
let zxingLoading;
function loadZxing() {
  if (window.ZXing) return Promise.resolve(window.ZXing);
  zxingLoading ??= new Promise((resolve, reject) => {
    const s = document.createElement("script");
    s.src = "/lib/zxing/zxing-library-0.21.3.min.js";
    s.onload = () => resolve(window.ZXing);
    s.onerror = () => reject(new Error("Scanner library failed to load"));
    document.head.appendChild(s);
  });
  return zxingLoading;
}

/**
 * Starts the camera in the given <video> and reports the first barcode read.
 * Returns a handle with stop(), or throws a message the UI can show.
 */
export async function startScanner(video, dotnetRef) {
  if (!navigator.mediaDevices?.getUserMedia) {
    throw new Error("This browser can't use the camera here. Type the barcode instead.");
  }
  const ZXing = await loadZxing();
  const hints = new Map();
  hints.set(ZXing.DecodeHintType.POSSIBLE_FORMATS, [
    ZXing.BarcodeFormat.EAN_13, ZXing.BarcodeFormat.UPC_A, ZXing.BarcodeFormat.EAN_8, ZXing.BarcodeFormat.UPC_E,
  ]);
  const reader = new ZXing.BrowserMultiFormatReader(hints, 300);
  let done = false;
  const stop = () => { done = true; try { reader.reset(); } catch { /* already stopped */ } };
  try {
    await reader.decodeFromConstraints({ video: { facingMode: "environment" } }, video, (result) => {
      if (!result || done) return;
      stop();
      if (navigator.vibrate) navigator.vibrate(40);
      dotnetRef.invokeMethodAsync("OnBarcode", result.getText());
    });
  } catch (e) {
    stop();
    const denied = e && (e.name === "NotAllowedError" || e.name === "SecurityError");
    throw new Error(denied ? "Camera permission was refused. Allow it in the browser, or type the barcode." : "The camera couldn't be started. Type the barcode instead.");
  }
  return { stop };
}

// ---------- Barcode from a still photo (also decoded on the device) ----------
const imageBitmapOf = async (file) => {
  if (window.createImageBitmap) {
    try { return await createImageBitmap(file, { imageOrientation: "from-image" }); } catch { /* fall back below */ }
  }
  const url = URL.createObjectURL(file);
  try {
    const img = new Image();
    img.src = url;
    await img.decode();
    return img;
  } finally {
    URL.revokeObjectURL(url);
  }
};

/** Tries one scale and rotation of the image; returns the digits or null. */
function decodeAt(ZXing, image, maxSide, quarterTurns, hints) {
  const w = image.width, h = image.height;
  const scale = Math.min(1, maxSide / Math.max(w, h));
  const sw = Math.round(w * scale), sh = Math.round(h * scale);
  const canvas = document.createElement("canvas");
  const turned = quarterTurns % 2 === 1;
  canvas.width = turned ? sh : sw;
  canvas.height = turned ? sw : sh;
  const ctx = canvas.getContext("2d", { willReadFrequently: true });
  ctx.translate(canvas.width / 2, canvas.height / 2);
  ctx.rotate((quarterTurns * Math.PI) / 2);
  ctx.drawImage(image, -sw / 2, -sh / 2, sw, sh);
  try {
    const source = new ZXing.HTMLCanvasElementLuminanceSource(canvas);
    const bitmap = new ZXing.BinaryBitmap(new ZXing.HybridBinarizer(source));
    const reader = new ZXing.MultiFormatReader();
    return reader.decode(bitmap, hints).getText();
  } catch {
    return null;
  }
}

/**
 * Reads an EAN/UPC barcode from the photo chosen in a file input, on this device. Tries a few
 * sizes and both orientations, since barcodes on sleeves are often printed sideways. Returns the
 * digits, or null when there's no readable barcode in the photo.
 */
export async function readBarcodeFromInput(input, index) {
  const file = input?.files?.[index ?? 0];
  if (!file) return null;
  const ZXing = await loadZxing();
  const hints = new Map();
  hints.set(ZXing.DecodeHintType.POSSIBLE_FORMATS, [
    ZXing.BarcodeFormat.EAN_13, ZXing.BarcodeFormat.UPC_A, ZXing.BarcodeFormat.EAN_8, ZXing.BarcodeFormat.UPC_E,
  ]);
  hints.set(ZXing.DecodeHintType.TRY_HARDER, true);
  let image;
  try { image = await imageBitmapOf(file); } catch { return null; }
  for (const maxSide of [1600, 1000, 2600, 4200]) {
    for (const turns of [0, 1]) {
      const text = decodeAt(ZXing, image, maxSide, turns, hints);
      if (text) {
        image.close?.();
        return text;
      }
    }
  }
  image.close?.();
  return null;
}
