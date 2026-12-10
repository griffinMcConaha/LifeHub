// NFC tag helpers for the "NFC tags" page. Writing works only where Web NFC exists
// (Chrome on Android); iPhone writes tags with an app instead, which the page explains.

export function canWrite() {
  return "NDEFReader" in window && window.isSecureContext;
}

/** Writes one URL record to the next tag held to the phone. Resolves "written", or an error reason. */
export async function writeUrl(url) {
  try {
    const writer = new NDEFReader();
    await writer.write({ records: [{ recordType: "url", data: url }] });
    return "written";
  } catch (e) {
    if (e && e.name === "NotAllowedError") return "not-allowed";
    if (e && e.name === "AbortError") return "cancelled";
    return "failed";
  }
}

export async function copy(text) {
  try {
    await navigator.clipboard.writeText(text);
    return true;
  } catch {
    return false;
  }
}
