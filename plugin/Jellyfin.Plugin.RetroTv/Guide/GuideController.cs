using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.RetroTv.Guide.Themes;
using Jellyfin.Plugin.RetroTv.Weather;
using MediaBrowser.Common.Plugins;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.RetroTv.Guide;

[ApiController]
[Route("RetroTv")]
[AllowAnonymous]
public class GuideController : ControllerBase
{
	private static readonly JsonSerializerOptions CamelCaseJson = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase
	};

	private readonly ILogger<GuideController> _logger;

	private readonly GuideService _guide;

	private readonly ThemeService _themes;

	private readonly WeatherChannel _weather;

	public GuideController(ILogger<GuideController> logger, GuideService guide, ThemeService themes, WeatherChannel weather)
	{
		_logger = logger;
		_guide = guide;
		_themes = themes;
		_weather = weather;
	}

	[HttpGet("Guide")]
	public ActionResult GuidePage()
	{
		string text = ReadEmbeddedResource("guidePage.html");
		if (text == null)
		{
			return NotFound("Guide page is missing from the plugin assembly.");
		}
		return Content(text, "text/html");
	}

	[HttpGet("Guide/Data")]
	public ActionResult GuideData([FromQuery] double hours = 96.0)
	{
		if (!ChannelsEnabled())
		{
			return StatusCode(503, "Retro TV live channels are disabled. Enable them on the Retro TV plugin settings page.");
		}
		hours = Math.Clamp(hours, 1.0, 96.0);
		_weather.RefreshAsync(CancellationToken.None).ContinueWith((Task t) =>
		{
			_logger.LogWarning(t.Exception, "[RetroTv] Background weather refresh faulted.");
		}, TaskContinuationOptions.OnlyOnFaulted);
		string content = JsonSerializer.Serialize(_guide.BuildGuideJson(hours), CamelCaseJson);
		return Content(content, "application/json");
	}

	[HttpGet("channels.m3u")]
	public ActionResult ChannelsM3u()
	{
		if (!ChannelsEnabled())
		{
			return StatusCode(503, "Retro TV live channels are disabled. Enable them on the Retro TV plugin settings page.");
		}
		return Content(_guide.BuildM3u(BaseUrl()), "audio/x-mpegurl");
	}

	[HttpGet("guide.xml")]
	public ActionResult GuideXml()
	{
		if (!ChannelsEnabled())
		{
			return StatusCode(503, "Retro TV live channels are disabled. Enable them on the Retro TV plugin settings page.");
		}
		return Content(_guide.BuildXmltv(), "application/xml");
	}

	[HttpGet("Guide/Themes")]
	public ActionResult<object> GetGuideThemes()
	{
		return Ok(_themes.GetAllThemes());
	}

	[HttpGet("Guide/Theme")]
	public ActionResult<ThemeDefinition> GetGuideTheme([FromQuery] string? theme = null)
	{
		string text = ((BasePlugin<PluginConfiguration>)(object)Plugin.Instance)?.Configuration.ActiveGuideTheme ?? "woodgrain-78";
		ThemeDefinition themeDefinition = _themes.GetTheme(theme ?? text) ?? _themes.GetTheme("woodgrain-78");
		if (themeDefinition == null)
		{
			return NotFound(new
			{
				error = "No guide themes are available."
			});
		}
		return Ok(themeDefinition);
	}

	[HttpGet("Guide/Icon")]
	public ActionResult GuideIcon()
	{
		string directoryName = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
		string text = ((directoryName == null) ? null : Path.Combine(directoryName, "icon.webp"));
		if (text == null || !System.IO.File.Exists(text))
		{
			return NotFound("Icon is missing from the plugin folder.");
		}
		return PhysicalFile(text, "image/webp");
	}

	[HttpGet("Guide/Weather")]
	public ActionResult<object> GuideWeather()
	{
		PluginConfiguration pluginConfiguration = ((BasePlugin<PluginConfiguration>)(object)Plugin.Instance)?.Configuration;
		OpenMeteoClient.Forecast lastForecast = _weather.LastForecast;
		string placeName = (string.IsNullOrWhiteSpace(pluginConfiguration?.WeatherPlaceName) ? "Wallingford, VT" : pluginConfiguration.WeatherPlaceName);
		_weather.RefreshAsync(CancellationToken.None).ContinueWith((Task t) =>
		{
			_logger.LogWarning(t.Exception, "[RetroTv] Background weather refresh faulted.");
		}, TaskContinuationOptions.OnlyOnFaulted);
		if (lastForecast == null)
		{
			return Ok(new
			{
				placeName = placeName,
				zip = (pluginConfiguration?.WeatherZipCode ?? string.Empty),
				temperatureF = (double?)null,
				condition = "unavailable",
				attribution = "Weather data by Open-Meteo.com"
			});
		}
		return Ok(new
		{
			placeName = placeName,
			zip = (pluginConfiguration?.WeatherZipCode ?? string.Empty),
			temperatureF = lastForecast.Current.TemperatureF,
			condition = WeatherChannel.DescribeCode(lastForecast.Current.WeatherCode),
			fetchedAt = lastForecast.FetchedAt,
			stale = _weather.IsStale,
			attribution = "Weather data by Open-Meteo.com"
		});
	}

	private bool ChannelsEnabled()
	{
		return ((BasePlugin<PluginConfiguration>)(object)Plugin.Instance)?.Configuration.ChannelsEnabled ?? false;
	}

	private string BaseUrl()
	{
		return Request.Scheme + "://" + Request.Host.Value;
	}

	private static string? ReadEmbeddedResource(string fileName)
	{
		Assembly executingAssembly = Assembly.GetExecutingAssembly();
		string text = executingAssembly.GetManifestResourceNames().FirstOrDefault((string n) => n.EndsWith(fileName, StringComparison.OrdinalIgnoreCase));
		if (text == null)
		{
			return null;
		}
		using Stream stream = executingAssembly.GetManifestResourceStream(text);
		if (stream == null)
		{
			return null;
		}
		using StreamReader streamReader = new StreamReader(stream);
		return streamReader.ReadToEnd();
	}
}
