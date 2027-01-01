# Retro TV 0.3.0.11 — build record (2026-12-31)

Michael's follow-up order 2026-12-31 23:28/23:44: build from the CURRENT BackWhen site itself (backwhen.stream) — its web player is retired in favor of the **RetroGuide** app (Android TV/Google TV/phone, Roku, Fire TV, LG webOS) and the PIN-gated RetroGuide web player. Michael: "Skip the app — just build the features into RetroTV." No app install, no PIN. Features below come from the RetroGuide behavior documented on the site (walkthrough 2026-12-31 23:28–23:33 EST).

## RetroGuide feature reconciliation

| RetroGuide behavior | Retro TV 0.3.0.11 |
|---|---|
| Up/Down flips channels | Already had it (arrows + CH−/CH+) |
| 0–9 types a channel number, OK jumps | Already had it (digit buffer) |
| Flipping shows a banner with what you're watching | Already had it; 0.3.0.10 added the live clock |
| Shared clock — shows mid-stream on tune-in | Already how Retro TV works |
| OK opens guide, live picture still playing in the corner; now/next grid; OK on a channel watches it | Guide overlay (0.3.0.10: all channels, now/next with times, click-to-tune) — **restyled in 0.3.0.11 to a right-side panel so the live picture keeps playing and stays visible while browsing** (previously it covered the whole screen) |
| In the guide, Play/Pause toggles Closed Captions | **New:** CC toggle — buttons in the control bar + TV Settings, `P` key and `MediaPlayPause` key; toggles the stream's caption/subtitle text tracks, with an on-screen "NO CAPTIONS ON THIS CHANNEL" note when the stream carries none (most archive.org streams have no caption track — the toggle is honest about that) |
| Settings menu: cycle aspect AUTO / 16:9 / 4:3 / 16:10 | **New:** aspect button cycles AUTO → 16:9 → 4:3 → 16:10 (was a 4:3↔16:9 flip); AUTO = native ratio |
| 4:3 CRT display mode | **New:** "CRT mode" in TV Settings — scanline overlay + vignette over the picture, forces 4:3 |
| Services menu (Live/Vault switch, supporter code, CC) | Adapted to plugin scope: Retro TV's ⚙ TV Settings menu carries CC / CRT / aspect / picture / zoom / cast / TV-only. No Vault, no supporter codes (not applicable) |
| VHS Vault playback (VCR deck, tape resume, 3D cases) | Out of scope — Vault is app-only on their side too; Retro TV is a live-TV plugin |
| Up to 8 saved services (M3U/JSON/Stremio) | Out of scope per brief — the plugin has no service concept |
| Search / favorites / DVR | They don't have them; none invented |

## Channels

- BackWhen lineup is now 211 channels (numbers 1–212). The 37 channels added in 0.3.0.10 (Retro ch 318–354) cover the verifiable new block (Friday Cable Originals, Buzzer & Aisle, Llanview Live, Golden Mat 80s, Newsreel Vault, Projector Room, Field Guide, Public Access, Spot Check, Off the Air, Teen Saturday, Monochrome Laughs, Center Ice, the sports-rewind set, etc.).
- **Skipped, per the verify-first rule:** the walkthrough's newest names with **no entry in the BackWhen schedules feed** Retro is built from (checked id-by-id against the 2026-12-31 dump): Inkwell Toons, Cyber Anime, After the Bell, Arcade & Arena, 2 AM Animation Lab, Fifth Dimension, Jetpack Serials, Nightbeat Noir, Midnight Creatures, Frontier Reels, Static & Stereo, Plum Creek TV, Apollo & Groove TV, Late Night Toon Lab. No schedule = cannot verify = not added. Several match feeds Retro already carries under its own names (Midnight Creatures ≈ Creature Feature; Fifth Dimension ≈ Twilight Zone; Static & Stereo ≈ Radio-Active TV). BackWhen also posted that lineup changes are coming (rights), so this list will move again.
- ia-turnbuckle-tv remains skipped (Retro already has Turnbuckle TV, ch 210).

## Build

- `dotnet build -c Release`: **0 errors**, 1 pre-existing warning (CS8602).
- DLL 4,927,488 B, SHA256 `2B2A6BD30D88196DB41C719367CE424B9AEDAEA3F05FA810E470C97FDAB93FDB`. Embedded guide verified (ASPECT_MODES, toggleCaptions, toggleCrt, crtFx, 16:10 markers); lineup 293 / pools 226 ch · 5,707 items (unchanged from 0.3.0.10). JS syntax checked with node --check.
- Package: `~/workspace/your_files/retro-tv_0.3.0.11.zip` — 5,157,031 B, SHA256 `e3c82a204495a88acc31b98e902de0f8708068b62f3993e5a956ba410fdf8e46`.

## Deploy (Dayz, 2026-12-31 ~23:47 EST) — NO RESTART (live viewing)

- Playback was active (Jellyfin pid 20512 + RetroTV ffmpeg stream), so no restart. `plugins\Retro TV_0.3.0.11\` installed and hash-verified; the never-live `Retro TV_0.3.0.10` folder moved to `plugin-backups\Retro TV_0.3.0.10-never-went-live-20261231\`. Config unchanged from the 0.3.0.10 deploy (219 folders incl. the 37 new). **0.3.0.11 takes effect at the next Jellyfin restart.**

## GitHub

- Pushed via the GitHub connector on top of the 0.3.0.10 commit: guidePage.html, csproj, meta.json, this record, a correction appended to BUILD-0.3.0.10-RECORD.md, and config.full.json restored to the remote's version (see the correction there).
- Release v0.3.0.11 still needs creating on GitHub with the zip attached — the connector exposes no release-create/asset-upload tool. Exact steps + the manifest entry are in `~/workspace/your_files/retro-tv-0311-release-steps.md`.
