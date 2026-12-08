// The browser implementation of the platform interface (see ./index.js).

// Book storage lives in the origin private file system (OPFS): a folder tree only this site
// can see, not the user's own files. Paths are '/'-separated ('downloads/3/12-ab12cd34').
async function folder(parts, create) {
  let dir = await navigator.storage.getDirectory();
  for (const part of parts) {
    dir = await dir.getDirectoryHandle(part, { create });
  }
  return dir;
}

async function fileHandle(path, create) {
  const parts = path.split('/');
  const name = parts.pop();
  const dir = await folder(parts, create);
  return dir.getFileHandle(name, { create });
}

function isNotFound(e) {
  return e?.name === 'NotFoundError' || e?.name === 'TypeMismatchError';
}

const storage = {
  // Writing files from the page needs createWritable (Chrome 86, Firefox 111, Safari 26).
  supported:
    typeof navigator !== 'undefined' &&
    typeof navigator.storage?.getDirectory === 'function' &&
    typeof FileSystemFileHandle !== 'undefined' &&
    'createWritable' in FileSystemFileHandle.prototype,

  // A file to write into: { size (bytes already there), write(bytes), close(), abort() }.
  // `append` keeps what's there and writes after it (a paused download); otherwise it
  // starts empty.
  async open(path, { append = false } = {}) {
    const handle = await fileHandle(path, true);
    const size = append ? (await handle.getFile()).size : 0;
    const stream = await handle.createWritable({ keepExistingData: append });
    if (append) {
      await stream.seek(size);
    }
    return {
      size,
      write: (bytes) => stream.write(bytes),
      close: () => stream.close(),
      abort: () => stream.abort(),
    };
  },

  // The file as a File (read lazily, like any File), or null when it isn't there.
  async read(path) {
    try {
      return await (await fileHandle(path, false)).getFile();
    } catch (e) {
      if (isNotFound(e)) {
        return null;
      }
      throw e;
    }
  },

  async remove(path) {
    const parts = path.split('/');
    const name = parts.pop();
    try {
      await (await folder(parts, false)).removeEntry(name, { recursive: true });
    } catch (e) {
      if (!isNotFound(e)) {
        throw e;
      }
    }
  },

  // The names in a folder ([] when there's no such folder).
  async list(path) {
    const names = [];
    try {
      for await (const name of (await folder(path.split('/'), false)).keys()) {
        names.push(name);
      }
    } catch (e) {
      if (!isNotFound(e)) {
        throw e;
      }
    }
    return names;
  },

  // Asks the browser not to clear this site's storage under pressure (granted or refused
  // without a prompt in Chromium and Safari; Firefox asks). Resolves true when it's kept.
  async persist() {
    try {
      return (await navigator.storage.persisted()) || (await navigator.storage.persist());
    } catch {
      return false;
    }
  },

  async persisted() {
    try {
      return await navigator.storage.persisted();
    } catch {
      return false;
    }
  },

  // { usage, quota } in bytes, as the browser estimates them (null when it won't say).
  async estimate() {
    try {
      const { usage, quota } = await navigator.storage.estimate();
      return { usage, quota };
    } catch {
      return null;
    }
  },
};

export const web = {
  name: 'web',

  // Every API request goes through here. In the browser the server is the page's own
  // origin and the session is a cookie, so this is plain fetch.
  apiFetch(path, init) {
    return fetch(path, { credentials: 'same-origin', ...init });
  },

  // A WebSocket to this server; the session cookie goes with it.
  openSocket(path) {
    const scheme = location.protocol === 'https:' ? 'wss' : 'ws';
    return new WebSocket(`${scheme}://${location.host}${path}`);
  },

  // Books kept on this device (downloads), see `storage` above.
  storage,

  // One file from the browser's picker (on phones: the photo library or camera for
  // images). Resolves with the File, or null when the picker is closed without one.
  // Must be called from a tap or click.
  pickFile({ accept } = {}) {
    return new Promise((resolve) => {
      const input = document.createElement('input');
      input.type = 'file';
      if (accept) {
        input.accept = accept;
      }
      input.addEventListener('change', () => resolve(input.files?.[0] ?? null), { once: true });
      input.addEventListener('cancel', () => resolve(null), { once: true });
      input.click();
    });
  },
};
