using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.RetroTv.Catalog;
using Jellyfin.Plugin.RetroTv.Guide;
using Jellyfin.Plugin.RetroTv.Weather;
using MediaBrowser.Common.Plugins;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.RetroTv.Api;

[ApiController]
[Route("RetroTv")]
[Authorize(Policy = "RequiresElevation")]
public class RetroTvController : ControllerBase
{
	private readonly ILogger<RetroTvController> _logger;

	private readonly RetroTvCatalogBuilder _builder;

	private readonly CatalogBuildState _state;

	private readonly GuideService _guide;

	private readonly OpenMeteoClient _weather;

	public RetroTvController(ILogger<RetroTvController> logger, RetroTvCatalogBuilder builder, CatalogBuildState state, GuideService guide, OpenMeteoClient weather)
	{
		_logger = logger;
		_builder = builder;
		_state = state;
		_guide = guide;
		_weather = weather;
	}

	[HttpGet("Status")]
	public ActionResult<object> GetStatus()
	{
		CatalogBuildState.LastBuildSummary lastBuild = _state.LastBuild;
		return Ok(new
		{
			isRunning = _state.IsRunning,
			lastBuild = ((lastBuild == null) ? null : new
			{
				finishedAt = lastBuild.FinishedAt,
				pilot = lastBuild.Pilot,
				version = lastBuild.Version,
				items = lastBuild.ItemCount,
				skipped = lastBuild.SkippedCount,
				durationSeconds = Math.Round(lastBuild.Duration.TotalSeconds, 1),
				trigger = lastBuild.Trigger,
				error = lastBuild.Error
			}),
			outputFolder = (((BasePlugin<PluginConfiguration>)(object)Plugin.Instance)?.Configuration.OutputFolder ?? string.Empty),
			libraryName = (((BasePlugin<PluginConfiguration>)(object)Plugin.Instance)?.Configuration.LibraryName ?? "Retro TV")
		});
	}

	[HttpPost("Build")]
	public ActionResult<object> BuildNow([FromQuery] bool pilot = false)
	{
		Plugin instance = Plugin.Instance;
		if (instance == null)
		{
			return BadRequest(new
			{
				error = "Plugin instance is not loaded."
			});
		}
		PluginConfiguration config = ((BasePlugin<PluginConfiguration>)(object)instance).Configuration;
		if (string.IsNullOrWhiteSpace(config.OutputFolder))
		{
			return BadRequest(new
			{
				error = "OutputFolder is not set. Open the Retro TV plugin settings and choose the output folder first."
			});
		}
		if (!_state.TryBegin())
		{
			return Conflict(new
			{
				error = "A catalog build is already running."
			});
		}
		DateTimeOffset startedAt = DateTimeOffset.UtcNow;
		Task.Run(async () =>
		{
			try
			{
				RetroTvCatalogBuilder.BuildResult buildResult = await _builder.BuildAsync(config, pilot, null, CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false);
				_state.End(new CatalogBuildState.LastBuildSummary
				{
					FinishedAt = DateTimeOffset.UtcNow,
					Pilot = pilot,
					Version = buildResult.Version,
					ItemCount = buildResult.ItemCount,
					SkippedCount = buildResult.SkippedCount,
					Duration = DateTimeOffset.UtcNow - startedAt,
					Trigger = "api"
				});
				_guide.RefreshPoolsFromCatalog(Path.Combine(config.OutputFolder, "catalog.json"));
			}
			catch (Exception ex) when (!(ex is OperationCanceledException))
			{
				_logger.LogError(ex, "[RetroTv] API-triggered catalog build failed: {Message}", ex.Message);
				_state.End(new CatalogBuildState.LastBuildSummary
				{
					FinishedAt = DateTimeOffset.UtcNow,
					Pilot = pilot,
					Version = 0,
					ItemCount = 0,
					SkippedCount = 0,
					Duration = DateTimeOffset.UtcNow - startedAt,
					Trigger = "api",
					Error = ex.Message
				});
			}
		});
		return Accepted(new
		{
			started = true,
			pilot = pilot
		});
	}

	[HttpGet("Weather/Geocode")]
	public async Task<ActionResult<object>> GeocodeZip([FromQuery] string zip)
	{
		if (string.IsNullOrWhiteSpace(zip))
		{
			return BadRequest(new
			{
				error = "zip is required."
			});
		}
		OpenMeteoClient.GeocodedPlace geocodedPlace = await _weather.GeocodeAsync(zip.Trim(), CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false);
		if (geocodedPlace == null)
		{
			return NotFound(new
			{
				error = "Could not resolve zip code '" + zip + "' to a place."
			});
		}
		return Ok(new
		{
			zip = zip.Trim(),
			latitude = geocodedPlace.Latitude,
			longitude = geocodedPlace.Longitude,
			placeName = geocodedPlace.PlaceName,
			source = geocodedPlace.Source
		});
	}

	[HttpGet("Weather/Forecast")]
	public async Task<ActionResult<object>> GetForecast()
	{
		PluginConfiguration config = ((BasePlugin<PluginConfiguration>)(object)Plugin.Instance)?.Configuration;
		if (!(config?.WeatherLatitude).HasValue || !config.WeatherLongitude.HasValue)
		{
			return StatusCode(503, new
			{
				error = "Weather coordinates are not resolved yet. Save the zip code on the config page first."
			});
		}
		OpenMeteoClient.Forecast forecast = await _weather.GetForecastAsync(config.WeatherLatitude.Value, config.WeatherLongitude.Value, CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false);
		if (forecast == null)
		{
			return StatusCode(502, new
			{
				error = "Open-Meteo did not return a forecast. Try again in a few minutes."
			});
		}
		return Ok(new
		{
			placeName = config.WeatherPlaceName,
			zip = config.WeatherZipCode,
			fetchedAt = forecast.FetchedAt,
			current = forecast.Current,
			daily = forecast.Daily,
			attribution = "Weather data by Open-Meteo.com"
		});
	}
}
