# REDEPLOY 2026-11-18 — Retro TV title-fix DLL restored on Dayz

Follow-up to DIAGNOSIS-20261118-title-error.md. The fixed DLL deployed 2026-11-17 19:39
had been overwritten at 19:50:12 by the pre-fix build during the Jellyfin freeze
incident. This run re-deployed the identical fixed build and moved every pre-fix DLL
backup out of the plugin folder so the revert cannot recur from inside the load folder.

Route: VM -> Dell -> Dayz (mike@192.168.1.238). Scripts (this folder):
dayz-rtv-precheck-1118.ps1, dell-rtvlaunch-1118.ps1, dayz-rtv-redeploy-1118.ps1,
dayz-rtv-postcheck-1118.ps1. All runs hidden; Jellyfin stopped via task end + process
kill and restarted ONLY via \JarvisJellyfinRun.

## Hashes (SHA256)
- Fixed build (expected): 82ABA06D95456C0FD64662F005653D8146E0A56898F1996F92BA950B6E82397F (4,121,088 B)
  - Local artifact plugin/Jellyfin.Plugin.RetroTv/bin/Release/net10.0/Jellyfin.Plugin.RetroTv.dll verified identical before the run.
  - Staged copy on Dayz (C:\Windows\Temp\RetroTv-new.dll) verified identical — no re-staging needed.
- PRE-SWAP live: 0CDA4F9878C1D6461CD16540C14E53C6880FACFAEC998DD6856B10B48A5FE98C (pre-fix, LWT 2026-11-17 19:50:12 — exactly the reverted file from the diagnosis).
- POST-SWAP live (before restart): 82ABA06D… — verified.
- POST-RESTART live (re-read twice, incl. a separate post-check run): 82ABA06D… — still in place. This is the check that would have caught the 19:50 revert.

## Backup move (plugin folder -> F:\JellyfinData\Server\plugin-backups\, created this run)
Moved out of F:\JellyfinData\Server\plugins\Retro TV_0.3.0.8\ (names + sizes verified in both folders after the move; 0 *.dll.bak-* remain in the plugin folder):
- Jellyfin.Plugin.RetroTv.dll.bak-20261117-crt (4,113,408 B)
- Jellyfin.Plugin.RetroTv.dll.bak-20261117-crtfix (4,113,408 B)
- Jellyfin.Plugin.RetroTv.dll.bak-20261117-picmodes (4,118,528 B)
- Jellyfin.Plugin.RetroTv.dll.bak-20261117-popout (4,114,944 B)
- Jellyfin.Plugin.RetroTv.dll.bak-20261117-reset (4,120,064 B)
- Jellyfin.Plugin.RetroTv.dll.bak-20261117-titlefix (4,121,088 B — the pre-fix build itself)

Untouched in the plugin folder: Jellyfin.Plugin.RetroTv.dll (now the fixed build),
meta.json, meta.json.bak-20261117-autoupd, meta.json.bak-20261117-crt, icon.webp.
Config XML and pools.json were not touched.

## Restart + verification (2026-11-18, EST)
- Jellyfin stopped (task end + kill), port 8096 confirmed dark, swap performed, then restart via \JarvisJellyfinRun. Process PID changed 29156 -> 3832.
- 09:31:43 log_20261118.log: Loaded assembly "Jellyfin.Plugin.RetroTv, Version=0.3.0.8" from the plugin folder DLL.
- 09:31:59: [RetroTv] Guide loaded: 156 active channels. Count unchanged, as expected — no catalog build has run yet against the fixed code.
- RetroTv [ERR] lines in the log tail: 0. "Catalog build failed" lines: 0.
- GET /RetroTv/Guide/Data = 200 via 127.0.0.1 and via http://192.168.1.238:8096/RetroTv/Guide/Data.

## Still outstanding (unchanged from the diagnosis)
The catalog build itself has NOT been triggered (needs Jellyfin admin auth — no login
attempted, no key created). It will run on Michael's Build Full click in the plugin
settings or at tonight's 03:00 AutoBuild. Expected after a successful build:
catalog.json under F:\IA-Channels\ and "Guide loaded" rising above 156.
