import { defineStore } from 'pinia';
import { computed, ref, watchEffect } from 'vue';

// Light or dark. Follows the system preference (live) until the user flips the
// header switch; the pick is then saved on this device. There's no "System" option.
// index.html applies the same logic before the app starts, with the same key.

const storageKey = 'armaria.theme';

// The browser's and the installed app's title bar (theme-color) takes the header's color:
// --color-frame in theme.css (zinc-100 / zinc-950). index.html sets it before the app starts.
const barColors = { light: '#f4f4f5', dark: '#09090b' };

function readSaved() {
  try {
    const value = localStorage.getItem(storageKey);
    return value === 'light' || value === 'dark' ? value : null;
  } catch {
    return null;
  }
}

export const useThemeStore = defineStore('theme', () => {
  const media = matchMedia('(prefers-color-scheme: dark)');
  const systemDark = ref(media.matches);
  media.addEventListener('change', (e) => {
    systemDark.value = e.matches;
  });

  const saved = ref(readSaved());
  const isDark = computed(() => (saved.value ? saved.value === 'dark' : systemDark.value));

  // The reader colors the bar like its page while it's open (null: the header's color).
  const barOverride = ref(null);
  // The reader's reading theme while it's open ('light' | 'sepia' | 'dark' | 'black', null
  // otherwise). It goes on <body>, not the reader's root, so what opens in a portal there
  // (menus, tooltips, the settings sheet) is in the same colors as the page.
  const readingTheme = ref(null);

  watchEffect(() => {
    document.documentElement.classList.toggle('dark', isDark.value);
    const bar = document.querySelector('meta[name="theme-color"]');
    if (bar) {
      bar.content = barOverride.value ?? (isDark.value ? barColors.dark : barColors.light);
    }
  });

  watchEffect(() => {
    const body = document.body.classList;
    for (const name of ['light', 'sepia', 'dark', 'black']) {
      body.toggle(`reading-${name}`, readingTheme.value === name);
    }
  });

  function setBarColor(color) {
    barOverride.value = color;
  }

  function setReadingTheme(name) {
    readingTheme.value = name;
  }

  function setDark(dark) {
    saved.value = dark ? 'dark' : 'light';
    try {
      localStorage.setItem(storageKey, saved.value);
    } catch {
      // Storage blocked: the pick lasts until the page reloads.
    }
  }

  return { isDark, setDark, setBarColor, setReadingTheme };
});
