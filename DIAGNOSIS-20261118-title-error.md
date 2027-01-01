# DIAGNOSIS 2026-11-18 — Retro TV catalog build STILL fails with the docs[N].title error after the title fix

Read-only diagnosis. Nothing was edited, deployed, restarted, or logged into.
Method: local source audit + a throwaway reflection/deserialization harness run against
both DLL builds, plus live file/log forensics on Dayz via the proven Dell -> Dayz route
(probe scripts: `dayz-rtv-diag1118.ps1`, `dayz-rtv-diag2.ps1`, `dayz-rtv-diag3.ps1`,
`dell-rtv-fetch.ps1` in this folder).

## ROOT CAUSE (pinned by direct evidence)

**The fixed DLL is not the DLL on Dayz. The pre-fix DLL was written back over it at
2026-11-17 19:50:12 — during the Jellyfin freeze incident, while Jellyfin was down —
and the 19:54/19:55 restarts loaded the reverted file. The 2026-11-18 03:00 AutoBuild
therefore ran the old, string-typed code and failed exactly as before.**

The source fix is correct and the local build artifact is good. This was never a code
problem after 19:39 — it is a deployment-revert problem.

## Evidence

### The live Dayz DLL is a pre-fix build (decisive test)
- Live file `F:\JellyfinData\Server\plugins\Retro TV_0.3.0.8\Jellyfin.Plugin.RetroTv.dll`
  today: 4,121,088 B, **SHA256 `0CDA4F98…`**, LastWriteTime **2026-11-17 19:50:12**.
  It is NOT the fixed build (`82ABA06D…`).
- The live DLL was copied off Dayz (hash re-verified after transfer: `0CDA4F98…`) and
  tested with a harness referencing the DLL itself:
  - Reflection: `IaSearchDoc.Title` property type = **`System.String`**.
  - Replaying the failing shape (array `title` at docs[33]) against it reproduces the
    exact production error: *"The JSON value could not be converted to System.String.
    Path: $.response.docs[33].title"*.
- The same harness against the local Release build (`bin/Release/net10.0`, SHA256
  `82ABA06D…`): `IaSearchDoc.Title` = **`System.Text.Json.JsonElement`**, and the same
  JSON parses cleanly. The local artifact genuinely contains the fix.

### The revert, minute by minute (all 2026-11-17, EST, from Dayz file times + Jellyfin log)
| Time | Event |
|---|---|
| 19:38:01 | Title-fix deploy backs up the then-live (pre-fix) DLL to `Jellyfin.Plugin.RetroTv.dll.bak-20261117-titlefix` — that backup hashes **`0CDA4F98…`**, i.e. the pre-fix build is `0CDA4F98…`. |
| 19:38:43 | Staged fixed DLL present on Dayz at `C:\Windows\Temp\RetroTv-new.dll` — still there today, still hashes **`82ABA06D…`**. |
| ~19:38:5x | Deploy copies the fixed DLL in and hash-verifies the LIVE path ("HASH MATCH" in the fix record; the deploy script `dayz-rtv-deploy-titlefix.ps1` does verify the live path, and has no rollback logic). |
| 19:39:12 | Jellyfin restart loads the plugin from the (only) plugin folder — at this moment the fixed DLL is what loads. Guide loads 19:39:23, 156 channels, clean. |
| 19:47:09 | `meta.json.bak-20261117-autoupd` is created in the plugin folder (agent-style dated backup name; **no saved script anywhere in the workspace contains "autoupd"**). This is the plugin folder's directory LastWriteTime — something was working in that folder from 19:47. |
| ~19:49 | Jellyfin dies/freezes (the freeze incident; no orderly shutdown in the log). |
| **19:50:12** | **The live DLL is overwritten. Its new content is byte-identical to the 19:38 pre-fix backup (`0CDA4F98…`).** No new files appear; the backups' timestamps do not move. |
| 19:54:23 + 19:55:22 | Two Jellyfin restarts both log `Loaded assembly "Jellyfin.Plugin.RetroTv, Version=0.3.0.8" from "f:\JellyfinData\Server\plugins\Retro TV_0.3.0.8\Jellyfin.Plugin.RetroTv.dll"` — i.e. they load the reverted file. Guide loads 19:55:30, 156 channels. |
| 2026-11-18 03:00:48 | AutoBuild runs (no Jellyfin restart in between — no plugin-load lines in log_20261118 before it) and fails: `docs[33].title`, BytePositionInLine 4436, with the full JsonException stack (`Cannot get the value of a token type 'StartArray' as a string` inside `IaSearchResponse` deserialization). Guide stays at 156. |

A plain copy of `.bak-20261117-titlefix` over the live DLL fits every artifact of the
19:50:12 write (content identical to the backup, no new files, backups untouched,
in-place overwrite so the folder's directory time stays at the 19:47 backup creation).
Neither saved deploy script can have done it: re-running either would have refreshed
its backup's timestamp and copied the staged `82ABA06D…` file IN, not the old one out.
**Which person/agent action performed the copy cannot be determined from the Jellyfin
logs** (external file operations are not logged there); it happened inside the
freeze-incident response window, alongside the unexplained `-autoupd` meta.json backup.

## Hypotheses checked and ruled out

1. **A second string-typed search DTO in the source** — RULED OUT. Grep of the whole
   plugin: exactly one search DTO exists (`InternetArchiveClient.IaSearchDoc`, Title =
   `JsonElement`, InternetArchiveClient.cs:167-179; `IaMetadata.Title` is also
   `JsonElement`). `BuildCatalogTask` -> `RetroTvCatalogBuilder.BuildAsync` ->
   `InternetArchiveClient.SearchAsync` is the only search path (single caller,
   CatalogBuilder.cs:123). The search requests only `fl[]=identifier&fl[]=title`;
   `Identifier` is string-typed but IA returns it scalar (900-doc sample in the fix
   record), and the 03:00 error path is `.title`, not `.identifier`.
2. **The local build artifact never contained the fix** (stale build) — RULED OUT by
   the harness test above: reflection on the shipped-artifact DLL shows `JsonElement`,
   and the failing JSON shape parses. Source file and bin/obj DLLs all carry the
   2026-11-17 19:35 EST build timestamp; bin + obj hashes both `82ABA06D…`.
3. **Jellyfin loaded a different/older plugin folder** — RULED OUT. Exactly one
   `Retro TV*` folder exists under `F:\JellyfinData\Server\plugins\`, and every
   `Loaded assembly` line in the 2026-11-17/18 logs (00:05, 01:18, 01:28, 01:34, 01:37,
   02:07, 19:39, 19:54, 19:55) names that folder's DLL.
4. **Jellyfin's plugin auto-update reinstalled the published package over the fix** —
   RULED OUT. The published `retro-tv_0.3.0.8.zip` DLL hashes `2770748A…`
   (4,113,408 B — it is the `.bak-20261117-crt` build), not `0CDA4F98…`; the log's
   InstallationManager "installed" lines that evening name JellyBridge and JellyEmu
   only, never Retro TV; the plugin's meta.json says `"autoUpdate": false`; and
   Jellyfin does not create `.bak-*` files. (The 19:39 "App needs to be restarted"
   lines were for JellyBridge/JellyEmu — a red herring for Retro TV, though they
   explain the extra restarts that evening.)

## Proposed fix (NOT applied — for the follow-up run)

1. **Re-deploy the same fixed DLL.** No code change is needed: the source and the
   local build are correct. Copy `plugin/Jellyfin.Plugin.RetroTv/bin/Release/net10.0/
   Jellyfin.Plugin.RetroTv.dll` (SHA256 `82ABA06D…`; an identical staged copy still
   sits at Dayz `C:\Windows\Temp\RetroTv-new.dll`) over
   `F:\JellyfinData\Server\plugins\Retro TV_0.3.0.8\Jellyfin.Plugin.RetroTv.dll` with
   Jellyfin stopped, then **hash-verify the live path after the swap** and restart
   only via `\JarvisJellyfinRun` (the `dayz-rtv-deploy-titlefix.ps1` flow already
   does exactly this).
2. **Close the revert hole:** after ANY later Jellyfin restart, re-check the live
   DLL's SHA256 against `82ABA06D…` before trusting a build result — the revert
   survived precisely because the post-freeze restarts were never hash-checked.
   Move the `.bak-*` DLLs out of the plugin folder (keep them elsewhere) so a
   future restore/copy step can't silently resurrect a pre-fix build from inside
   the load folder, and find out what created `meta.json.bak-20261117-autoupd`
   before assuming it won't recur.
3. **Then trigger the build** (Michael's Build Full click, or the next 03:00
   AutoBuild) and confirm from the log: no `Catalog build failed` line, a
   `catalog.json` written under `F:\IA-Channels\`, and `Guide loaded:` rising above
   156 active channels.
