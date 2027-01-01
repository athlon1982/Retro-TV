using System;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.RetroTv.Weather;

/// <summary>
/// Resolves the location the weather surfaces (guide header, weather
/// channel) use, from the plugin config's WeatherLocationMode:
///  - "Auto" (the default): geolocate the server's public IP — ip-api.com
///    first (free, no key), ipapi.co as fallback. The result is cached
///    for 24 hours. Any failure falls back to the last good auto result,
///    then to the Brandon, VT default. A failed lookup never breaks the
///    guide; this class never throws.
///  - "Zip": the configured WeatherZipCode and its resolved coordinates
///    (the config page resolves and saves them; if only a zip is set,
///    it is geocoded here via OpenMeteoClient and cached in memory).
/// The final fallback is always Brandon, VT 05733 — the family's home
/// since 2026-12-24.
/// </summary>
public class LocationResolver
{
    /// <summary>Fallback location (Brandon, VT) used when nothing else resolves.</summary>
    public const double DefaultLatitude = 43.7983;
    public const double DefaultLongitude = -73.0858;
    public const string DefaultPlaceName = "Brandon, VT";
    public const string DefaultZipCode = "05733";

    private static readonly TimeSpan AutoCacheLifetime = TimeSpan.FromHours(24);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _http;
    private readonly OpenMeteoClient _geocoder;
    private readonly ILogger<LocationResolver> _logger;
    private readonly object _lock = new();
    private ResolvedLocation? _autoCache;
    private DateTimeOffset _autoCacheAt = DateTimeOffset.MinValue;
    private ResolvedLocation? _zipCache;
    private string _zipCacheKey = string.Empty;

    public LocationResolver(HttpClient http, OpenMeteoClient geocoder, ILogger<LocationResolver> logger)
    {
        _http = http;
        _geocoder = geocoder;
        _logger = logger;
    }

    /// <summary>One resolved weather location.</summary>
    public class ResolvedLocation
    {
        public required double Latitude { get; init; }
        public required double Longitude { get; init; }
        public required string PlaceName { get; init; }
        public required string ZipCode { get; init; }

        /// <summary>"auto-ip", "zip", or "default" — where this location came from.</summary>
        public required string Source { get; init; }
    }

    /// <summary>The Brandon, VT fallback location.</summary>
    public static ResolvedLocation Default => new()
    {
        Latitude = DefaultLatitude,
        Longitude = DefaultLongitude,
        PlaceName = DefaultPlaceName,
        ZipCode = DefaultZipCode,
        Source = "default"
    };

    /// <summary>True when the config pins the weather to the saved zip/area.</summary>
    public static bool IsZipMode(PluginConfiguration? config)
        => string.Equals(config?.WeatherLocationMode, "Zip", StringComparison.OrdinalIgnoreCase);

    /// <summary>Resolve the effective location for the current config. Never throws.</summary>
    public async Task<ResolvedLocation> ResolveAsync(PluginConfiguration? config, CancellationToken cancellationToken)
    {
        try
        {
            if (IsZipMode(config))
            {
                return await ResolveZipAsync(config!, cancellationToken).ConfigureAwait(false);
            }

            return await ResolveAutoAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "[RetroTv] Location resolution failed; using the Brandon, VT default: {Message}", ex.Message);
            return Default;
        }
    }

    private async Task<ResolvedLocation> ResolveZipAsync(PluginConfiguration config, CancellationToken cancellationToken)
    {
        if (config.WeatherLatitude is not null && config.WeatherLongitude is not null)
        {
            return new ResolvedLocation
            {
                Latitude = config.WeatherLatitude.Value,
                Longitude = config.WeatherLongitude.Value,
                PlaceName = string.IsNullOrWhiteSpace(config.WeatherPlaceName) ? config.WeatherZipCode : config.WeatherPlaceName,
                ZipCode = config.WeatherZipCode ?? string.Empty,
                Source = "zip"
            };
        }

        var zip = (config.WeatherZipCode ?? string.Empty).Trim();
        if (zip.Length == 0)
        {
            return Default;
        }

        lock (_lock)
        {
            if (_zipCache is not null && string.Equals(_zipCacheKey, zip, StringComparison.Ordinal))
            {
                return _zipCache;
            }
        }

        var place = await _geocoder.GeocodeAsync(zip, cancellationToken).ConfigureAwait(false);
        if (place is null)
        {
            return Default;
        }

        var loc = new ResolvedLocation
        {
            Latitude = place.Latitude,
            Longitude = place.Longitude,
            PlaceName = place.PlaceName,
            ZipCode = zip,
            Source = "zip"
        };
        lock (_lock)
        {
            _zipCache = loc;
            _zipCacheKey = zip;
        }

        return loc;
    }

    private async Task<ResolvedLocation> ResolveAutoAsync(CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            if (_autoCache is not null && DateTimeOffset.UtcNow - _autoCacheAt < AutoCacheLifetime)
            {
                return _autoCache;
            }
        }

        var loc = await TryIpApiAsync(cancellationToken).ConfigureAwait(false)
                  ?? await TryIpapiCoAsync(cancellationToken).ConfigureAwait(false);
        if (loc is not null)
        {
            lock (_lock)
            {
                _autoCache = loc;
                _autoCacheAt = DateTimeOffset.UtcNow;
            }

            _logger.LogInformation("[RetroTv] Weather location auto-detected from the server's public IP: {Place} ({Zip}).", loc.PlaceName, loc.ZipCode);
            return loc;
        }

        lock (_lock)
        {
            if (_autoCache is not null)
            {
                return _autoCache;
            }
        }

        _logger.LogWarning("[RetroTv] IP geolocation failed; weather location falls back to Brandon, VT.");
        return Default;
    }

    private async Task<ResolvedLocation?> TryIpApiAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var res = await _http.GetAsync("http://ip-api.com/json/?fields=status,message,city,region,zip,lat,lon", cancellationToken).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode)
            {
                return null;
            }

            var json = await res.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var d = JsonSerializer.Deserialize<IpApiResponse>(json, JsonOptions);
            if (d is null
                || !string.Equals(d.Status, "success", StringComparison.OrdinalIgnoreCase)
                || d.Lat is null || d.Lon is null
                || string.IsNullOrWhiteSpace(d.City))
            {
                return null;
            }

            return new ResolvedLocation
            {
                Latitude = d.Lat.Value,
                Longitude = d.Lon.Value,
                PlaceName = string.IsNullOrWhiteSpace(d.Region) ? d.City : $"{d.City}, {d.Region}",
                ZipCode = d.Zip ?? string.Empty,
                Source = "auto-ip"
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "[RetroTv] ip-api.com geolocation failed: {Message}", ex.Message);
            return null;
        }
    }

    private async Task<ResolvedLocation?> TryIpapiCoAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var res = await _http.GetAsync("https://ipapi.co/json/", cancellationToken).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode)
            {
                return null;
            }

            var json = await res.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var d = JsonSerializer.Deserialize<IpapiCoResponse>(json, JsonOptions);
            if (d is null || d.Latitude is null || d.Longitude is null || string.IsNullOrWhiteSpace(d.City))
            {
                return null;
            }

            return new ResolvedLocation
            {
                Latitude = d.Latitude.Value,
                Longitude = d.Longitude.Value,
                PlaceName = string.IsNullOrWhiteSpace(d.RegionCode) ? d.City : $"{d.City}, {d.RegionCode}",
                ZipCode = d.Postal ?? string.Empty,
                Source = "auto-ip"
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "[RetroTv] ipapi.co geolocation failed: {Message}", ex.Message);
            return null;
        }
    }

    private class IpApiResponse
    {
        [JsonPropertyName("status")]
        public string? Status { get; set; }

        [JsonPropertyName("city")]
        public string? City { get; set; }

        /// <summary>State code (e.g. "VT") — ip-api's "region" field is the code, "regionName" the full name.</summary>
        [JsonPropertyName("region")]
        public string? Region { get; set; }

        [JsonPropertyName("zip")]
        public string? Zip { get; set; }

        [JsonPropertyName("lat")]
        public double? Lat { get; set; }

        [JsonPropertyName("lon")]
        public double? Lon { get; set; }
    }

    private class IpapiCoResponse
    {
        [JsonPropertyName("city")]
        public string? City { get; set; }

        [JsonPropertyName("region_code")]
        public string? RegionCode { get; set; }

        [JsonPropertyName("postal")]
        public string? Postal { get; set; }

        [JsonPropertyName("latitude")]
        public double? Latitude { get; set; }

        [JsonPropertyName("longitude")]
        public double? Longitude { get; set; }
    }
}
