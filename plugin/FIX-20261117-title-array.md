# FIX 2026-11-17 — IaSearchDoc.Title array tolerance (local redeploy of 0.3.0.8)

## Bug
Catalog builds aborted within seconds:
`[RetroTv] API-triggered catalog build failed: The JSON value could not be converted to System.String. Path: $.response.docs[3].title`
(same failure in the 2026-11-17 03:00 scheduled AutoBuild). No catalog.json was ever produced; guide stayed at 156 active channels.

## Root cause
`Catalog/InternetArchiveClient.cs`: `IaSearchDoc.Title` was typed `string?`, but Internet Archive's advancedsearch sometimes returns `title` as an ARRAY of strings. System.Text.Json threw during response deserialization, so one bad doc killed the whole search response — and the build (the search phase has no per-item guard).

## Change (one property, mirroring the metadata path)
- `IaSearchDoc.Title`: `string?` -> `JsonElement`, with an explanatory comment. Extraction for any future consumer is `CatalogBuilder.FirstString`, exactly like `IaMetadata.Title`.
- `IaSearchDoc.Identifier` deliberately left as `string`: IA's `identifier` is the single-valued unique-key field. Verified against IA's live response shape — 900 docs sampled across several collections/mediatypes, identifiers were scalar in 100% (arrays appear only in `title`). The search request only asks IA for `identifier` + `title`, so no other field of the model carries this risk.
- Nothing else changed. `IaSearchDoc.Title` had no consumers (the builder uses only `doc.Identifier` from search results; real titles come from per-item metadata), so no call sites needed edits.

## Local proof before deploy
- `dotnet build -c Release`: 0 errors, 1 warning (pre-existing CS8602 in LiveTvController.cs, untouched).
- Throwaway harness deserialized the exact failing shape (docs[3].title as an array, plus string/null/missing titles): parsed cleanly.

## Deploy (2026-11-17 ~19:39 EST, proven Dell-nested route, hidden windows)
- New DLL: 4,121,088 B, SHA256 `82ABA06D95456C0FD64662F005653D8146E0A56898F1996F92BA950B6E82397F` — SHA-verified on the Dell after transfer and again on Dayz after the swap ("HASH MATCH").
- Old DLL backed up in place: `Jellyfin.Plugin.RetroTv.dll.bak-20261117-titlefix` (the round-4 DLL).
- Jellyfin stopped (task-end + process kill), DLL swapped, restarted ONLY via `\JarvisJellyfinRun`. Guide page 200, Guide/Data 200. Post-restart log: "Guide loaded: 156 active channels" (19:39:23), break pool + weather + Live TV all normal, no RetroTv errors.
- Config XML untouched (read-only check: OutputFolder = `F:\IA-Channels\`, AutoBuildEnabled = true).

## Build trigger — NOT run (no legitimate server-side trigger without admin auth)
- `POST /RetroTv/Build` is `[Authorize(RequiresElevation)]`; a single anonymous probe returned HTTP 401. Jellyfin's ScheduledTasks API is admin-gated the same way. The plugin has no startup build.
- The dashboards' stored "Monitorapp" Jellyfin API key is stale (401 on every auth scheme — previous coordinator's verification); it was not retried, no key was created, and no login was attempted.
- Remaining triggers: (a) Michael clicks **Build Full** in the Retro TV plugin settings — one click, runs the fixed code; or (b) the **03:00 AutoBuild tonight** (AutoBuildEnabled = true) runs the fixed code unattended. Expected outcome either way: catalog.json written, guide rises from 156 to ~199 active channels (report the actual log number when it happens).

## Scripts added this fix
`dayz-rtv-deploy-titlefix.ps1` (deploy variant, backup suffix `-titlefix`), `dayz-rtv-buildtrigger.ps1`, `dayz-rtv-statecheck.ps1`, `dell-run-rtv-probe.ps1`.
