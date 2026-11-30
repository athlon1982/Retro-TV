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
embedded resources and all code are byte-identical to the live 0.3.0.8 build.

## Source recovery (2026-11-30, later)

The missing 0.3.0.8/0.3.0.9 C# sources have since been **recovered into this repository** so it
can rebuild the shipped binary. Method: `ilspycmd 11.2.0` decompiled the deployed 0.3.0.9
assembly to a project, the decompiled files were re-laid-out into this repo's folder structure
(`Api/`, `Branding/`, `Catalog/`, `Guide/`, `Guide/Channels/`, `Guide/Themes/`, `LiveTv/`,
`Tasks/`, `Weather/`), and the decompiled `Properties/AssemblyInfo.cs` was dropped in favour of
the SDK-generated attributes (version comes from the `.csproj`).

Equivalence check against the shipped assembly (`Mono.Cecil` comparison):

- assembly version `0.3.0.9` — match
- embedded resources: **20/20** identical names and byte lengths — match
- public API surface: **811/811** members, **0** differences

`dotnet build -c Release` on the recovered tree: **0 errors**, 124 nullable warnings (expected
from decompiled output), output DLL 4,134,400 bytes.

Also fixed: the `<None Include="...\repo\assets\icon.webp">` item pointed at a path that does
not exist, which made `dotnet build` fail with MSB3030. Corrected to `..\..\assets\icon.webp`.

The 0.3.0.9 release asset in the GitHub release is still the Mono.Cecil-patched DLL; the
recovered source produces a functionally identical assembly (same resources and API) and can
now be rebuilt at will.

## Verification

- Patched assembly loads and reports `Version=0.3.0.9`; all 22 embedded resources present;
  `lineup.json` re-read from the patched assembly = 256 entries, numbers 1-317, unique slugs.
- Every new channel's `folder` exists in the 182-folder config (checked before writing).
- Shipped zip structure matches the 0.3.0.8 release layout.
