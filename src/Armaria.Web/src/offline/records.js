// The device's own database (IndexedDB 'armaria'): what it keeps for reading offline.
// Store 'downloads': one record per downloaded file per user (stores/downloads.js says what
// a record holds), keyed `${userId}:${fileId}`, indexed by user. Store 'queue': reading
// changes made while the server couldn't be reached, waiting to be sent
// (stores/progressQueue.js says what an item holds), keyed by what it replaces, indexed by
// user.

const name = 'armaria';
const version = 2;
let opening = null;

function open() {
  opening ??= new Promise((resolve, reject) => {
    const request = indexedDB.open(name, version);
    request.onupgradeneeded = () => {
      const db = request.result;
      if (!db.objectStoreNames.contains('downloads')) {
        db.createObjectStore('downloads', { keyPath: 'key' }).createIndex('userId', 'userId');
      }
      if (!db.objectStoreNames.contains('queue')) {
        db.createObjectStore('queue', { keyPath: 'key' }).createIndex('userId', 'userId');
      }
    };
    request.onsuccess = () => resolve(request.result);
    request.onerror = () => {
      opening = null;
      reject(request.error);
    };
  });
  return opening;
}

function done(request) {
  return new Promise((resolve, reject) => {
    request.onsuccess = () => resolve(request.result);
    request.onerror = () => reject(request.error);
  });
}

async function store(mode, which = 'downloads') {
  return (await open()).transaction(which, mode).objectStore(which);
}

export function recordKey(userId, fileId) {
  return `${userId}:${fileId}`;
}

// Every record of a user's.
export async function listRecords(userId) {
  return done((await store('readonly')).index('userId').getAll(userId));
}

export async function putRecord(record) {
  await done((await store('readwrite')).put(record));
}

export async function deleteRecord(key) {
  await done((await store('readwrite')).delete(key));
}

// The queue: every waiting item of a user's, putting one (replacing the item with its key),
// and deleting one.
export async function listQueued(userId) {
  return done((await store('readonly', 'queue')).index('userId').getAll(userId));
}

export async function putQueued(item) {
  await done((await store('readwrite', 'queue')).put(item));
}

export async function deleteQueued(key) {
  await done((await store('readwrite', 'queue')).delete(key));
}
