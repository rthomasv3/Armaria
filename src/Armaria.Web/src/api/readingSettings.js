import { apiGet, apiPut } from './client.js';

// The reader's settings for this device (each sign-in's app install is a device):
//   { theme: 'light' | 'sepia' | 'dark' | 'black' | null (follows the app), tint (0-100),
//     font: 'source-serif' | 'literata' | ... | 'book', size (70-200, percent),
//     spacing: 'tight' | 'normal' | 'loose', margins: 'narrow' | 'normal' | 'wide',
//     align: 'left' | 'justify' | 'book', hyphenate, layout: 'pages' | 'scroll', spreads,
//     animated, showTime, showPercent, showBar, pdfLayout: 'pages' | 'scroll', pdfDarkPages,
//     comicDirection: 'ltr' | 'rtl' (comics that don't set their own), comicLayout:
//     'pages' | 'scroll', comicShift, updatedAt (null until saved) }

// GET /api/reading-settings/v1: this device's settings, or the defaults.
export function getReadingSettings() {
  return apiGet('/api/reading-settings/v1');
}

// PUT /api/reading-settings/v1: replaces the whole set (updatedAt is left out).
// keepalive for the last save as the page closes.
export function saveReadingSettings(settings, { keepalive = false } = {}) {
  return apiPut('/api/reading-settings/v1', settings, { keepalive });
}
