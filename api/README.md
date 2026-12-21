# GoOS API

## Software Update API

`GET /api/software-update.json?channel=stable|beta|nightly` (static JSON manifest)

The GoOS console (Settings / Software Update screen) fetches this manifest and compares `version` with its own.
The default URL is the raw GitHub copy of this file; the GoOS website mirrors it at `/api/software-update.json`.

Fields: `version`, `channel`, `notes`, `downloadUrl`, `sha256` (optional), `sizeBytes`, `publishedAt`, `mandatory`.

Offline fallback used by GoOS: `<USB>\update\software-update.json`.

## GoSo Store catalog

The GoSo Store catalog (3000 games + 3000 apps) is generated deterministically inside the console
(`GoSoCatalog` in `windows/GoOSConsoleApp/GoOsServices.cs`). Installed items are stored per-item under
`<USB>\games\goos-store\<game|app>\<id>.html` and tracked in `data\store.json`.
