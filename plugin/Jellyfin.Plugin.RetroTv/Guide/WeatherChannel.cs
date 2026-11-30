using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.RetroTv.Weather;
using MediaBrowser.Common.Plugins;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.RetroTv.Guide;

public class WeatherChannel
{
	public const int SegmentSeconds = 300;

	public const double DefaultLatitude = 43.4736;

	public const double DefaultLongitude = -72.9832;

	public const string DefaultPlaceName = "Wallingford, VT";

	private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(15L);

	private static readonly TimeSpan StaleAfter = TimeSpan.FromHours(2);

	private readonly OpenMeteoClient _weather;

	private readonly ILogger<WeatherChannel> _logger;

	private readonly object _lock = new object();

	private OpenMeteoClient.Forecast? _lastForecast;

	private DateTimeOffset _lastFetchAttempt = DateTimeOffset.MinValue;

	private bool _refreshRunning;

	public OpenMeteoClient.Forecast? LastForecast
	{
		get
		{
			lock (_lock)
			{
				return _lastForecast;
			}
		}
	}

	public bool IsStale
	{
		get
		{
			lock (_lock)
			{
				return _lastForecast == null || DateTimeOffset.UtcNow - _lastForecast.FetchedAt > StaleAfter;
			}
		}
	}

	public WeatherChannel(OpenMeteoClient weather, ILogger<WeatherChannel> logger)
	{
		_weather = weather;
		_logger = logger;
	}

	public async Task RefreshAsync(CancellationToken cancellationToken)
	{
		lock (_lock)
		{
			if (_refreshRunning || (_lastForecast != null && DateTimeOffset.UtcNow - _lastForecast.FetchedAt < RefreshInterval) || DateTimeOffset.UtcNow - _lastFetchAttempt < TimeSpan.FromMinutes(1L))
			{
				return;
			}
			_refreshRunning = true;
			_lastFetchAttempt = DateTimeOffset.UtcNow;
		}
		try
		{
			PluginConfiguration config = ((BasePlugin<PluginConfiguration>)(object)Plugin.Instance)?.Configuration;
			bool num = !(config?.WeatherLatitude).HasValue || !config.WeatherLongitude.HasValue;
			double latitude = config?.WeatherLatitude ?? 43.4736;
			double longitude = config?.WeatherLongitude ?? (-72.9832);
			string place = (string.IsNullOrWhiteSpace(config?.WeatherPlaceName) ? "Wallingford, VT" : config.WeatherPlaceName);
			if (num)
			{
				_logger.LogInformation("[RetroTv] Weather channel has no coordinates set — using the default location (Wallingford, VT) until an area is picked on the config page.");
			}
			OpenMeteoClient.Forecast forecast = await _weather.GetForecastAsync(latitude, longitude, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
			if (forecast == null)
			{
				_logger.LogWarning("[RetroTv] Open-Meteo forecast refresh failed; the weather channel keeps the last good forecast.");
				return;
			}
			lock (_lock)
			{
				_lastForecast = forecast;
			}
			_logger.LogInformation("[RetroTv] Weather forecast refreshed for {Place} ({Zip}).", place, config?.WeatherZipCode);
		}
		catch (Exception ex) when (!(ex is OperationCanceledException))
		{
			_logger.LogWarning(ex, "[RetroTv] Weather forecast refresh failed; the weather channel keeps the last good forecast: {Message}", ex.Message);
		}
		finally
		{
			lock (_lock)
			{
				_refreshRunning = false;
			}
		}
	}

	public List<ScheduleEngine.ScheduledProgramme> GetSchedule(DateTimeOffset from, double hours)
	{
		return ScheduleEngine.ScheduleFrom(GetSegments(), from, hours);
	}

	public List<ScheduleEngine.GuideItem> GetSegments()
	{
		OpenMeteoClient.Forecast lastForecast = LastForecast;
		string text = ((BasePlugin<PluginConfiguration>)(object)Plugin.Instance)?.Configuration.WeatherPlaceName ?? string.Empty;
		string text2;
		if (lastForecast == null)
		{
			text2 = "forecast unavailable";
		}
		else
		{
			text2 = (IsStale ? ("forecast as of " + lastForecast.FetchedAt.ToString("g", CultureInfo.InvariantCulture)) : string.Empty);
		}
		string text3 = ((lastForecast == null) ? "Weather data is unavailable right now. Please check back shortly." : DescribeCurrent(lastForecast, text));
		string text4 = ((lastForecast == null) ? "The 7-day outlook is unavailable right now." : DescribeOutlook(lastForecast));
		string text5 = ((lastForecast == null) ? "The hourly forecast is unavailable right now." : DescribeHourly(lastForecast));
		if (!string.IsNullOrEmpty(text2))
		{
			text3 = text3 + " (" + text2 + ")";
			text4 = text4 + " (" + text2 + ")";
			text5 = text5 + " (" + text2 + ")";
		}
		return new List<ScheduleEngine.GuideItem>
		{
			new ScheduleEngine.GuideItem
			{
				Identifier = "weather-current",
				Title = "Current Conditions" + (string.IsNullOrEmpty(text) ? string.Empty : (" — " + text)),
				RuntimeSeconds = 300,
				Description = text3,
				Tier = "pd"
			},
			new ScheduleEngine.GuideItem
			{
				Identifier = "weather-outlook",
				Title = "7-Day Outlook" + (string.IsNullOrEmpty(text) ? string.Empty : (" — " + text)),
				RuntimeSeconds = 300,
				Description = text4,
				Tier = "pd"
			},
			new ScheduleEngine.GuideItem
			{
				Identifier = "weather-hourly",
				Title = "Hourly Forecast" + (string.IsNullOrEmpty(text) ? string.Empty : (" — " + text)),
				RuntimeSeconds = 300,
				Description = text5,
				Tier = "pd"
			}
		};
	}

	public List<string> BuildSlateLines(string segmentIdentifier)
	{
		OpenMeteoClient.Forecast lastForecast = LastForecast;
		string text = ((BasePlugin<PluginConfiguration>)(object)Plugin.Instance)?.Configuration.WeatherPlaceName ?? "Unknown location";
		List<string> list = new List<string> { "RETRO TV  •  WEATHER  •  " + text.ToUpperInvariant() };
		if (lastForecast == null)
		{
			list.Add("Weather data is unavailable right now.");
			list.Add("Please check back shortly.");
		}
		else
		{
			if (!(segmentIdentifier == "weather-outlook"))
			{
				if (segmentIdentifier == "weather-hourly")
				{
					list.Add("HOURLY FORECAST");
					list.AddRange(HourlyLines(lastForecast));
				}
				else
				{
					list.Add("CURRENT CONDITIONS");
					list.AddRange(CurrentLines(lastForecast));
				}
			}
			else
			{
				list.Add("7-DAY OUTLOOK");
				list.AddRange(OutlookLines(lastForecast));
			}
			if (IsStale)
			{
				list.Add("Forecast as of " + lastForecast.FetchedAt.ToString("g", CultureInfo.InvariantCulture));
			}
		}
		list.Add("Weather data by Open-Meteo.com");
		return list;
	}

	private static List<string> CurrentLines(OpenMeteoClient.Forecast forecast)
	{
		OpenMeteoClient.CurrentConditions current = forecast.Current;
		List<string> list = new List<string>();
		list.Add(DescribeCode(current.WeatherCode) + (current.TemperatureF.HasValue ? $"  •  {current.TemperatureF.Value:F0} F" : string.Empty));
		if (current.WindMph.HasValue)
		{
			list.Add($"Wind {Compass(current.WindDirectionDeg)} {current.WindMph.Value:F0} mph");
		}
		if (current.HumidityPct.HasValue)
		{
			list.Add($"Humidity {current.HumidityPct.Value:F0}%");
		}
		list.AddRange(OutlookLines(forecast).Take(3));
		return list;
	}

	private static List<string> OutlookLines(OpenMeteoClient.Forecast forecast)
	{
		List<string> list = new List<string>();
		OpenMeteoClient.DailyForecast daily = forecast.Daily;
		int num = Math.Min(7, daily.Time.Length);
		for (int i = 0; i < num; i++)
		{
			string value = (DateTime.TryParse(daily.Time[i], CultureInfo.InvariantCulture, DateTimeStyles.None, out var result) ? result.ToString("ddd MMM d", CultureInfo.InvariantCulture) : daily.Time[i]);
			string value2 = ((i < daily.TemperatureMaxF.Length && daily.TemperatureMaxF[i].HasValue) ? $"{daily.TemperatureMaxF[i].GetValueOrDefault():F0}F" : "?");
			string value3 = ((i < daily.TemperatureMinF.Length && daily.TemperatureMinF[i].HasValue) ? $"{daily.TemperatureMinF[i].GetValueOrDefault():F0}F" : "?");
			string value4 = ((i < daily.WeatherCode.Length) ? DescribeCode(daily.WeatherCode[i]) : string.Empty);
			string value5 = ((i < daily.PrecipitationProbabilityMax.Length && daily.PrecipitationProbabilityMax[i].HasValue) ? $"  •  {daily.PrecipitationProbabilityMax[i].GetValueOrDefault()}% precip" : string.Empty);
			list.Add($"{value}: {value4}  •  {value2} / {value3}{value5}");
		}
		return list;
	}

	private static List<string> HourlyLines(OpenMeteoClient.Forecast forecast)
	{
		List<string> list = new List<string>();
		list.Add("Next 7 days:");
		list.AddRange(OutlookLines(forecast).Take(5));
		return list;
	}

	private static string DescribeCurrent(OpenMeteoClient.Forecast forecast, string place)
	{
		OpenMeteoClient.CurrentConditions current = forecast.Current;
		List<string> list = new List<string>();
		if (current.TemperatureF.HasValue)
		{
			list.Add($"{current.TemperatureF.Value:F0} F");
		}
		list.Add(DescribeCode(current.WeatherCode));
		if (current.WindMph.HasValue)
		{
			list.Add($"wind {Compass(current.WindDirectionDeg)} {current.WindMph.Value:F0} mph");
		}
		if (current.HumidityPct.HasValue)
		{
			list.Add($"humidity {current.HumidityPct.Value:F0}%");
		}
		return (string.IsNullOrEmpty(place) ? "Current conditions: " : ("Current conditions in " + place + ": ")) + string.Join(", ", list) + ".";
	}

	private static string DescribeOutlook(OpenMeteoClient.Forecast forecast)
	{
		OpenMeteoClient.DailyForecast daily = forecast.Daily;
		List<string> list = new List<string>();
		int num = Math.Min(3, daily.Time.Length);
		for (int i = 0; i < num; i++)
		{
			string value = (DateTime.TryParse(daily.Time[i], CultureInfo.InvariantCulture, DateTimeStyles.None, out var result) ? result.ToString("ddd", CultureInfo.InvariantCulture) : daily.Time[i]);
			string value2 = ((i < daily.TemperatureMaxF.Length && daily.TemperatureMaxF[i].HasValue) ? $"{daily.TemperatureMaxF[i].GetValueOrDefault():F0}F" : "?");
			string value3 = ((i < daily.TemperatureMinF.Length && daily.TemperatureMinF[i].HasValue) ? $"{daily.TemperatureMinF[i].GetValueOrDefault():F0}F" : "?");
			string value4 = ((i < daily.WeatherCode.Length) ? DescribeCode(daily.WeatherCode[i]) : string.Empty);
			list.Add($"{value} {value4} {value2}/{value3}");
		}
		return "7-day outlook: " + string.Join("  •  ", list) + ".";
	}

	private static string DescribeHourly(OpenMeteoClient.Forecast forecast)
	{
		return DescribeOutlook(forecast);
	}

	public static string DescribeCode(int? code)
	{
		switch (code)
		{
		case 0:
			return "Clear sky";
		case 1:
			return "Mainly clear";
		case 2:
			return "Partly cloudy";
		case 3:
			return "Overcast";
		case 45:
		case 48:
			return "Fog";
		case 51:
			return "Light drizzle";
		case 53:
			return "Drizzle";
		case 55:
			return "Dense drizzle";
		case 56:
		case 57:
			return "Freezing drizzle";
		case 61:
			return "Light rain";
		case 63:
			return "Rain";
		case 65:
			return "Heavy rain";
		case 66:
		case 67:
			return "Freezing rain";
		case 71:
			return "Light snow";
		case 73:
			return "Snow";
		case 75:
			return "Heavy snow";
		case 77:
			return "Snow grains";
		case 80:
			return "Light rain showers";
		case 81:
			return "Rain showers";
		case 82:
			return "Violent rain showers";
		case 85:
		case 86:
			return "Snow showers";
		case 95:
			return "Thunderstorm";
		case 96:
		case 99:
			return "Thunderstorm with hail";
		case null:
			return "Unknown conditions";
		default:
			return "Weather code " + code.Value.ToString(CultureInfo.InvariantCulture);
		}
	}

	public static string Compass(double? degrees)
	{
		if (!degrees.HasValue)
		{
			return string.Empty;
		}
		string[] array = new string[16]
		{
			"N", "NNE", "NE", "ENE", "E", "ESE", "SE", "SSE", "S", "SSW",
			"SW", "WSW", "W", "WNW", "NW", "NNW"
		};
		int num = (int)Math.Round(degrees.Value / 22.5) % 16;
		return array[num];
	}
}
