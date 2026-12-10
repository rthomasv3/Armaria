import { execFileSync } from 'node:child_process';
import crypto from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { defineConfig } from 'vite';
import vue from '@vitejs/plugin-vue';
import tailwindcss from '@tailwindcss/vite';
import Icons from 'unplugin-icons/vite';
import { FileSystemIconLoader } from 'unplugin-icons/loaders';

// The server port from Armaria.Server/Properties/launchSettings.json.
const SERVER = 'http://localhost:5280';

// This build's version, worked out as the server's build does (src/Directory.Build.targets):
// <Version> from src/Directory.Build.props, as it is for a release (ARMARIA_RELEASE=true),
// else with the commit added: ARMARIA_COMMIT (the container build), else git's ("-dirty"
// with uncommitted changes in src/ or the Dockerfile), else "local". Settings -> About
// compares it with the server's to tell whether this device runs the build being served.
function appVersion() {
  const props = fs.readFileSync(fileURLToPath(new URL('../Directory.Build.props', import.meta.url)), 'utf8');
  const version = props.match(/<Version>([^<]+)<\/Version>/)[1].trim();
  if (process.env.ARMARIA_RELEASE === 'true') {
    return version;
  }
  let commit = process.env.ARMARIA_COMMIT;
  if (!commit) {
    const root = fileURLToPath(new URL('../..', import.meta.url));
    const git = (...args) => execFileSync('git', args, { cwd: root, encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] }).trim();
    try {
      commit = git('rev-parse', '--short', 'HEAD');
      if (git('status', '--porcelain', '--', 'src', 'Dockerfile')) {
        commit += '-dirty';
      }
    } catch {
      commit = 'local';
    }
  }
  return `${version}+${commit}`;
}

// pdf.js's data files, which it fetches as a PDF needs them: character maps (CJK text), the
// standard 14 fonts (PDFs that name Times or Helvetica without embedding them) and its image
// decoders (JPEG 2000, JBIG2). Served at /pdfjs/ in development, copied there in the build.
const pdfjsDir = fileURLToPath(new URL('./node_modules/pdfjs-dist/', import.meta.url));
const pdfjsData = /^(cmaps|standard_fonts|wasm)\/[\w.-]+\.(bcmap|pfb|ttf|wasm)$/;
function pdfjsFiles() {
  return {
    name: 'pdfjs-files',
    configureServer(server) {
      server.middlewares.use('/pdfjs/', (req, res, next) => {
        const rel = decodeURIComponent(req.url.split('?')[0]).replace(/^\/+/, '');
        if (!pdfjsData.test(rel)) {
          return next();
        }
        res.setHeader('Content-Type', rel.endsWith('.wasm') ? 'application/wasm' : 'application/octet-stream');
        fs.createReadStream(path.join(pdfjsDir, rel)).on('error', () => next()).pipe(res);
      });
    },
    writeBundle(options) {
      for (const dir of ['cmaps', 'standard_fonts', 'wasm']) {
        for (const name of fs.readdirSync(path.join(pdfjsDir, dir))) {
          if (pdfjsData.test(`${dir}/${name}`)) {
            fs.mkdirSync(path.join(options.dir, 'pdfjs', dir), { recursive: true });
            fs.copyFileSync(path.join(pdfjsDir, dir, name), path.join(options.dir, 'pdfjs', dir, name));
          }
        }
      }
    },
  };
}

// pdf.js's viewer stylesheet is written for its own full viewer page: next to the rules our
// PDF reader needs (pages, text layer, links) it has global ones with plain names
// (`.sidebar`, `.dialog`, `.hidden` inside them, variables on `:root`) that restyled the app's
// own sidebar once a PDF had been opened. Every rule is nested under `.pdf-book` (the reader's
// page area, reader/pdfBook.js), with its `:root` variables set there instead.
function pdfjsStylesScoped() {
  return {
    name: 'pdfjs-styles-scoped',
    enforce: 'pre',
    transform(code, id) {
      if (!/pdfjs-dist\/legacy\/web\/pdf_viewer\.css(\?|$)/.test(id)) {
        return null;
      }
      return { code: `.pdf-book {\n${code.replaceAll(':root', '&')}\n}\n`, map: null };
    },
  };
}

// The service worker (src/sw.js), written to /sw.js after
// everything else is in the build folder (pdf.js's files included): the list of files it
// keeps, each with a revision (a hash of its bytes), and a version over all of them. The
// reading fonts other than Source Serif 4 (the UI font, also the default reading font) are
// kept only once used, so they're listed apart. Build only: in development nothing
// registers it.
function serviceWorker() {
  const source = fileURLToPath(new URL('./src/sw.js', import.meta.url));
  return {
    name: 'service-worker',
    apply: 'build',
    writeBundle: {
      order: 'post',
      sequential: true,
      handler(options) {
        const root = options.dir;
        const files = [];
        (function walk(dir) {
          for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
            const full = path.join(dir, entry.name);
            if (entry.isDirectory()) {
              walk(full);
            } else {
              files.push('/' + path.relative(root, full).split(path.sep).join('/'));
            }
          }
        })(root);
        files.sort();
        const precache = [];
        const fonts = [];
        for (const file of files) {
          // Not kept on the device: the service worker itself, and the iOS launch screens
          // (iOS fetches the one it needs when the app is added to the home screen).
          if (file === '/sw.js' || file.startsWith('/launch/')) {
            continue;
          }
          if (file.endsWith('.woff2') && !file.startsWith('/assets/source-serif-4-')) {
            fonts.push(file);
            continue;
          }
          const bytes = fs.readFileSync(path.join(root, file));
          precache.push([file, crypto.createHash('sha256').update(bytes).digest('hex').slice(0, 12)]);
        }
        const version = crypto.createHash('sha256').update(JSON.stringify([precache, fonts])).digest('hex').slice(0, 12);
        const header =
          `const VERSION = ${JSON.stringify(version)};\n` +
          `const PRECACHE = ${JSON.stringify(precache)};\n` +
          `const FONTS = ${JSON.stringify(fonts)};\n\n`;
        fs.writeFileSync(path.join(root, 'sw.js'), header + fs.readFileSync(source, 'utf8'));
      },
    },
  };
}

// iOS launch screens: the image iOS shows while the installed app starts (Android makes its
// own from the manifest). One <link rel="apple-touch-startup-image"> in index.html for each
// screen in icon/launch-screens.txt, upright and on its side, light and dark; iOS takes the
// one whose media query matches the device exactly, and shows its plain screen when none
// does. The theme is always part of the query, so if a version of iOS doesn't follow it,
// nothing matches and the plain screen shows, rather than a light image on a dark device.
// The images are made by icon/render.sh from the same list (public/launch/).
function launchScreens() {
  const list = fileURLToPath(new URL('./icon/launch-screens.txt', import.meta.url));
  return {
    name: 'launch-screens',
    transformIndexHtml() {
      const tags = [];
      for (const line of fs.readFileSync(list, 'utf8').split('\n')) {
        const [, width, height, scale] = line.split('#')[0].trim().split(/\s+/).map(Number);
        if (!scale) {
          continue;
        }
        const ways = [
          ['portrait', width * scale, height * scale],
          ['landscape', height * scale, width * scale],
        ];
        for (const theme of ['light', 'dark']) {
          for (const [orientation, across, down] of ways) {
            tags.push({
              tag: 'link',
              attrs: {
                rel: 'apple-touch-startup-image',
                href: `/launch/launch-${across}x${down}-${theme}.png`,
                // iOS gives device-width and device-height as held upright, whichever way up it is.
                media: `(device-width: ${width}px) and (device-height: ${height}px) and (-webkit-device-pixel-ratio: ${scale}) and (orientation: ${orientation}) and (prefers-color-scheme: ${theme})`,
              },
              injectTo: 'head',
            });
          }
        }
      }
      return tags;
    },
  };
}

export default defineConfig({
  plugins: [
    pdfjsFiles(),
    pdfjsStylesScoped(),
    launchScreens(),
    serviceWorker(),
    vue(),
    tailwindcss(),
    // Icons are imported explicitly (`import IconHome from '~icons/lucide/house'`) and
    // compiled at build time, so only the ones used are bundled. `armaria` is our own
    // collection for icons Lucide doesn't have (src/icons/*.svg).
    Icons({
      compiler: 'vue3',
      scale: 1.25,
      customCollections: {
        armaria: FileSystemIconLoader('./src/icons'),
      },
    }),
  ],
  resolve: {
    alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) },
  },
  // Which build this copy of the app is (Settings -> About).
  define: {
    'import.meta.env.APP_VERSION': JSON.stringify(appVersion()),
  },
  server: {
    port: 5173,
    strictPort: true,
    // In development the API runs separately; in production the server hosts this app
    // and /api is the same origin. ws: the live-updates WebSocket (/api/live/v1).
    // The device protocols too, so the addresses Add e-reader shows work against 5173.
    proxy: { '/api': { target: SERVER, ws: true }, '/covers': SERVER, '/opds': SERVER, '/kosync': SERVER },
  },
  build: {
    // The server serves the built app from its wwwroot (git-ignored build output).
    outDir: '../Armaria.Server/wwwroot',
    emptyOutDir: true,
  },
});
