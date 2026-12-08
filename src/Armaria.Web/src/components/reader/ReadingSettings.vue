<script setup>
import { computed, inject } from 'vue';
import { readingFonts } from '@/reader/readingFonts.js';
import { useReadingSettingsStore } from '@/stores/readingSettings.js';
import { useThemeStore } from '@/stores/theme.js';
import SegmentedControl from '@/ui/SegmentedControl.vue';
import Select from '@/ui/Select.vue';
import SettingRow from '@/ui/SettingRow.vue';
import Slider from '@/ui/Slider.vue';
import Stepper from '@/ui/Stepper.vue';
import Switch from '@/ui/Switch.vue';
import SwatchGroup from '@/ui/SwatchGroup.vue';

// The reader's settings, the content of the sheet (phones) or the popover under Aa (wide screens).
// Every change shows on the page at once and is saved for this device.
// A PDF (the reader provides `readerView`: { format, zoom, zoomSteps, setZoom }) shows Dark
// pages under the tint, a Zoom row (not saved) instead of the Text section, and its own
// layout; everything else is shared with books. A comic
// (format 'comic') has the Zoom row too, no Text section, no time left, and its own Layout
// rows: Pages / Scrolling (its own, like a
// PDF's; disabled on Scrolling for a comic marked vertical), Direction (the device's, for
// comics that don't set their own; disabled showing the comic's when it does, and while
// scrolling) and Shift by one (only while two pages show).
const store = useReadingSettingsStore();
const theme = useThemeStore();
const settings = computed(() => store.settings);
const view = inject('readerView', null);
const isPdf = computed(() => view?.format === 'pdf');
const isComic = computed(() => view?.format === 'comic');
// PDFs and comics: pages to zoom rather than text to set.
const isPaged = computed(() => isPdf.value || isComic.value);

function bind(key) {
  return computed({
    get: () => settings.value[key],
    set: (value) => store.update({ [key]: value }),
  });
}

// Until a theme is picked, the page follows the app's light / dark, and that one shows
// as picked.
const pageTheme = computed({
  get: () => settings.value.theme ?? (theme.isDark ? 'dark' : 'light'),
  set: (value) => store.update({ theme: value }),
});
const tint = bind('tint');
const font = bind('font');
const size = bind('size');
const spacing = bind('spacing');
const margins = bind('margins');
const align = bind('align');
const hyphenate = bind('hyphenate');
const layoutKey = computed(() => (isPdf.value ? 'pdfLayout' : isComic.value ? 'comicLayout' : 'layout'));
// A comic marked vertical (a webtoon) always scrolls.
const comicVertical = computed(() => view?.comicDirection === 'vertical');
const layout = computed({
  get: () => (comicVertical.value ? 'scroll' : settings.value[layoutKey.value]),
  set: (value) => store.update({ [layoutKey.value]: value }),
});
const darkPages = bind('pdfDarkPages');
// A comic's direction: its own when it sets one (shown, not changeable here), else the device's.
const comicOwn = computed(() => (view?.comicDirection === 'ltr' || view?.comicDirection === 'rtl' ? view.comicDirection : null));
const direction = computed({
  get: () => comicOwn.value ?? settings.value.comicDirection,
  set: (value) => store.update({ comicDirection: value }),
});
const directionHint = computed(() =>
  comicOwn.value ? 'Set by this comic. Change it on its series page or in Edit metadata.' : 'For comics that don’t set their own.',
);
const directions = [
  { value: 'ltr', label: 'Left to right' },
  { value: 'rtl', label: 'Right to left' },
];
const shift = bind('comicShift');
const twoPages = computed(() => Boolean(view?.twoPages?.value));
const darkTheme = computed(() => pageTheme.value === 'dark' || pageTheme.value === 'black');
const zoom = computed({
  get: () => view?.zoom.value ?? 1,
  set: (value) => view?.setZoom(value),
});
const zoomText = (value) => (Math.abs(value - 1) < 0.001 ? 'Fit' : `${Math.round(value * 100)}%`);
const spreads = bind('spreads');
const animated = bind('animated');
const showTime = bind('showTime');
const showPercent = bind('showPercent');
const showBar = bind('showBar');
const paged = computed(() => layout.value === 'pages');

const themes = [
  { value: 'light', label: 'Light', scope: 'reading-light' },
  { value: 'sepia', label: 'Sepia', scope: 'reading-sepia' },
  { value: 'dark', label: 'Dark', scope: 'reading-dark' },
  { value: 'black', label: 'Black', scope: 'reading-black' },
];
const fonts = readingFonts.map((f) => ({ value: f.key, label: f.key === 'source-serif' ? `${f.name} (default)` : f.name, group: f.group }));
const spacings = [
  { value: 'tight', label: 'Tight' },
  { value: 'normal', label: 'Normal' },
  { value: 'loose', label: 'Loose' },
];
const marginChoices = [
  { value: 'narrow', label: 'Narrow' },
  { value: 'normal', label: 'Normal' },
  { value: 'wide', label: 'Wide' },
];
const alignments = [
  { value: 'left', label: 'Left' },
  { value: 'justify', label: 'Justified' },
  { value: 'book', label: 'Book’s' },
];
const layouts = [
  { value: 'pages', label: 'Pages' },
  { value: 'scroll', label: 'Scrolling' },
];
</script>

<template>
  <div class="@container flex flex-col gap-6 px-4 pt-2 pb-5">
    <section class="flex flex-col gap-3" aria-label="Theme">
      <SwatchGroup v-model="pageTheme" label="Theme" :options="themes" />
      <SettingRow label="Warm tint" wide>
        <Slider v-model="tint" :min="0" :max="100" :step="5" label="Warm tint" :value-text="(v) => `${v}%`" />
      </SettingRow>
      <Switch
        v-if="isPdf"
        v-model="darkPages"
        :disabled="!darkTheme"
        label="Dark pages"
        hint="Pages in light on dark with the Dark and Black themes. Off, they show as printed."
      />
    </section>

    <section v-if="isPaged" class="flex flex-col gap-2">
      <h3 class="text-label">Page</h3>
      <SettingRow label="Zoom">
        <Stepper v-model="zoom" :steps="view.zoomSteps.value" :format="zoomText" label="Zoom" decrease="Zoom out" increase="Zoom in" />
      </SettingRow>
    </section>

    <section v-else class="flex flex-col gap-2">
      <h3 class="text-label">Text</h3>
      <SettingRow label="Font" wide>
        <Select v-model="font" :options="fonts" label="Font" fill />
      </SettingRow>
      <SettingRow label="Size">
        <Stepper v-model="size" :min="70" :max="200" :step="10" :format="(v) => `${v}%`" label="Text size" decrease="Smaller" increase="Larger" />
      </SettingRow>
      <SettingRow label="Line spacing" wide>
        <SegmentedControl v-model="spacing" :options="spacings" label="Line spacing" fill />
      </SettingRow>
      <SettingRow label="Margins" wide>
        <SegmentedControl v-model="margins" :options="marginChoices" label="Margins" fill />
      </SettingRow>
      <SettingRow label="Alignment" wide>
        <SegmentedControl v-model="align" :options="alignments" label="Alignment" fill />
      </SettingRow>
      <Switch v-model="hyphenate" label="Hyphenation" />
    </section>

    <section class="flex flex-col gap-2">
      <h3 class="text-label">Layout</h3>
      <SegmentedControl
        v-model="layout"
        :options="layouts"
        label="Layout"
        :disabled="comicVertical"
        :aria-describedby="comicVertical ? 'reading-layout-hint' : undefined"
        fill
      />
      <p v-if="comicVertical" id="reading-layout-hint" class="text-secondary">
        This comic scrolls (vertical). Change it on its series page or in Edit metadata.
      </p>
      <template v-if="isComic">
        <SettingRow label="Direction" wide>
          <SegmentedControl
            v-model="direction"
            :options="directions"
            label="Reading direction"
            :disabled="Boolean(comicOwn) || !paged"
            aria-describedby="reading-direction-hint"
            fill
          />
        </SettingRow>
        <p id="reading-direction-hint" class="text-secondary">{{ directionHint }}</p>
      </template>
      <Switch
        v-model="spreads"
        :disabled="!paged"
        label="Two pages side by side"
        hint="When the screen is wider than tall and there’s room for two columns."
      />
      <Switch
        v-if="isComic && twoPages"
        v-model="shift"
        label="Shift by one"
        hint="Page 2 stands alone too, for spreads that come out split."
      />
      <Switch v-model="animated" :disabled="!paged" label="Page-turn animation" />
    </section>

    <section class="flex flex-col gap-2">
      <h3 class="text-label">Status line</h3>
      <Switch v-if="!isComic" v-model="showTime" label="Time left in chapter" />
      <Switch v-model="showPercent" label="Percentage" />
      <Switch v-model="showBar" label="Progress bar" />
    </section>
  </div>
</template>
