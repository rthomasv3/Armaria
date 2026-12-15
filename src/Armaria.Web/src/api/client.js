// The single place API requests go through. The platform interface supplies the
// transport, so the native apps' server address and token plug in there.

import { platform } from '../platform/index.js';

// A failed API call. `code` is the server's stable problem code ("invalid-credentials");
// `message` is its human-readable detail when there is one.
export class ApiError extends Error {
  constructor(status, code, message) {
    super(message);
    this.status = status;
    this.code = code;
  }

  // The server couldn't be reached: no connection (status 0, from `send`), or a proxy in
  // front of it answering for a server that's down (502-504; Cloudflare's 520-530).
  get unreachable() {
    return this.status === 0 || (this.status >= 502 && this.status <= 504) || (this.status >= 520 && this.status <= 530);
  }
}

// Every request goes out through here. A request that never got an answer (no connection,
// the server down, or no answer within the time limit) becomes an ApiError with
// status 0, so callers can tell "offline" from a refusal; an aborted request stays an
// AbortError.
async function send(path, init) {
  try {
    return await platform.apiFetch(path, init);
  } catch (e) {
    if (e instanceof TypeError) {
      throw new ApiError(0, 'unreachable', 'Couldn’t reach the server.');
    }
    throw e;
  }
}

// Called when a request comes back 401: the session ended (expired, or signed out on
// another device). Sign-in and setup answer 401 for a wrong password or code, and
// /sessions/v1/current for "not signed in", so those are left to their callers.
let unauthorizedHandler = null;

export function setUnauthorizedHandler(handler) {
  unauthorizedHandler = handler;
}

// The session ended, found out some other way than a 401 (the account check after the live
// connection dropped): the same as a 401.
export function sessionEnded() {
  unauthorizedHandler?.();
}

function endsSession(path) {
  return !path.startsWith('/api/sessions/v1') && !path.startsWith('/api/setup/v1');
}

// Turns a failed response into an ApiError (and a 401 into signing out).
async function failure(method, path, response) {
  if (response.status === 401 && unauthorizedHandler && endsSession(path)) {
    unauthorizedHandler();
  }
  let problem = {};
  try {
    problem = await response.json();
  } catch {
    // No JSON body; fall back to the status alone.
  }
  return new ApiError(
    response.status,
    problem.code ?? 'error',
    problem.detail ?? problem.title ?? `${method} ${path} failed: ${response.status}`,
  );
}

// How long a request waits for the server to start answering before it counts as
// unreachable. A server that takes connections and never answers (hung, paused, behind a
// proxy that waits) would otherwise leave a page loading for as long as the browser waits;
// with the limit, pages show that the server can't be reached, the reader opens a
// downloaded copy, and reading changes go to the queue. Long enough for a NAS waking its
// disks. Not for requests that are slow by nature (`noLimit`): a file on its way up, and
// what the server itself waits on other sites for (Identify, covers, Refresh).
export const answerLimit = 20000;
export const noLimit = 0;

// `timeout` (ms; noLimit for none): how long to wait for the server to start answering.
async function request(method, path, body, accept = 'application/json', keepalive = false, timeout = 0) {
  const options = { method, headers: { Accept: accept }, keepalive };
  if (body instanceof Blob) {
    // A file (an uploaded cover) is sent as it is.
    options.headers['Content-Type'] = body.type || 'application/octet-stream';
    options.body = body;
  } else if (body !== undefined) {
    options.headers['Content-Type'] = 'application/json';
    options.body = JSON.stringify(body);
  }

  let timedOut = false;
  let timer = 0;
  if (timeout > 0) {
    const controller = new AbortController();
    options.signal = controller.signal;
    timer = setTimeout(() => {
      timedOut = true;
      controller.abort();
    }, timeout);
  }
  let response;
  try {
    response = await send(path, options);
  } catch (e) {
    if (timedOut) {
      throw new ApiError(0, 'unreachable', 'The server took too long to answer.');
    }
    throw e;
  } finally {
    clearTimeout(timer);
  }
  if (!response.ok) {
    throw await failure(method, path, response);
  }
  if (response.status === 204) {
    return null;
  }
  return accept === 'application/json' ? response.json() : response.text();
}

// `timeout` (ms) on each of these: give up when the server hasn't started answering by
// then, as unreachable. answerLimit unless the caller says otherwise (the first session
// check waits less; `noLimit` for what's slow by nature).
export function apiGet(path, { timeout = answerLimit } = {}) {
  return request('GET', path, undefined, 'application/json', false, timeout);
}

// For plain-text responses (log files).
export function apiGetText(path) {
  return request('GET', path, undefined, 'text/plain', false, answerLimit);
}

export function apiPost(path, body, { timeout = answerLimit } = {}) {
  return request('POST', path, body, 'application/json', false, timeout);
}

// keepalive: the request outlives the page (sent as the tab closes). The browser limits
// such requests to small bodies (64 KB in all).
export function apiPut(path, body, { keepalive = false, timeout = answerLimit } = {}) {
  return request('PUT', path, body, 'application/json', keepalive, timeout);
}

// A file as a Blob (a book for the reader, a comic's page). onProgress(fraction) is called as
// it arrives when the server says how big it is. The browser's cache revalidates it by its
// ETag, so opening the same file again downloads nothing. However long it takes, it gives up
// as unreachable only when the server sends nothing for answerLimit (see quietWatch).
export async function apiGetFile(path, onProgress) {
  const watch = quietWatch(answerLimit);
  try {
    const response = await send(path, { method: 'GET', signal: watch.signal });
    watch.heard();
    if (!response.ok) {
      throw await failure('GET', path, response);
    }
    if (!response.body) {
      return await response.blob();
    }
    const total = Number(response.headers.get('Content-Length'));
    const chunks = await readChunks(response, (received) => {
      watch.heard();
      if (onProgress && total) {
        onProgress(Math.min(1, received / total));
      }
    });
    return new Blob(chunks, { type: response.headers.get('Content-Type') ?? '' });
  } catch (e) {
    throw watch.problem(e);
  } finally {
    watch.end();
  }
}

// Bytes start..end (inclusive) of a file: { bytes (Uint8Array), total }. A server that
// answers with the whole file (200, no range support) gives all of it.
// Gives up as unreachable when the server sends nothing for answerLimit, before it starts
// answering or part-way through (see quietWatch), and when the connection is lost part-way.
export async function apiGetRange(path, start, end) {
  const watch = quietWatch(answerLimit);
  try {
    const response = await send(path, { method: 'GET', headers: { Range: `bytes=${start}-${end}` }, signal: watch.signal });
    watch.heard();
    if (!response.ok) {
      throw await failure('GET', path, response);
    }
    const bytes = response.body ? joined(await readChunks(response, watch.heard)) : new Uint8Array(await response.arrayBuffer());
    const total = response.status === 206 ? Number(response.headers.get('Content-Range')?.split('/')[1]) : bytes.length;
    return { bytes, total: Number.isFinite(total) ? total : bytes.length, whole: response.status !== 206 };
  } catch (e) {
    throw watch.problem(e);
  } finally {
    watch.end();
  }
}

// A time limit for an answer too big for one: the request is aborted once the server has
// sent nothing for `ms`, counted again from every piece of data (`heard()`), so a slow
// connection is never cut off and a server that stops part-way is. The request takes
// `signal`, or the caller's own `controller` is given (one it can also cancel with). `quiet`
// says the limit ended the request; `problem(e)` is what to throw for what it threw: an
// unreachable ApiError for the limit or a lost connection, else `e`; `end()` when the
// answer is all here.
export function quietWatch(ms, controller = new AbortController()) {
  let timer = 0;
  const watch = {
    signal: controller.signal,
    quiet: false,
    heard() {
      clearTimeout(timer);
      timer = setTimeout(() => {
        watch.quiet = true;
        controller.abort();
      }, ms);
    },
    problem(e) {
      if (watch.quiet) {
        return new ApiError(0, 'unreachable', 'The server took too long to answer.');
      }
      return e instanceof TypeError ? new ApiError(0, 'unreachable', 'Couldn’t reach the server.') : e;
    },
    end() {
      clearTimeout(timer);
    },
  };
  watch.heard();
  return watch;
}

// A response's body as the pieces it arrived in, `heard(received)` called for each with the
// bytes so far.
async function readChunks(response, heard) {
  const reader = response.body.getReader();
  const chunks = [];
  let received = 0;
  for (;;) {
    const { done, value } = await reader.read();
    if (done) {
      return chunks;
    }
    chunks.push(value);
    received += value.length;
    heard(received);
  }
}

// Pieces of bytes as one Uint8Array.
function joined(chunks) {
  // One piece that is its whole buffer needs no copy.
  if (chunks.length === 1 && chunks[0].byteOffset === 0 && chunks[0].byteLength === chunks[0].buffer.byteLength) {
    return chunks[0];
  }
  const bytes = new Uint8Array(chunks.reduce((sum, chunk) => sum + chunk.length, 0));
  let at = 0;
  for (const chunk of chunks) {
    bytes.set(chunk, at);
    at += chunk.length;
  }
  return bytes;
}

export function apiDelete(path, { timeout = answerLimit } = {}) {
  return request('DELETE', path, undefined, 'application/json', false, timeout);
}
