import { defineStore } from 'pinia';
import { ref } from 'vue';
import { getReadingSettings, saveReadingSettings } from '@/api/readingSettings.js';
import { reportError } from '@/errorReports.js';
import { useSessionStore } from './session.js';

// The reader's settings for this device (PDFs share all but their
// own layout and Dark pages, comics all but their direction, layout and Shift by one). The server keeps them
// per user and device; a copy here (localStorage, per user) lets the reader open with them
// at once instead of waiting for the server or showing the defaults first. Only this device
// writes its own set, so there's nothing to merge: a change is kept locally straight away
// and sent a moment after the last one (a slider drag is one save), and a change that
// couldn't be sent yet goes on the next load.

// The server's defaults (ReadingSettingsRules.Defaults): one set for every device. A null
// theme follows the app's light / dark.
export const readingDefaults = Object.freeze({
  theme: null,
  tint: 0,
  font: 'source-serif',
  size: 100,
  spacing: 'normal',
  margins: 'normal',
  align: 'left',
  hyphenate: true,
  layout: 'pages',
  spreads: true,
  animated: true,
  showTime: true,
  showPercent: true,
  showBar: true,
  // PDFs' own (everything else is shared with books).
  pdfLayout: 'pages',
  pdfDarkPages: true,
  // Comics' own: the direction for comics that don't set one, the layout, Shift by one.
  comicDirection: 'ltr',
  comicLayout: 'pages',
  comicShift: false,
});

const saveDelay = 800;

// Only the settings themselves (not updatedAt), with anything missing from the defaults.
function clean(value) {
  const result = {};
  for (const key of Object.keys(readingDefaults)) {
    result[key] = value && key in value ? value[key] : readingDefaults[key];
  }
  return result;
}

export const useReadingSettingsStore = defineStore('readingSettings', () => {
  const session = useSessionStore();
  const settings = ref({ ...readingDefaults });
  // Changed here and not yet saved on the server.
  let pending = false;
  let saveTimer = 0;
  let saving = null;
  let loadedFor = null;

  const storageKey = () => `armaria.readingSettings.${session.user?.id}`;

  function readLocal() {
    try {
      return JSON.parse(localStorage.getItem(storageKey()));
    } catch {
      return null;
    }
  }

  function writeLocal() {
    try {
      localStorage.setItem(storageKey(), JSON.stringify({ settings: settings.value, pending }));
    } catch {
      // Storage blocked: the server's copy is the only one.
    }
  }

  // The copy on this device at once, then the server's (or this device's unsent change
  // goes to the server). Once per signed-in user; the reader calls it as it opens.
  function load() {
    const user = session.user?.id ?? null;
    if (loadedFor === user) {
      return;
    }
    loadedFor = user;
    clearTimeout(saveTimer);
    const local = readLocal();
    settings.value = clean(local?.settings);
    pending = Boolean(local?.pending);
    if (pending) {
      flush();
    } else {
      getReadingSettings()
        .then((server) => {
          if (!pending && loadedFor === user) {
            settings.value = clean(server);
            writeLocal();
          }
        })
        .catch(() => {
          // Offline: this device's copy (or the defaults) until next time.
        });
    }
  }

  function update(change) {
    settings.value = { ...settings.value, ...change };
    pending = true;
    writeLocal();
    clearTimeout(saveTimer);
    saveTimer = setTimeout(flush, saveDelay);
  }

  // Sends an unsaved change now (closing the reader, the page hiding). keepalive outlives
  // the page.
  async function flush({ keepalive = false } = {}) {
    clearTimeout(saveTimer);
    if (!pending) {
      return;
    }
    if (saving) {
      await saving;
      return flush({ keepalive });
    }
    const sent = settings.value;
    saving = saveReadingSettings(sent, { keepalive })
      .then(() => {
        if (settings.value === sent) {
          pending = false;
          writeLocal();
        }
      })
      .catch((error) => {
        // A refused set (400) would be refused again: log it and stop trying. Anything
        // else (offline) stays pending for the next change or load.
        if (error?.status >= 400 && error?.status < 500) {
          console.error('Reading settings were refused', error);
          reportError(error, 'Reading settings were refused');
          pending = false;
          writeLocal();
        }
      })
      .finally(() => {
        saving = null;
      });
    await saving;
  }

  return { settings, load, update, flush };
});
