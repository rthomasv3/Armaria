<script setup>
import { computed, ref } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import IconBookOpen from '~icons/lucide/book-open';
import IconDownload from '~icons/lucide/download';
import IconRotateCcw from '~icons/lucide/rotate-ccw';
import { directionNames, numberLabel, setReadingDirection } from '@/api/comics.js';
import DownloadUnreadDialog from '@/components/downloads/DownloadUnreadDialog.vue';
import { useDownloadsStore } from '@/stores/downloads.js';
import BookCard from '@/ui/BookCard.vue';
import ActionBar from '@/ui/ActionBar.vue';
import ChapterList from '@/ui/ChapterList.vue';
import PageHeader from '@/ui/PageHeader.vue';
import ProgressBar from '@/ui/ProgressBar.vue';
import Section from '@/ui/Section.vue';
import Select from '@/ui/Select.vue';
import { bookGridClasses } from '@/ui/book.js';
import BookMenuItems from './BookMenuItems.vue';
import Byline from './Byline.vue';
import { coverBar, percentText, whenText } from './reading.js';

// A comic series' page. Volumes and issues are a cover grid
// with # badges; chapters a ChapterList under volume headers (chapters with no volume
// last); Specials last. The Edition select shows with more than one series edition (?edition=
// in the URL; without it, the one read most recently). Continue reading opens the book in
// progress, else the first unread one after the last finished; Reading sets the series
// edition's reading direction.
const downloads = useDownloadsStore();
const props = defineProps({
  series: { type: Object, required: true },
});
const emit = defineEmits(['changed']);

const route = useRoute();
const router = useRouter();

const editions = computed(() => props.series.comic.seriesEditions);
const lastRead = (edition) => Math.max(0, ...edition.books.map((b) => b.lastReadAt ?? 0));
const edition = computed(() => {
  const picked = editions.value.find((e) => String(e.id) === route.query.edition);
  const recent = [...editions.value].sort((a, b) => lastRead(b) - lastRead(a))[0];
  return picked ?? (lastRead(recent) > 0 ? recent : editions.value[0]);
});
const editionOptions = computed(() => editions.value.map((e) => ({ value: String(e.id), label: e.name })));

function pickEdition(id) {
  router.replace({ query: { ...route.query, edition: id } });
}

const isSpecial = (item) => item.volumeNumber === null && item.chapterNumber === null;
const numbered = computed(() => edition.value.books.filter((item) => !isSpecial(item)));
const covers = computed(() => numbered.value.filter((item) => item.chapterNumber === null));
const chapters = computed(() => numbered.value.filter((item) => item.chapterNumber !== null));
const specials = computed(() => editions.value.flatMap((e) => e.books.filter(isSpecial)));

const unit = computed(() => {
  const kinds = new Set(numbered.value.map((item) => (item.chapterNumber !== null ? 'chapter' : item.volumeKind)));
  return kinds.size === 1 ? [...kinds][0] : 'book';
});
const plural = { volume: 'volumes', issue: 'issues', chapter: 'chapters', book: 'books' };
const countOf = (n, kind) => `${n.toLocaleString()} ${n === 1 ? kind : plural[kind]}`;

// The action bar: Read again / Continue reading / Read Vol. 1, then Download unread.
const primaryAction = computed(() => {
  if (allRead.value) {
    return { label: 'Read again', icon: IconRotateCcw, to: readLink(numbered.value[0]) };
  }
  return next.value ? { label: started.value ? 'Continue reading' : `Read ${numberLabel(next.value)}`, icon: IconBookOpen, to: readLink(next.value) } : null;
});
const seriesActions = computed(() =>
  downloads.supported && !allRead.value
    ? [{ key: 'download', label: 'Download unread', icon: IconDownload, select: () => (downloadingUnread.value = true) }]
    : [],
);

// Download unread: this series edition's books that aren't finished, in order.
const downloadingUnread = ref(false);
const unreadIds = () => [...numbered.value, ...edition.value.books.filter(isSpecial)].filter((item) => item.book.status !== 'finished').map((item) => item.book.id);
const countUnit = (n) => countOf(n, unit.value);

const headerCount = computed(() => {
  const parts = [];
  if (numbered.value.length) parts.push(countOf(numbered.value.length, unit.value));
  if (specials.value.length) parts.push(`${specials.value.length} ${specials.value.length === 1 ? 'special' : 'specials'}`);
  return parts.join(' · ');
});

// The book to continue: the one in progress read last, else the first unread one after the
// last finished, else the first.
const finishedCount = computed(() => numbered.value.filter((item) => item.book.status === 'finished').length);
const started = computed(() => numbered.value.some((item) => item.book.status !== 'unread'));
const allRead = computed(() => numbered.value.length > 0 && finishedCount.value === numbered.value.length);
const next = computed(() => {
  const list = numbered.value;
  const reading = list.filter((item) => item.book.status === 'in_progress').sort((a, b) => (b.lastReadAt ?? 0) - (a.lastReadAt ?? 0))[0];
  const lastFinished = list.map((item) => item.book.status).lastIndexOf('finished');
  return reading ?? list.slice(lastFinished + 1).find((item) => item.book.status === 'unread') ?? list[0] ?? null;
});
const readLink = (item) => ({ name: 'read', params: { bookId: item.book.id } });

const upNext = computed(() => {
  const item = next.value;
  if (!item || !started.value || allRead.value) return null;
  const label = numberLabel(item);
  return item.book.status === 'in_progress'
    ? [`Up next: ${label}, ${percentText(item.book.progress ?? 0)}`, item.lastReadAt ? `Last read ${whenText(item.lastReadAt)}` : null].filter(Boolean).join(' · ')
    : `Up next: ${label}`;
});

// Reading direction: the series edition's; "Device setting" clears it.
const directionOptions = [{ value: 'unset', label: 'Device setting' }, ...Object.entries(directionNames).map(([value, label]) => ({ value, label }))];
const saving = ref(false);
async function pickDirection(value) {
  saving.value = true;
  try {
    emit('changed', await setReadingDirection(props.series.id, edition.value.id, value === 'unset' ? null : value));
  } catch {
    // The select shows the saved value again; trying again is the select itself.
  } finally {
    saving.value = false;
  }
}

function cover(book) {
  return book.coverUrl ? { src: book.coverUrl, width: book.coverWidth, height: book.coverHeight } : null;
}

const chapterGroups = computed(() => {
  const groups = new Map();
  for (const item of chapters.value) {
    const key = item.volumeNumber ?? 'none';
    if (!groups.has(key)) groups.set(key, []);
    groups.get(key).push(item);
  }
  return [...groups.entries()].map(([key, items]) => {
    const first = items[0].chapterNumber;
    const last = items[items.length - 1].chapterNumber;
    const done = items.filter((item) => item.book.status === 'finished').length;
    const read = done === items.length ? 'All read' : done ? `${done} of ${items.length} read` : null;
    return {
      key: String(key),
      title: key === 'none' ? 'Not in a volume yet' : `Volume ${key}`,
      detail: [first === last ? `Chapter ${first}` : `Chapters ${first}–${last}`, read].filter(Boolean).join(' · '),
      cover: cover(items[0].book),
      rows: items.map((item) => ({
        key: item.book.id,
        to: `/books/${item.book.id}`,
        number: `Ch. ${item.chapterNumber}`,
        title: item.book.title,
        status: item.book.status,
        progress: item.book.progress,
        detail: item.pageCount > 1 ? `${item.pageCount} pages` : null,
      })),
    };
  });
});
const volumeHeaders = computed(() => chapters.value.some((item) => item.volumeNumber !== null));
const coversTitle = computed(() => (chapters.value.length ? (unit.value === 'issue' ? 'Issues' : 'Volumes') : null));
</script>

<template>
  <PageHeader :title="series.name">
    <template #meta>{{ headerCount }}</template>
    <template v-if="series.authors.length" #subtitle>
      <Byline :people="series.authors" :limit="3" />
    </template>
  </PageHeader>

  <div class="flex flex-col gap-5">
    <!-- The reading button, the selects (on their own full-width line on phones), and
         Download unread while it fits (else in the ⋮). -->
    <ActionBar :primary="primaryAction" :actions="seriesActions">
      <template #fixed>
        <div v-if="editionOptions.length > 1" class="min-w-0 basis-full md:basis-auto">
          <Select :model-value="String(edition.id)" :options="editionOptions" prefix="Edition" label="Series edition" fill-narrow @update:model-value="pickEdition" />
        </div>
        <div class="min-w-0 basis-full md:basis-auto">
          <Select
            :model-value="edition.readingDirection ?? 'unset'"
            :options="directionOptions"
            :disabled="saving"
            prefix="Reading"
            label="Reading direction"
            fill-narrow
            @update:model-value="pickDirection"
          />
        </div>
      </template>
    </ActionBar>
    <!-- The tile's bar: finished books out of all. -->
    <div v-if="started" class="flex max-w-120 flex-col gap-2">
      <ProgressBar :value="finishedCount / numbered.length" :finished="allRead" :label="`${finishedCount} of ${numbered.length} read`" />
      <p class="text-body">{{ finishedCount }} of {{ countOf(numbered.length, unit) }} read</p>
      <p v-if="upNext" class="text-secondary">{{ upNext }}</p>
    </div>
  </div>

  <Section v-if="covers.length" :title="coversTitle">
    <div :class="bookGridClasses">
      <BookCard
        v-for="item in covers"
        :key="item.book.id"
        :to="`/books/${item.book.id}`"
        :downloaded="downloads.downloadedBooks.has(item.book.id)"
        :title="item.book.title"
        :author="item.book.authors.join(', ') || null"
        :cover="cover(item.book)"
        :series-number="item.volumeNumber"
        v-bind="coverBar(item.book)"
      >
        <template #menu><BookMenuItems :book-id="item.book.id" :status="item.book.status" /></template>
      </BookCard>
    </div>
  </Section>

  <Section v-if="chapters.length" :title="covers.length || volumeHeaders ? 'Chapters' : null">
    <ChapterList :groups="chapterGroups" :headers="volumeHeaders" />
  </Section>

  <Section v-if="specials.length" title="Specials">
    <div :class="bookGridClasses">
      <BookCard
        v-for="item in specials"
        :key="item.book.id"
        :to="`/books/${item.book.id}`"
        :downloaded="downloads.downloadedBooks.has(item.book.id)"
        :title="item.book.title"
        :author="item.book.authors.join(', ') || null"
        :cover="cover(item.book)"
        v-bind="coverBar(item.book)"
      >
        <template #menu><BookMenuItems :book-id="item.book.id" :status="item.book.status" /></template>
      </BookCard>
    </div>
  </Section>

  <DownloadUnreadDialog v-model:open="downloadingUnread" :book-ids="unreadIds" :count="countUnit" />
</template>
