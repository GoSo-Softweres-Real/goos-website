# GoOS Dev Kit

Build **apps** and **games** that run inside the GoOS Gaming Console (portable USB) and the GoOS desktop.

## What is a GoOS package?

A package is a folder with two required files:

```
my-app/
  manifest.json     <- package metadata
  index.html        <- entry page (HTML5, runs in the GoOS frame / WebView2)
  goos-sdk.js       <- optional: copy of devkits/goos-sdk.js
```

Apps and games are plain HTML/CSS/JavaScript. GoOS opens the entry page inside its embedded Chromium frame
(WebView2) with **Back to Dashboard** and **Pop Out** buttons. Classic ES5 pages also work through the legacy
WebBrowser fallback.

## manifest.json

```json
{
  "id": "com.goso.myapp",
  "name": "My GoOS App",
  "type": "app",
  "version": "1.0.0",
  "icon": "🧩",
  "description": "What this app does",
  "category": "Tools",
  "entry": "index.html",
  "author": "Your name",
  "permissions": ["storage"]
}
```

- `type`: `app` or `game` (games are grouped under **Games**, apps under **Apps** in Library).
- `entry`: relative path to the HTML entry file.
- `icon`: an emoji shown on the GoOS tile.
- `permissions`: informational list (`storage` enables GoOS.data storage helpers).
- Full JSON schema: `manifest.schema.json`.

## Install / run

1. On the GoOS console open **Apps -> GoOS Dev Kit -> Install Dev Package (manifest.json)** (or Settings -> Dev Kit).
2. Pick your package folder. It is added to the **Library** in its group and appears in search and the AI Assistant.
3. Click the tile to launch it inside the GoOS frame.

Or copy the folder to `D:\devkits\projects\` on the USB and install from there.

## GoOS SDK (`goos-sdk.js`)

Include it in your entry page:

```html
<script src="goos-sdk.js"></script>
<script>
  GoOS.ready(function () {
    GoOS.data.set("highscore", 120);          // namespaced local data store (per package id)
    var score = GoOS.data.get("highscore", 0);
    GoOS.setTitle("My App - running in GoOS");
    document.getElementById("open").onclick = function () { GoOS.openApp("store"); };
  });
</script>
```

API:

| Call | Description |
| --- | --- |
| `GoOS.ready(fn)` | Runs fn when the SDK is ready. |
| `GoOS.id` | Package id (from `manifest.json` `id`, or folder name). |
| `GoOS.data.get(key, fallback)` / `set(key, value)` / `remove(key)` / `keys()` | Local **Data Store** namespaced to your package. |
| `GoOS.setTitle(text)` | Sets the frame page title. |
| `GoOS.openApp(name)` | Asks GoOS to open a console app (`home`, `store`, `settings`, `youtube`, `chatgpt`, `chrome`, `assistant`, `profile`, `update`, `datastore`, `devkit`). |
| `GoOS.close()` | Asks GoOS to return to the dashboard. |
| `GoOS.theme` | Read-only GoOS palette: `{ blue: "#2563EB", lightBlue: "#3B82F6", purple: "#7C3AED", lightPurple: "#8B5CF6", dark: "#0A1030" }`. |

On the GoOS Windows console the SDK uses `window.chrome.webview.postMessage` when available and falls back to
`localStorage` (`goos:<id>:<key>`) when opened in a normal browser or the legacy engine. The console listens for
`{ "goos": "openApp" | "close" | "dataSet" | "dataGet", ... }` messages from the frame.

## Templates and CLI

```bash
# Scaffold a new package from a template
node devkits/cli/goos-dev.mjs create app my-notes
node devkits/cli/goos-dev.mjs create game my-runner

# Validate a package folder
node devkits/cli/goos-dev.mjs validate my-notes
```

Or in GoOS: **Dev Kit -> Create App From Template / Create Game From Template** copies a template into
`devkits/projects/`.

## Using GoSo Store catalog items

The GoSo Store catalog has 3000 games and 3000 apps. Installed items are single-file HTML packages under
`games\goos-store\<game|app>\<id>.html`; use them as a minimal example of a GoOS frame app/game.

## Software Update API for developers

GoOS checks for updates using a JSON manifest (`GET <Update API URL>?channel=stable|beta|nightly`):

```json
{
  "version": "2.3.0",
  "channel": "stable",
  "notes": "Release notes...",
  "downloadUrl": "https://example.com/GoOS-2.3.0.exe",
  "sha256": "optional hex hash",
  "sizeBytes": 0,
  "publishedAt": "2026-12-21",
  "mandatory": false
}
```

Default URL: `https://raw.githubusercontent.com/GoSo-Softweres-Real/goos-website/main/api/software-update.json`
(repo file `api/software-update.json`; also mirrored at `website/api/software-update.json` for the GoOS website).
Offline fallback: `<USB>\update\software-update.json`.

## Android: Connect to GoSo Gaming Console USB

The Android app (**GoTonBuilder / DroidDeck**) has **Connect GoOS USB** (`ConnectGoOsUsbActivity`):

- Lists attached USB devices and storage volumes (USB OTG).
- Detects a GoSo Gaming Console USB by marker files (`GoOS.exe`, `README-GoOS.txt`, `GOOS_CONSOLE`, `tracker/tracker.html`).
- Reads games from `<usb>/games` and opens the GoOS Desktop connected to that USB root.
- "Grant All Files Access" button opens the Android all-files permission screen when needed (Android 11+).
