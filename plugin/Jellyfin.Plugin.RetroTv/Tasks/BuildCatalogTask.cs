using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.RetroTv.Catalog;
using Jellyfin.Plugin.RetroTv.Guide;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.RetroTv.Tasks;

public class BuildCatalogTask : IScheduledTask
{
	private readonly ILogger<BuildCatalogTask> _logger;

	private readonly RetroTvCatalogBuilder _builder;

	private readonly CatalogBuildState _state;

	private readonly GuideService _guide;

	public string Name => "Build Retro TV catalog";

	public string Description => "Builds the Retro TV catalog from the Internet Archive: .strm + .nfo + posters into the output folder, for the Retro TV library.";

	public string Category => "Retro TV";

	public string Key => "RetroTv.BuildCatalog";

	public bool IsHidden => false;

	public bool IsEnabled => ((BasePlugin<PluginConfiguration>)(object)Plugin.Instance)?.Configuration.AutoBuildEnabled ?? true;

	public BuildCatalogTask(ILogger<BuildCatalogTask> logger, RetroTvCatalogBuilder builder, CatalogBuildState state, GuideService guide)
	{
		_logger = logger;
		_builder = builder;
		_state = state;
		_guide = guide;
	}

	public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
	{
		//IL_0008: Unknown result type (might be due to invalid IL or missing references)
		//IL_000d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0014: Unknown result type (might be due to invalid IL or missing references)
		//IL_002e: Expected Obj, but got Unknown
		return new TaskTriggerInfo[1]
		{
			new TaskTriggerInfo
			{
				Type = (TaskTriggerInfoType)0,
				TimeOfDayTicks = TimeSpan.FromHours(3).Ticks
			}
		};
	}

	public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
	{
		Plugin instance = Plugin.Instance;
		if (instance == null)
		{
			_logger.LogError("[RetroTv] Build task ran before the plugin instance existed; nothing to do.");
			return;
		}
		PluginConfiguration config = ((BasePlugin<PluginConfiguration>)(object)instance).Configuration;
		if (string.IsNullOrWhiteSpace(config.OutputFolder))
		{
			_logger.LogWarning("[RetroTv] OutputFolder is not set. Open the Retro TV plugin settings and choose the output folder, then run this task again.");
			return;
		}
		if (!_state.TryBegin())
		{
			_logger.LogInformation("[RetroTv] A catalog build is already running; this scheduled run stands down.");
			return;
		}
		DateTimeOffset startedAt = DateTimeOffset.UtcNow;
		try
		{
			RetroTvCatalogBuilder.BuildResult buildResult = await _builder.BuildAsync(config, pilot: false, progress, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
			_state.End(new CatalogBuildState.LastBuildSummary
			{
				FinishedAt = DateTimeOffset.UtcNow,
				Pilot = false,
				Version = buildResult.Version,
				ItemCount = buildResult.ItemCount,
				SkippedCount = buildResult.SkippedCount,
				Duration = DateTimeOffset.UtcNow - startedAt,
				Trigger = "scheduled-task"
			});
			_guide.RefreshPoolsFromCatalog(Path.Combine(config.OutputFolder, "catalog.json"));
		}
		catch (OperationCanceledException)
		{
			_state.End(new CatalogBuildState.LastBuildSummary
			{
				FinishedAt = DateTimeOffset.UtcNow,
				Pilot = false,
				Version = 0,
				ItemCount = 0,
				SkippedCount = 0,
				Duration = DateTimeOffset.UtcNow - startedAt,
				Trigger = "scheduled-task",
				Error = "cancelled"
			});
			throw;
		}
		catch (Exception ex2)
		{
			_logger.LogError(ex2, "[RetroTv] Catalog build failed: {Message}", ex2.Message);
			_state.End(new CatalogBuildState.LastBuildSummary
			{
				FinishedAt = DateTimeOffset.UtcNow,
				Pilot = false,
				Version = 0,
				ItemCount = 0,
				SkippedCount = 0,
				Duration = DateTimeOffset.UtcNow - startedAt,
				Trigger = "scheduled-task",
				Error = ex2.Message
			});
		}
	}
}
