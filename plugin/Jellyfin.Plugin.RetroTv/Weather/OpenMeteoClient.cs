using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.RetroTv.Weather;

public class OpenMeteoClient
{
	public class GeocodedPlace
	{
		public required double Latitude { get; init; }

		public required double Longitude { get; init; }

		public required string PlaceName { get; init; }

		public required string Source { get; init; }
	}

	public class Forecast
	{
		public required DateTimeOffset FetchedAt { get; init; }

		public required double Latitude { get; init; }

		public required double Longitude { get; init; }

		public required string Timezone { get; init; }

		public required CurrentConditions Current { get; init; }

		public required DailyForecast Daily { get; init; }
	}

	public class CurrentConditions
	{
		[JsonPropertyName("temperature_2m")]
		public double? TemperatureF { get; set; }

		[JsonPropertyName("relative_humidity_2m")]
		public double? HumidityPct { get; set; }

		[JsonPropertyName("weather_code")]
		public int? WeatherCode { get; set; }

		[JsonPropertyName("wind_speed_10m")]
		public double? WindMph { get; set; }

		[JsonPropertyName("wind_direction_10m")]
		public double? WindDirectionDeg { get; set; }

		[JsonPropertyName("time")]
		public string? Time { get; set; }
	}

	public class DailyForecast
	{
		[JsonPropertyName("time")]
		public string[] Time { get; set; } = Array.Empty<string>();

		[JsonPropertyName("weather_code")]
		public int?[] WeatherCode { get; set; } = Array.Empty<int?>();

		[JsonPropertyName("temperature_2m_max")]
		public double?[] TemperatureMaxF { get; set; } = Array.Empty<double?>();

		[JsonPropertyName("temperature_2m_min")]
		public double?[] TemperatureMinF { get; set; } = Array.Empty<double?>();

		[JsonPropertyName("precipitation_probability_max")]
		public int?[] PrecipitationProbabilityMax { get; set; } = Array.Empty<int?>();
	}

	private class GeocodingResponse
	{
		[JsonPropertyName("results")]
		public List<GeocodingResult>? Results { get; set; }
	}

	private class GeocodingResult
	{
		[JsonPropertyName("name")]
		public string? Name { get; set; }

		[JsonPropertyName("latitude")]
		public double Latitude { get; set; }

		[JsonPropertyName("longitude")]
		public double Longitude { get; set; }
	}

	private class ZippopotamResponse
	{
		[JsonPropertyName("post code")]
		public string? PostCode { get; set; }

		[JsonPropertyName("places")]
		public List<ZippopotamPlace>? Places { get; set; }
	}

	private class ZippopotamPlace
	{
		[JsonPropertyName("place name")]
		public string? PlaceName { get; set; }

		[JsonPropertyName("state abbreviation")]
		public string? StateAbbreviation { get; set; }

		[JsonPropertyName("latitude")]
		public string? Latitude { get; set; }

		[JsonPropertyName("longitude")]
		public string? Longitude { get; set; }
	}

	private class ForecastResponse
	{
		[JsonPropertyName("timezone")]
		public string? Timezone { get; set; }

		[JsonPropertyName("current")]
		public CurrentConditions? Current { get; set; }

		[JsonPropertyName("daily")]
		public DailyForecast? Daily { get; set; }
	}

	private const string GeocodingBase = "https://geocoding-api.open-meteo.com/v1/search";

	private const string ForecastBase = "https://api.open-meteo.com/v1/forecast";

	private const string ZippopotamBase = "https://api.zippopotam.us/us";

	private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
	{
		PropertyNameCaseInsensitive = true
	};

	private readonly HttpClient _http;

	private readonly ILogger<OpenMeteoClient> _logger;

	public OpenMeteoClient(HttpClient http, ILogger<OpenMeteoClient> logger)
	{
		_http = http;
		_logger = logger;
	}

	public async Task<GeocodedPlace?> GeocodeAsync(string zip, CancellationToken cancellationToken)
	{
		try
		{
			string requestUri = "https://geocoding-api.open-meteo.com/v1/search?name=" + Uri.EscapeDataString(zip) + "&count=1&language=en&countryCode=US&format=json";
			using HttpResponseMessage res = await _http.GetAsync(requestUri, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
			if (res.IsSuccessStatusCode)
			{
				GeocodingResponse geocodingResponse = JsonSerializer.Deserialize<GeocodingResponse>(await res.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false), JsonOptions);
				List<GeocodingResult> list = geocodingResponse?.Results;
				GeocodingResult geocodingResult = ((list != null && list.Count > 0) ? geocodingResponse.Results[0] : null);
				if (geocodingResult != null)
				{
					return new GeocodedPlace
					{
						Latitude = geocodingResult.Latitude,
						Longitude = geocodingResult.Longitude,
						PlaceName = (geocodingResult.Name ?? zip),
						Source = "Open-Meteo geocoding"
					};
				}
			}
			else
			{
				_logger.LogWarning("[RetroTv] Open-Meteo geocoding for zip {Zip} returned HTTP {Status}", zip, (int)res.StatusCode);
			}
		}
		catch (Exception ex) when (!(ex is OperationCanceledException))
		{
			_logger.LogWarning(ex, "[RetroTv] Open-Meteo geocoding for zip {Zip} failed: {Message}", zip, ex.Message);
		}
		try
		{
			string requestUri2 = "https://api.zippopotam.us/us/" + Uri.EscapeDataString(zip);
			using HttpResponseMessage res = await _http.GetAsync(requestUri2, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
			if (res.IsSuccessStatusCode)
			{
				ZippopotamResponse zippopotamResponse = JsonSerializer.Deserialize<ZippopotamResponse>(await res.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false), JsonOptions);
				List<ZippopotamPlace> list2 = zippopotamResponse?.Places;
				ZippopotamPlace zippopotamPlace = ((list2 != null && list2.Count > 0) ? zippopotamResponse.Places[0] : null);
				if (zippopotamPlace != null && double.TryParse(zippopotamPlace.Latitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) && double.TryParse(zippopotamPlace.Longitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var result2))
				{
					return new GeocodedPlace
					{
						Latitude = result,
						Longitude = result2,
						PlaceName = $"{zippopotamPlace.PlaceName}, {zippopotamPlace.StateAbbreviation} {zippopotamResponse.PostCode}",
						Source = "Zippopotam.us"
					};
				}
			}
		}
		catch (Exception ex2) when (!(ex2 is OperationCanceledException))
		{
			_logger.LogWarning(ex2, "[RetroTv] Zippopotam.us fallback for zip {Zip} failed: {Message}", zip, ex2.Message);
		}
		return null;
	}

	public async Task<Forecast?> GetForecastAsync(double latitude, double longitude, CancellationToken cancellationToken)
	{
		string requestUri = $"{"https://api.open-meteo.com/v1/forecast"}?latitude={latitude.ToString(CultureInfo.InvariantCulture)}&longitude={longitude.ToString(CultureInfo.InvariantCulture)}" + "&current=temperature_2m,relative_humidity_2m,weather_code,wind_speed_10m,wind_direction_10m&hourly=temperature_2m,precipitation_probability,weather_code&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max&temperature_unit=fahrenheit&wind_speed_unit=mph&precipitation_unit=inch&timezone=America%2FNew_York&forecast_days=7";
		try
		{
			using HttpResponseMessage res = await _http.GetAsync(requestUri, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
			if (!res.IsSuccessStatusCode)
			{
				_logger.LogWarning("[RetroTv] Open-Meteo forecast returned HTTP {Status}", (int)res.StatusCode);
				return null;
			}
			ForecastResponse forecastResponse = JsonSerializer.Deserialize<ForecastResponse>(await res.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false), JsonOptions);
			if (forecastResponse?.Current == null || forecastResponse.Daily == null)
			{
				return null;
			}
			return new Forecast
			{
				FetchedAt = DateTimeOffset.UtcNow,
				Latitude = latitude,
				Longitude = longitude,
				Timezone = (forecastResponse.Timezone ?? "America/New_York"),
				Current = forecastResponse.Current,
				Daily = forecastResponse.Daily
			};
		}
		catch (Exception ex) when (!(ex is OperationCanceledException))
		{
			_logger.LogWarning(ex, "[RetroTv] Open-Meteo forecast failed: {Message}", ex.Message);
			return null;
		}
	}
}
