import vue from 'eslint-plugin-vue';
import vueParser from 'vue-eslint-parser';

// Only our own rules: no preset or "recommended" config is extended, so nothing is
// checked except what's listed here.

const palette =
  'slate|gray|zinc|neutral|stone|red|orange|amber|yellow|lime|green|emerald|teal|cyan|sky|blue|indigo|violet|purple|fuchsia|pink|rose|black|white';

// Pages use the theme tokens, never raw shades (they wouldn't switch themes).
const paletteClasses = [`/-(${palette})(-\\d+)?(\\/\\d+)?$/`];

// No px: Tailwind's *-px utilities (w-px, gap-px...). Hairline borders use `border`.
const pxClasses = ['/-px$/'];

// No arbitrary values or variants (text-[13px], w-(--x), [&>svg]:...). Shared
// components are exempt: Reka's state attributes need data-[state=open]: variants.
const arbitraryClasses = ['/[[(]/'];

// Type comes from the text classes (text-body, text-secondary...), not raw sizes,
// weights, line heights or tracking. Shared components are exempt.
const typeClasses = [
  '/(^|:)text-(xs|sm|base|lg|[2-9]?xl)(\\/.*)?$/',
  '/(^|:)font-(thin|extralight|light|normal|medium|semibold|bold|extrabold|black)$/',
  '/(^|:)(leading|tracking)-/',
];

// `ellipsis` (style.css) instead: `truncate` hides overflow vertically too and clips
// descenders.
const clippingClasses = ['truncate'];

// Icons only from Lucide and our own collection (src/icons).
const iconImports = [
  {
    regex: '^~icons/(?!lucide/|armaria/)',
    message: 'Icons come from Lucide (~icons/lucide/...) or src/icons (~icons/armaria/...).',
  },
  {
    regex: '^(@iconify-json/|@iconify/|lucide)',
    message: 'Import icons through ~icons/lucide/... so only the ones used are bundled.',
  },
];

// Reka is wrapped by the shared components, so swapping it only touches src/ui.
const rekaImports = [
  {
    regex: '^reka-ui',
    message: 'Use the shared component from src/ui; only src/ui imports reka-ui.',
  },
];

export default [
  // Vendored code (foliate-js) is upstream's, not ours to restyle.
  { ignores: ['src/vendor/**'] },
  {
    files: ['**/*.vue'],
    languageOptions: {
      parser: vueParser,
      sourceType: 'module',
    },
    plugins: { vue },
  },
  {
    files: ['src/**/*.{js,vue}'],
    rules: {
      'no-restricted-imports': ['error', { patterns: iconImports }],
    },
  },
  {
    files: ['src/**/*.{js,vue}'],
    ignores: ['src/ui/**'],
    rules: {
      'no-restricted-imports': ['error', { patterns: [...iconImports, ...rekaImports] }],
    },
  },
  {
    files: ['src/**/*.vue'],
    rules: {
      'vue/no-restricted-class': ['error', ...paletteClasses, ...pxClasses, ...clippingClasses],
      // No px in style attributes or template expressions.
      'vue/no-restricted-syntax': [
        'error',
        {
          selector: "VAttribute[directive=false][key.name='style'] > VLiteral[value=/\\dpx/]",
          message: 'Use rem, not px.',
        },
        {
          selector: 'Literal[value=/\\dpx\\b/]',
          message: 'Use rem, not px.',
        },
      ],
    },
  },
  {
    files: ['src/**/*.vue'],
    ignores: ['src/ui/**'],
    rules: {
      'vue/no-restricted-class': ['error', ...paletteClasses, ...pxClasses, ...clippingClasses, ...arbitraryClasses, ...typeClasses],
      'vue/no-restricted-html-elements': [
        'error',
        ...['input', 'textarea', 'select', 'button'].map((element) => ({
          element,
          message: `Use the shared component from src/ui instead of a raw <${element}>.`,
        })),
      ],
    },
  },
];
