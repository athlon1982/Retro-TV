# Retro TV 0.3.0.12 — build record (2026-12-31)

Michael's follow-up on the 0.3.0.11 report (2026-12-31 23:49): "If we can keep our channels and make the lineup nice and neat I'd rather keep them." A conservative lineup tidy: **keep every channel, organize, drop nothing unique.**

## Lineup audit (293 entries, numbers 1–354)

- No duplicate numbers, slugs, or names. File order = number order; pools-seed order = number order; GuideService sorts by number. Numbering gaps (61 numbers, incl. 69–124) are historical and were left alone — no renumbering.
- **Suspect duplicate pairs checked at the feed level — all cleared, zero merges:**
  - NASA TV (47) vs NASA (68): different folders ("NASA TV" with a "nasa" title filter vs "NASA"), **0 shared pool items** of 25 each.
  - Newsreels (45) vs Newsreel (253) vs Newsreel Vault (325): three different folders/tiers, **0 shared items** between any pair.
  - Prelinger Theater (49) vs Prelinger Vault (255): different folders, **0 shared items** (25 vs 118).
  - Rabbit Ears (173) vs Rabbit Ears TV (233): different folders ("Classic TV" keyword split vs its own folder), **0 shared items**.
  - Classic TV (9) vs Sitcom TV (172) and the other folder-sharing keyword splits (Saturday Morning Cartoons / Classic TV / Prelinger Theater / Ad Break / Soaps families): each carries its own pool set — no pool is a subset of another, and only 41 of 5,599 pool identifiers appear in more than one pool (normal cross-listing, top pair shares 13).
  - ia-turnbuckle-tv: still correctly absent — Retro already has Turnbuckle TV (ch 210); adding it would have been the one true duplicate.
- **Name audit:** no whitespace/casing junk. The all-caps names are proper brands/acronyms and were left as-is: NASA TV, NASA, VEVO R&B, C-SPAN, KITT TV (plus MTV, CMT). Stylized names (Late Nite Swimclub, 90s Kids 2, Bon Appetit TV) are identities, not typos — untouched. **Name cleanups: 0.**
- **Result: NO channel removed, NO merge. Unique channels 293 → 293.**

## Changes (exactly 3 lines in lineup.json)

Three channels were sitting in plainly wrong groups; each moved to the group its content belongs to (numbers, names, slugs, folders unchanged):

| Ch | Channel | Was | Now |
|---|---|---|---|
| 310 | Projector Room | News, nature & science | Movies |
| 314 | Off the Air | Sitcoms & classic TV | Commercials, vaults & home video |
| 296 | After-School Backpack | Commercials, vaults & home video | Kids & cartoons |

Group counts after: Kids & cartoons 65, Movies 31, Music 30, Drama/mystery/sci-fi 26, Commercials/vaults/home video 26, Sitcoms & classic TV 25, Soaps & novelas 22, News/nature/science 20, Sports 18, Home/food/fitness 15, Action & adventure 11, Holiday & seasonal 3, Audiobooks 1 (disabled, unchanged).

Plus the version bump: csproj 0.3.0.11 → 0.3.0.12 and a new meta.json changelog.

## Build

- `dotnet build -c Release`: **0 errors**, 1 pre-existing warning (CS8602, same as 0.3.0.11).
- DLL 4,927,488 B, SHA256 `340ECEF0C43E176187B1576D8A4B16B94D3C701B364EF19C8CD924255EBF2FE6`. Embedded-data verified byte-for-byte: the DLL contains lineup.json (293 channels, all 3 group fixes confirmed in place) and pools-seed.json (226 ch / 5,707 items) verbatim. Guide JS passes `node --check` (guidePage.html unchanged in this version).
- Package: `~/workspace/your_files/retro-tv_0.3.0.12.zip` — 1,206,294 B, SHA256 `d2041b2868b99c10285063d4d53100e96cfcb72f5b6176239276204d6f18dd21` (DLL + meta.json + icon.webp, same packing as 0.3.0.11). Note: the 0.3.0.11 record's "5,157,031 B" zip figure was the sum of the uncompressed file sizes; the actual 0.3.0.11 zip on disk is 1,205,650 B and its recorded SHA256 does match the file.

## Deploy (Dayz, 2026-12-31 ~23:58 EST) — NO RESTART (live viewing)

- Playback check before touching anything: Jellyfin pid 20512 with **1 ffmpeg stream process active** — Michael was watching, so no restart (the sessions API token from the dashboard config returned 401; the ffmpeg signal is the same one the 0.3.0.11 deploy relied on).
- `plugins\Retro TV_0.3.0.12\` installed and hash-verified (DLL SHA256 matches the build). The pending `Retro TV_0.3.0.11` folder was moved to `plugin-backups\Retro TV_0.3.0.11-never-went-live-20261231\`, so plugins\ now holds exactly one Retro TV folder. **0.3.0.12 goes live at the next Jellyfin restart** — only one restart is needed, and after it the log should show `Loaded assembly "Jellyfin.Plugin.RetroTv, Version=0.3.0.12"`.

## GitHub

- Pushed to `main` via the connector (lineup.json, csproj, meta.json, this record). Release v0.3.0.12 still needs creating on GitHub with the new zip attached — Michael's step, same as before; he should release **0.3.0.12 instead of 0.3.0.11**. Exact steps + the manifest entry are in `~/workspace/your_files/retro-tv-0312-release-steps.md`.
