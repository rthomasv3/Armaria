// The platform interface: the one module for anything that differs between the browser
// and the native apps (Galdr.Native). Everything else is shared code that imports
// `platform` and never checks which one it's running in.
//
// Each implementation has the same functions. Today:
//   apiFetch(path, init)  every API request (the native app adds its server address and token)
//   pickFile({ accept })  one file the user picks (a cover image), or null if they don't
//   openSocket(path)      a WebSocket to the server (the live-updates hints)
//   storage               book files kept on the device (downloads): open (write, resuming),
//                         read, remove, list; persist / persisted / estimate. OPFS in the
//                         browser, the filesystem natively.
// Added when the phase that needs them arrives:
//   receiving shared files: Web Share Target on Android, the share sheet natively
//   the server address: implicit in the browser, configured on first launch natively

import { web } from './web.js';

// The native shell will be detected here and its implementation picked instead.
export const platform = web;
