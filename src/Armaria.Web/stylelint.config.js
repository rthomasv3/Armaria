// Only our own rules, like ESLint: no preset is extended. This covers the global CSS
// and every <style> block in .vue files (which ESLint can't see).

const palette =
  'slate|gray|zinc|neutral|stone|red|orange|amber|yellow|lime|green|emerald|teal|cyan|sky|blue|indigo|violet|purple|fuchsia|pink|rose|black|white';

const rules = {
  // rem or em, never px. Hairline borders and outlines are the exception.
  'unit-disallowed-list': [
    ['px'],
    {
      ignoreProperties: {
        px: ['/^border(-(top|right|bottom|left|block|inline)(-(start|end))?)?(-width)?$/', '/^outline(-width)?$/'],
      },
    },
  ],
  // Colors come from the theme tokens.
  'color-no-hex': true,
  'function-disallowed-list': ['rgb', 'rgba', 'hsl', 'hsla'],
  // Raw palette variables (var(--color-zinc-800)) only in theme.css.
  'declaration-property-value-disallowed-list': {
    '/.*/': [`/--color-(${palette})(-\\d+)?\\b/`],
  },
};

export default {
  rules,
  overrides: [
    {
      files: ['**/*.vue'],
      customSyntax: 'postcss-html',
    },
    {
      // The theme defines the tokens from the palette.
      files: ['src/theme.css'],
      rules: { 'declaration-property-value-disallowed-list': null },
    },
  ],
};
