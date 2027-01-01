# Retro TV 0.3.0.10 — build record (2026-12-31)

Michael's order 2026-12-31 23:11: "update RetroTV — check BackwhenTV features etc, update RetroTV and the plugin on jellyfin and post to github."

## Audit first (why this version is 0.3.0.10, not 0.3.0.9)

- Repo state found: git HEAD at 0.3.0.7; ALL of 0.3.0.8 (Nov 13–19, incl. title fix + IA-400 fix) was uncommitted working-tree changes. GitHub's newest release was v0.3.0.4.
- Installed on Dayz: a build calling itself **0.3.0.9** (meta timestamp 2026-11-30) in the folder `Retro TV_0.3.0.8`, DLL SHA256 8DB51A48…, never committed or documented. Its embedded resources were extracted with dnfile and diffed against the repo:
  - guidePage.html + configPage.html: **byte-identical** to the repo.
  - pools-seed.json: **identical** (189 ch / 4,617 items).
  - lineup.json: **256 channels** (56 extra, ch 262–317, no seed pools) vs the repo's 200.
- The repo lineup.json was therefore SYNCED from the live DLL (256 channels) before any new work, so 0.3.0.10 builds on the true live state instead of regressing it. The live 0.3.0.9 meta.json was recovered from the Dayz backup folder for the catch-up commit.
- Guide bug from Nov (channel names/numbers missing on the left, theme option missing): NOT present in current code — grid rows render number + name, theme buttons render in the header (same finding as Michael's 2026-11-13 screenshot check).

## BackWhenTV recheck (2026-12-31)

- Lineup grew 157 → **211 channels**; 59 ids added since 2026-11-13, 5 removed (Pluto music ×4, Another World — Retro keeps its own Another World; it is self-scheduled). 69 channels renamed (Retro keeps its own names).
- Of the 59: 21 were already in the live 0.3.0.9 lineup (ch 285, 297–315, 317). The other 38 were checked against the fresh /api/schedules dump (211 channels): all 38 are archive.org-based with live schedules. **ia-turnbuckle-tv skipped** — Retro already has Turnbuckle TV (ch 210). **37 channels added.**
- BackWhen schedule URLs are now backwhentv.com proxy wrappers; the builder (~/workspace/build-retro-channels-310.py) unwraps them to direct archive.org URLs for mp4_url.

## What changed in 0.3.0.10

- **37 new channels (ch 318–354)**, 1,090 seed items: Arcade & Silicon, Buzzer & Quest, Felt & Fraggles, Satellite Riff Theater, Friday Cable Originals, Buzzer & Aisle, Golden Mat 80s, Newsreel Vault, Monday Warzone, Sunday Pigskin, Hardwood Rewind, Thunder Oval, World Pitch Classics, Obstacle Dome TV, Sector Nine Sci-Fi, Bundy Blvd, Monster Island TV, Apartment 5B TV, Midnight Campfire, Tokyo Game Dome, Golden Hour, Monday Nitrozone, Ultra Spark TV, Cartridge Toons, Midnight Riff & Sketch, Midnight Almanac, Pocket Arena, Patrol Cam '89, Propane Alley, Coffin Lounge, Thursday Smack, Cold Case Files, Liner Notes TV, Crypt & Curio TV, Teen Saturday, Monochrome Laughs, Center Ice.
  - lineup.json 256 → **293 channels**; pools-seed.json 189 → **226 channels, 5,707 items**; PluginConfiguration.cs DefaultFoldersJson +37 (82 total).
  - Merge: ~/workspace/merge-retro-channels-310.py (+ a folders fixup — the file's convention is every entry ends `},`, trailing comma included).
- **Guide page (guidePage.html)** — closing the real gaps left from the 2026-11-11 BackWhen feature list (banner, aspect toggle + overlay, digit entry, arrow/F/M/A/G/C keys, LOADING color-bars, cast, now/next overlay already existed):
  - **Always-visible control bar** (#ctrlbar) under the TV: CH−, current channel number (#cbCh, synced in selectChannel), CH+, GUIDE, mute, cast, aspect, fullscreen — wired to the existing functions; mute/aspect labels sync both ways. (Controls previously lived only in the ⚙ settings menu.)
  - **EPG overlay upgraded**: lists ALL channels (was: current page's 8), now with time ranges + years and next start times, current channel highlighted and scrolled into view, click a row to tune and close.
  - **Banner clock**: live clock (#flipClock, 1 s tick) in the channel-change banner.
  - **Enter key** now opens the guide overlay (BackWhen behavior; was scroll-to-grid).
  - JS syntax verified with node --check.
- Version: csproj + meta.json 0.3.0.8 → **0.3.0.10** (0.3.0.9 was the live build's number; the new release supersedes it).

## Build

- `~/.dotnet/dotnet build -c Release --no-incremental` on the VM: **0 errors**, 1 pre-existing warning (CS8602 LiveTvController.cs).
- DLL 4,925,440 B, SHA256 `AA385BD0B7CB4ED68480E49EC0D1647F65F3040ED338273426C0236AC787E962`. Embedded data verified via dnfile: lineup 293 (max ch 354), pools 226/5,707, ctrlbar/flipClock markers present.
- Package: `~/workspace/your_files/retro-tv_0.3.0.10.zip` — 5,155,313 B, SHA256 `122a96e99625e9868ccf4bcfdbfee2a6aac2a21ac17c4da61f3a2ffcff2542c6` (DLL + meta.json + icon.webp at zip root, same layout as 0.3.0.8).

## Deploy (Dayz, 2026-12-31 ~23:2x EST) — NO RESTART (live viewing)

- A RetroTV stream (Saturday Morning Cartoons) was actively playing, so per standing orders Jellyfin was NOT restarted.
- Staged + hash-verified; new folder `plugins\Retro TV_0.3.0.10\` created with DLL/meta/icon; old folder moved to `plugin-backups\Retro TV_0.3.0.8-live-0.3.0.9-20261231\`.
- Live config `Jellyfin.Plugin.RetroTv.xml`: FoldersJson 182 → **219 folders** (+37 new; backup at `plugin-backups\Jellyfin.Plugin.RetroTv.xml.bak-20261231-0310`). Live pools.json NOT hand-edited while running (the plugin can rewrite it from memory; the new channels seed from the DLL and fill fully at the next catalog build).
- Jellyfin untouched (same PID 20512, stream kept running). **Takes effect at the next Jellyfin restart** — after that, verify "Loaded assembly … Version=0.3.0.10" in the log, Guide/Data channel count, and press Build Full (or wait for the 03:00 build) so the 37 new channels populate.

## GitHub

- Catch-up commit for the 0.3.0.8/0.3.0.9 state + a 0.3.0.10 commit, pushed to main; release v0.3.0.10 created with the zip attached; manifest.json entry for 0.3.0.10 pushed after the release existed (checksum = zip SHA256 above).
