import { watch } from 'vue';
import { ApiError } from './api/client.js';
import { sendErrorReport } from './api/errors.js';
import { useSessionStore } from './stores/session.js';

// The web app's own errors, sent to the server's log (Settings → Logs): a phone or tablet
// shows nobody its console, so without this an error there leaves no trace. Reported:
// errors nothing caught, promise rejections nothing handled, errors in components (their
// setup, rendering, watchers and event handlers, which Vue catches itself), navigations
// that failed, and what the code hands over with `reportError`. Each still goes to the
// console as before.
//
// Only while someone is signed in (the server takes reports from its users). The same
// error is sent once per page load, and at most `perLoad` in all, so a page failing in a
// loop doesn't fill the log. A report the server can't be reached for waits on the device
// (the last `heldMax`, per user) and goes when it's back: after the next start, when the
// browser is online again, or behind the next report that gets through.
const perLoad = 20;
const heldMax = 10;
const messageMax = 1000;
const stackMax = 6000;

const seen = new Set();
let counted = 0;
let session = null;

// What the browser says when nothing is wrong, or tells us nothing: its own note about
// ResizeObserver, and an error in another site's script.
const noise = [/^ResizeObserver loop/, /^Script error\.?$/];

// `source` says what caught it: "uncaught error", or a sentence from the code that did.
export function reportError(error, source) {
  try {
    const report = describe(error, source);
    if (!report || !session) {
      return;
    }
    const key = `${report.source}|${report.message}|${report.stack.split('\n', 1)[0]}`;
    if (seen.has(key) || counted >= perLoad) {
      return;
    }
    seen.add(key);
    counted++;
    deliver(report);
  } catch {
    // Reporting must never be the next error.
  }
}

function describe(error, source) {
  // Expected, and handled where they matter: no connection, a session that ended, a
  // request called off.
  if ((error instanceof ApiError && (error.unreachable || error.status === 401)) || error?.name === 'AbortError') {
    return null;
  }
  let message;
  if (error instanceof ApiError) {
    message = `ApiError ${error.status} ${error.code}: ${error.message}`;
  } else if (error instanceof Error) {
    message = `${error.name}: ${error.message}`;
  } else if (typeof error === 'string') {
    message = error;
  } else {
    message = `Not an Error: ${text(error)}`;
  }
  if (!message.trim() || noise.some((pattern) => pattern.test(message))) {
    return null;
  }
  // Chromium's stacks begin with the message; the others' don't.
  let stack = typeof error?.stack === 'string' ? error.stack : '';
  const first = stack.split('\n', 1)[0];
  if (first && message.startsWith(first.trim())) {
    stack = stack.slice(first.length + 1);
  }
  return {
    message: whole(message, messageMax),
    stack: whole(stack, stackMax),
    source,
    page: location.pathname,
    version: import.meta.env.APP_VERSION,
    screen: `${window.innerWidth}x${window.innerHeight}`,
    installed: window.matchMedia('(display-mode: standalone)').matches || navigator.standalone === true,
    at: Date.now(),
  };
}

// The first `max` characters, with nothing left in halves: a character outside the basic
// plane (an emoji) is two units, and a cut between them, or a stray half already in the
// text, is text the server can't read. A half becomes the replacement character.
const isHigh = (code) => code >= 0xd800 && code <= 0xdbff;
const isLow = (code) => code >= 0xdc00 && code <= 0xdfff;
const replacement = String.fromCharCode(0xfffd);
function whole(value, max) {
  let result = '';
  for (let i = 0; i < value.length && i < max; i++) {
    const code = value.charCodeAt(i);
    if (isHigh(code) && i + 1 < max && isLow(value.charCodeAt(i + 1))) {
      result += value[i] + value[i + 1];
      i++;
    } else {
      result += isHigh(code) || isLow(code) ? replacement : value[i];
    }
  }
  return result;
}

function text(value) {
  try {
    return JSON.stringify(value) ?? String(value);
  } catch {
    return String(value);
  }
}

async function deliver(report) {
  const user = session.user;
  if (!user) {
    return;
  }
  try {
    await sendErrorReport(report);
  } catch (error) {
    // Unreachable: it waits. Refused (too many, too long, signed out): it's dropped.
    if (error?.unreachable) {
      hold(user.id, report);
    }
    return;
  }
  sendHeld();
}

// Reports waiting on the device, oldest first.
const heldKey = (userId) => `armaria.errorReports.${userId}`;

function readHeld(userId) {
  try {
    const list = JSON.parse(localStorage.getItem(heldKey(userId)));
    return Array.isArray(list) ? list : [];
  } catch {
    return [];
  }
}

function writeHeld(userId, list) {
  try {
    if (list.length) {
      localStorage.setItem(heldKey(userId), JSON.stringify(list.slice(-heldMax)));
    } else {
      localStorage.removeItem(heldKey(userId));
    }
  } catch {
    // No room, or no storage (a private window): they're lost.
  }
}

function hold(userId, report) {
  writeHeld(userId, [...readHeld(userId), report]);
}

let sending = false;
async function sendHeld() {
  const user = session?.user;
  if (!user || sending) {
    return;
  }
  sending = true;
  try {
    let list = readHeld(user.id);
    while (list.length) {
      try {
        await sendErrorReport(list[0]);
      } catch (error) {
        if (error?.unreachable) {
          return;
        }
      }
      // Sent or refused: either way it's done with. Read again, since one may have been
      // added meanwhile.
      list = readHeld(user.id).slice(1);
      writeHeld(user.id, list);
    }
  } finally {
    sending = false;
  }
}

// Call once, before the app is mounted.
export function startErrorReports({ app, router, pinia }) {
  session = useSessionStore(pinia);

  window.addEventListener('error', (event) => {
    // With no error object (a syntax error in a script, say), where it was is all there is.
    const where = event.filename ? ` (${event.filename}:${event.lineno}:${event.colno})` : '';
    reportError(event.error ?? `${event.message}${where}`, 'uncaught error');
  });
  window.addEventListener('unhandledrejection', (event) => reportError(event.reason, 'unhandled promise rejection'));

  // Vue catches what its components throw and, with no handler, only writes it to the
  // console. `info` names where: a word in development, in a build a link ending in a code.
  app.config.errorHandler = (error, instance, info) => {
    console.error(error);
    const name = instance?.$options?.__name;
    const where = String(info ?? '').replace(/^.*#/, '');
    reportError(error, `component error${name ? ` in ${name}` : ''}${where ? ` (${where})` : ''}`);
  };

  // A navigation that threw (a guard, or a page's code that didn't load): the router stays
  // on the page it was on, which looks like nothing happening.
  router.onError((error, to) => {
    console.error(error);
    reportError(error, `navigation error going to ${to?.path ?? 'another page'}`);
  });

  watch(() => session.user?.id, sendHeld, { immediate: true });
  window.addEventListener('online', sendHeld);
}
