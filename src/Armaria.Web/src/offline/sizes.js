// Sizes as people read them: "840 KB", "22.5 MB", "1.2 GB".
export function sizeText(bytes) {
  const kb = bytes / 1024;
  const mb = kb / 1024;
  const gb = mb / 1024;
  if (gb >= 1) {
    return `${gb.toFixed(1)} GB`;
  }
  if (mb >= 1) {
    return `${mb.toFixed(1)} MB`;
  }
  return `${Math.max(1, Math.round(kb))} KB`;
}

// The browser's whole allowance, rounded the way it's only an estimate: "~40 GB".
export function roughSizeText(bytes) {
  const gb = bytes / 1024 ** 3;
  return gb >= 1 ? `~${Math.round(gb)} GB` : `~${Math.round(bytes / 1024 ** 2)} MB`;
}
