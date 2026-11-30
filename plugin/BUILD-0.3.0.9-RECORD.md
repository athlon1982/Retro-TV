# Retro TV 0.3.0.9 — build record

**Date:** 2026-11-29/30
**Version:** 0.3.0.9 (assembly 0.3.0.9)
**Package:** `retro-tv_0.3.0.9.zip` — `icon.webp`, `Jellyfin.Plugin.RetroTv.dll` (4,133,888 bytes), `meta.json`
**SHA256:** `c5199ff2bea6faa6e1fb028de85b435ed9b462f0a0505dbdc95aaeb87c5e357f`

## What changed

- **56 new channels, ch 262-317**, added to `Guide/Channels/lineup.json` (256 entries total):
  Holiday TV, Slime Time TV, Nightlight TV, Double Trouble TV, Castle Suite, Rainbow Books,
  Spinach Can TV, Boop Vibes, Magic Bag TV, Daily Planet Reels, TV Acres, Cliffhanger Hour,
  Wealth & Ruin, Silhouette Suspense, Ponderosa TV, Decades of Noise, Nyuk Nyuk TV,
  Another Fine Mess, Bowler & Cane, Port Charles TV, Pine Valley TV, Springfield Lantern,
  Oakdale Hour, 00s Toon Vault, Monticello Noir, Collinwood Manor, Workbench TV,
  Renovation Row, Bon Appetit TV, Torch & Podium, Frontline History, Capitol Gavel,
  Mission Control, Weather Rewind, After-School Backpack, Holiday Fireplace, Hourglass Sands,
  Llanview Live, Rubber Hose, Rocket Punch, Latchkey TV, Kersplat, Late Nite Swimclub,
  Signpost, Ray Gun, Gumshoe, It Came From, Dusty Trails, Projector Room, Field Guide,
  Public Access, Spot Check, Off the Air, Radio-Active TV, Cartoon Xmas, Waltons Mountain.
- **69 new catalog folders** in `PluginConfiguration.DefaultFoldersJson` (182 total), each with
  its own archive.org query, tier `user-uploaded`, limit 100-200. Every new channel points at
  its own folder, so the nightly catalog build fills its pool.
- **Guide/config pages and theme CSS synced to the deployed build**: `Guide/guidePage.html`
  (33,328 bytes, on-screen control bar, guide overlay, color-bars loading, now/next),
  `Configuration/configPage.html` (28,664), all seven branding theme CSS files,
  `pools-seed.json` and `breaks-pool.json`.
- `meta.json` + `manifest.json` entry for 0.3.0.9, changelog updated.
- `autoUpdate` is `false` in the shipped meta.json.

## Provenance (important)

The 0.3.0.8 source was never committed to this repository — main was at the 0.3.0.7 source
plus a manifest-only commit, while the live 0.3.0.8 build (with the Pluto TV Land passthrough
and the newer guide page) existed only as the installed DLL. To avoid regressing any shipped
feature, **the 0.3.0.9 DLL was produced by replacing the embedded `lineup.json` resource in the
deployed 0.3.0.8 assembly and bumping the assembly/file version (Mono.Cecil)**. All other
embedded resources and all code are byte-identical to the live 0.3.0.8 build. The repository's
data files and pages now match that build; the C# sources remain the 0.3.0.7 lineage.

## Verification

- Patched assembly loads and reports `Version=0.3.0.9`; all 22 embedded resources present;
  `lineup.json` re-read from the patched assembly = 256 entries, numbers 1-317, unique slugs.
- Every new channel's `folder` exists in the 182-folder config (checked before writing).
- Shipped zip structure matches the 0.3.0.8 release layout.
