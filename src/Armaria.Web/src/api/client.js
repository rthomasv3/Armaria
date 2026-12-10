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
// the server down, or no answer within the caller's time limit) becomes an ApiError with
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

// `timeout` (ms; 0 for none): how long to wait for the server to start answering.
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

// `timeout` (ms): give up when the server hasn't started answering by then, as unreachable
// (the first session check; everything else waits as long as the browser does).
export function apiGet(path, { timeout = 0 } = {}) {
  return request('GET', path, undefined, 'application/json', false, timeout);
}

// For plain-text responses (log files).
export function apiGetText(path) {
  return request('GET', path, undefined, 'text/plain');
}

export function apiPost(path, body) {
  return request('POST', path, body);
}

// keepalive: the request outlives the page (sent as the tab closes). The browser limits
// such requests to small bodies (64 KB in all).
export function apiPut(path, body, { keepalive = false } = {}) {
  return request('PUT', path, body, 'application/json', keepalive);
}

// A file as a Blob (a book for the reader). onProgress(fraction) is called as it arrives
// when the server says how big it is. The browser's cache revalidates it by its ETag, so
// opening the same file again downloads nothing.
export async function apiGetFile(path, onProgress) {
  const response = await send(path, { method: 'GET' });
  if (!response.ok) {
    throw await failure('GET', path, response);
  }
  const total = Number(response.headers.get('Content-Length'));
  if (!onProgress || !total || !response.body) {
    return response.blob();
  }
  const reader = response.body.getReader();
  const chunks = [];
  let received = 0;
  for (;;) {
    const { done, value } = await reader.read();
    if (done) {
      break;
    }
    chunks.push(value);
    received += value.length;
    onProgress(Math.min(1, received / total));
  }
  return new Blob(chunks, { type: response.headers.get('Content-Type') ?? '' });
}

// Bytes start..end (inclusive) of a file: { bytes (Uint8Array), total }. A server that
// answers with the whole file (200, no range support) gives all of it.
export async function apiGetRange(path, start, end) {
  const response = await send(path, { method: 'GET', headers: { Range: `bytes=${start}-${end}` } });
  if (!response.ok) {
    throw await failure('GET', path, response);
  }
  const bytes = new Uint8Array(await response.arrayBuffer());
  const total = response.status === 206 ? Number(response.headers.get('Content-Range')?.split('/')[1]) : bytes.length;
  return { bytes, total: Number.isFinite(total) ? total : bytes.length, whole: response.status !== 206 };
}

export function apiDelete(path) {
  return request('DELETE', path);
}
