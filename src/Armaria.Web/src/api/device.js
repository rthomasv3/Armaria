// This browser's app install: a random ID generated on first run (it ties the session
// to one entry on the Devices screen) and a readable default name for it.

const installIdKey = 'armaria.installId';

export function getInstallId() {
  let id = null;
  try {
    id = localStorage.getItem(installIdKey);
  } catch {
    // Storage blocked: a fresh ID each sign-in just means a new device entry.
  }
  if (!id) {
    // getRandomValues, not randomUUID: randomUUID needs a secure context (HTTPS),
    // and the server is often reached over plain HTTP on a LAN.
    const bytes = crypto.getRandomValues(new Uint8Array(16));
    id = Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('');
    try {
      localStorage.setItem(installIdKey, id);
    } catch {
      // See above.
    }
  }
  return id;
}

// "Firefox on Linux" - only the default; the Devices screen can rename it.
export function getDefaultDeviceName() {
  const ua = navigator.userAgent;
  let browser = 'Browser';
  if (/Edg\//.test(ua)) browser = 'Edge';
  else if (/Firefox\//.test(ua)) browser = 'Firefox';
  else if (/Chrome\//.test(ua)) browser = 'Chrome';
  else if (/Safari\//.test(ua)) browser = 'Safari';

  let os = null;
  if (/Android/.test(ua)) os = 'Android';
  else if (/iPhone|iPad/.test(ua)) os = 'iOS';
  else if (/Mac OS X/.test(ua)) os = 'macOS';
  else if (/Windows/.test(ua)) os = 'Windows';
  else if (/Linux/.test(ua)) os = 'Linux';

  return os ? `${browser} on ${os}` : browser;
}
