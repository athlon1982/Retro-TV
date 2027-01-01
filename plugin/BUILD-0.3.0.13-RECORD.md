# Retro TV 0.3.0.13 — build record (2026-12-31 / 2027-01-01)

Michael's order (2026-12-31 23:58): "the town up top of the retro tv thing should have that auto update also make it so u can change it add ur own zip code or auto detect if we can for the weather have it maybe show the time there too."

## What was built

**1. Auto-detecting weather location (new `Weather/LocationResolver.cs`)**
- New plugin setting **Weather location** (`WeatherLocationMode`): **Auto-detect** (default) or **ZIP code**, on the existing config page next to the weather area/zip fields.
- Auto mode geolocates the server's public IP: **ip-api.com** first (free, no key), **ipapi.co** as fallback; result cached **24 hours**; any failure falls back to the last good result, then to the Brandon, VT default. Resolution can never throw into the guide.
- ZIP mode uses the saved zip/area exactly as before (config page resolves via the existing Geocode endpoint — Open-Meteo geocoding with Zippopotam.us fallback — and saves coordinates; a zip with no saved coordinates is geocoded on demand and cached in memory).
- A location change forces a forecast refetch instead of serving the old town's weather for 15 minutes.
- The code-level default location is now **Brandon, VT 05733 (43.7983, -73.0858)** — the old Wallingford defaults are gone from the code entirely (the name survives only as one option in the config page's town picker). This completes the Wallingford→Brandon fix: no manual config is needed for the default to be Brandon.
- Weather data itself still comes from Open-Meteo (unchanged).

**2. Live clock in the guide header**
- The header weather line now reads **"⛅ Brandon, VT · 16°F Overcast · 12:07 AM"** — place · temperature + condition · live Eastern clock (America/New_York, re-rendered every second; weather data still refreshes every 15 minutes). Existing theme styling untouched.

## The honest catch — and the pin

Auto-detect works mechanically, but **Fidium's public IP (69.53.69.93) geolocates to Saco, ME** in the public IP databases (verified from Dayz: ip-api.com returns Saco, ME 04072; ipapi.co is unreachable from Dayz — 403). On the first 0.3.0.13 boot the header therefore said Saco, ME — the ISP's registered region, not the house. IP geolocation can't do better for this connection.

So the saved settings were pinned to the truth through the plugin's own configuration (edited while Jellyfin was stopped, backup kept at `Jellyfin.Plugin.RetroTv.xml.bak-20270101-weatherpin` on Dayz): **mode = Zip, zip 05733, Brandon, VT, 43.7983 / -73.0858** (the old saved Wallingford values replaced). Michael can flip it back to Auto-detect in the settings any time — it just lands on Maine with this ISP. One quirk during the pin: the first config rewrite dropped the `<WeatherZipCode>` element (mode/coords/place survived); it was re-inserted in class order and verified present after a further restart (`...xml.bak-20270101-zipfix`).

## Build

- `dotnet build -c Release`: **0 errors**, 1 pre-existing warning (CS8602).
- DLL 4,940,288 B, SHA256 `00D70D068FFAF8CDA845A332218F11D3B1C6030DCB2290B23AABAE1BF73FDBD4`. Verified in the built DLL: ip-api + ipapi.co endpoints, `WeatherLocationMode`, Brandon default literals, config-page mode select, guide `renderWeather` + America/New_York clock; lineup.json (293 ch) and pools-seed.json (226 ch / 5,707 items) embedded verbatim; **no "Wallingford, VT" string remains in any C# literal**. Guide JS and config-page JS both pass `node --check`.
- Package: `~/workspace/your_files/retro-tv_0.3.0.13.zip` — 1,210,704 B, SHA256 `75bd2e0b8026266eda5129b20aec136d1b765a916f1b237da4910e9a260e625d`.

## Deploy (Dayz, 2027-01-01 ~00:04–00:07 EST) — LIVE

- Installed `plugins\Retro TV_0.3.0.13\` (hash-verified); `Retro TV_0.3.0.12` retired to `plugin-backups\Retro TV_0.3.0.12-live-20270101\`. plugins\ holds exactly one Retro TV folder — no stale folders (this also clears the Dashboard Plugins-page error the running instance had from the missing 0.3.0.8 folder: a restart rescans plugin folders).
- Playback check before each restart: **ffmpeg = 0** (nobody watching), so Jellyfin was restarted via the established route (kill process, start JarvisJellyfinSvc).
- Verified live: log shows `Loaded assembly "Jellyfin.Plugin.RetroTv, Version=0.3.0.13..."`; guide page HTTP 200; `GET /RetroTv/Guide/Weather` returns **placeName "Brandon, VT", zip "05733", 16°F, "Overcast"**; log: `Weather forecast refreshed for "Brandon, VT" ("05733")`.

## GitHub

- Pushed to `main` via the connector (LocationResolver.cs, PluginConfiguration.cs, PluginServiceRegistrator.cs, WeatherChannel.cs, GuideController.cs, configPage.html, guidePage.html, csproj, meta.json, this record). Release v0.3.0.13 is Michael's step — **release 0.3.0.13, not 0.3.0.12**. Steps + manifest entry: `~/workspace/your_files/retro-tv-0313-release-steps.md`.

## Side observation (not part of this build)

After the 23:57 restart onto 0.3.0.11, the guide loaded **255 active channels (through ch 317)** — the 37 channels added in 0.3.0.10 (318–354) activate only after a catalog build fills their folders (press **Build Full** on the config page, or the scheduled build). Same note was in the 0.3.0.11/0.3.0.12 steps docs.
