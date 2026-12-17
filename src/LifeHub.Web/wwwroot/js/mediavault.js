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

  // The library sends the first page of tiles; press "Show more" as it nears the screen so
  // scrolling feels endless. The button stays for keyboard and screen reader users.
  let watched = null;
  const more = "IntersectionObserver" in window
    ? new IntersectionObserver((entries) => {
        for (const entry of entries) {
          const button = entry.isIntersecting && entry.target.querySelector("button");
          if (!button) continue;
          button.click();
          // Watch again once the next page is in, in case the button is still on screen.
          more.unobserve(entry.target);
          setTimeout(() => { if (watched === entry.target) more.observe(entry.target); }, 300);
        }
      }, { rootMargin: "800px 0px" })
    : null;
  const watchMore = () => {
    const sentinel = root.querySelector("[data-mv-more]");
    if (!more || sentinel === watched) return;
    if (watched) more.unobserve(watched);
    watched = sentinel;
    if (sentinel) more.observe(sentinel);
  };
  watchMore();

  // Blazor replaces toolbar nodes on re-render (e.g. after switching tabs); keep them in sync.
  const observer = new MutationObserver(() => {
    applySize(Number(read("tileSize")) || 168);
    applyView(root.dataset.view || "grid");
    watchMore();
  });
  observer.observe(root, { childList: true, subtree: false });

  return {
    dispose() {
      root.removeEventListener("input", onInput);
      root.removeEventListener("click", onClick);
      observer.disconnect();
      more?.disconnect();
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

/** Retail barcodes only: EAN/UPC are what records, CDs, books, films and games carry. */
const RETAIL_FORMATS = ["ean_13", "upc_a", "ean_8", "upc_e"];

/** The phone's own detector where the browser has one (Chrome on Android); null elsewhere (Safari). */
async function nativeDetector() {
  if (!("BarcodeDetector" in window)) return null;
  try {
    const supported = await window.BarcodeDetector.getSupportedFormats();
    const formats = RETAIL_FORMATS.filter((f) => supported.includes(f));
    return formats.length ? new window.BarcodeDetector({ formats }) : null;
  } catch { return null; }
}

/** EAN-13 / UPC-A / EAN-8 check digit, so a misread frame never starts a lookup. */
function validRetailCode(text) {
  if (!/^\d{8}$|^\d{12,13}$/.test(text)) return /^\d{6,8}$/.test(text); // UPC-E: trust the reader
  const digits = text.split("").map(Number);
  const check = digits.pop();
  const sum = digits.reverse().reduce((acc, d, i) => acc + d * (i % 2 === 0 ? 3 : 1), 0);
  return (10 - (sum % 10)) % 10 === check;
}

let activeScan = null;

/**
 * Opens the back camera in the given <video> and reads barcodes from the middle band of each
 * frame until one is read twice in a row (a single misread never counts). Calls
 * dotnetRef.OnBarcode(digits) once and then keeps the last frame on screen while the lookup runs.
 * Returns a handle with stop(). Any scan already running is stopped first, so restarting never
 * finds the camera still held (the black preview).
 * skip: a code to pass over until it has been out of the picture for a moment, so the record just
 * added in a shelf session isn't read again while it's still in front of the camera.
 */
export async function startScanner(video, dotnetRef, skip = null) {
  activeScan?.stop();
  if (!navigator.mediaDevices?.getUserMedia) {
    throw new Error("This browser can't use the camera here. Type the barcode instead.");
  }
  if (!video || !video.isConnected) throw new Error("The camera view wasn't ready. Try Start camera again.");

  let stream;
  try {
    stream = await navigator.mediaDevices.getUserMedia({
      audio: false,
      video: { facingMode: { ideal: "environment" }, width: { ideal: 1920 }, height: { ideal: 1080 } },
    });
  } catch (e) {
    const denied = e && (e.name === "NotAllowedError" || e.name === "SecurityError");
    throw new Error(denied ? "Camera permission was refused. Allow it in the browser, or type the barcode." : "The camera couldn't be started. Close other apps using it, or type the barcode.");
  }

  let stopped = false;
  let timer = 0;
  const handle = {
    stop() {
      if (stopped) return;
      stopped = true;
      clearTimeout(timer);
      stream.getTracks().forEach((t) => t.stop());
      try { video.pause(); } catch { /* gone */ }
      video.srcObject = null;
      if (activeScan === handle) activeScan = null;
    },
    /** Freezes the picture on the frame that was read (the camera itself is released). */
    freeze() {
      if (stopped) return;
      clearTimeout(timer);
      try {
        const c = document.createElement("canvas");
        c.width = video.videoWidth; c.height = video.videoHeight;
        c.getContext("2d").drawImage(video, 0, 0);
        video.poster = c.toDataURL("image/jpeg", 0.7);
      } catch { /* the plain stop is fine */ }
      handle.stop();
    },
  };
  activeScan = handle;

  video.setAttribute("playsinline", "");
  video.muted = true;
  video.srcObject = stream;
  try { await video.play(); } catch { /* iOS may need the metadata first */ }
  if (video.readyState < 2) await new Promise((r) => video.addEventListener("loadeddata", r, { once: true }));
  if (stopped) return handle;

  // Continuous autofocus where the camera offers it; barcodes are close-up.
  const track = stream.getVideoTracks()[0];
  try {
    const caps = track.getCapabilities?.() ?? {};
    if (caps.focusMode?.includes("continuous")) await track.applyConstraints({ advanced: [{ focusMode: "continuous" }] });
  } catch { /* not supported */ }

  const native = await nativeDetector();
  let ZXing = null, reader = null, hints = null;
  if (!native) {
    ZXing = await loadZxing();
    hints = new Map();
    hints.set(ZXing.DecodeHintType.POSSIBLE_FORMATS, [
      ZXing.BarcodeFormat.EAN_13, ZXing.BarcodeFormat.UPC_A, ZXing.BarcodeFormat.EAN_8, ZXing.BarcodeFormat.UPC_E,
    ]);
    hints.set(ZXing.DecodeHintType.TRY_HARDER, true);
    reader = new ZXing.MultiFormatReader();
    reader.setHints(hints);
  }

  const canvas = document.createElement("canvas");
  const ctx = canvas.getContext("2d", { willReadFrequently: true });
  let last = null, frames = 0, skipSeen = Date.now();

  const readFrame = async () => {
    const w = video.videoWidth, h = video.videoHeight;
    if (!w || !h) return null;
    // The middle band under the on-screen frame, scaled down: faster and steadier than the whole picture.
    const bandH = Math.round(h * 0.45), y = Math.round((h - bandH) / 2);
    const scale = Math.min(1, 1280 / w);
    canvas.width = Math.round(w * scale); canvas.height = Math.round(bandH * scale);
    ctx.drawImage(video, 0, y, w, bandH, 0, 0, canvas.width, canvas.height);
    if (native) {
      const found = await native.detect(canvas);
      return found[0]?.rawValue ?? null;
    }
    // Every other frame also tries it turned a quarter, for a barcode printed sideways.
    const attempt = (source) => {
      try {
        const bitmap = new ZXing.BinaryBitmap(new ZXing.HybridBinarizer(source));
        return reader.decodeWithState(bitmap).getText();
      } catch { return null; } finally { reader.reset(); }
    };
    const source = new ZXing.HTMLCanvasElementLuminanceSource(canvas);
    return attempt(source) ?? (frames % 2 === 1 && source.isRotateSupported?.() ? attempt(source.rotateCounterClockwise()) : null);
  };

  const tick = async () => {
    if (stopped) return;
    frames++;
    let text = null;
    try { text = await readFrame(); } catch { text = null; }
    if (stopped) return;
    if (skip) {
      if (text === skip) { skipSeen = Date.now(); text = null; }
      else if (text && validRetailCode(text) || Date.now() - skipSeen > 2000) skip = null;
    }
    if (text && validRetailCode(text)) {
      if (text === last) {
        handle.freeze();
        if (navigator.vibrate) navigator.vibrate(40);
        dotnetRef.invokeMethodAsync("OnBarcode", text);
        return;
      }
      last = text;
      // Tell the page something is in view: the frame lights up while it confirms.
      video.closest(".scanner")?.classList.add("is-seeing");
    } else if (frames % 6 === 0) {
      last = null;
      video.closest(".scanner")?.classList.remove("is-seeing");
    }
    timer = setTimeout(tick, native ? 120 : 160);
  };
  tick();
  return handle;
}

/** Stops whatever scan is running (page left, Blazor disconnected). */
export function stopAnyScanner() { activeScan?.stop(); }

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
