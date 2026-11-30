using System;

namespace Jellyfin.Plugin.RetroTv.Catalog;

public class CatalogBuildState
{
	public class LastBuildSummary
	{
		public required DateTimeOffset FinishedAt { get; init; }

		public required bool Pilot { get; init; }

		public required int Version { get; init; }

		public required int ItemCount { get; init; }

		public required int SkippedCount { get; init; }

		public required TimeSpan Duration { get; init; }

		public required string Trigger { get; init; }

		public string? Error { get; init; }
	}

	private readonly object _lock = new object();

	private bool _running;

	public bool IsRunning
	{
		get
		{
			lock (_lock)
			{
				return _running;
			}
		}
	}

	public LastBuildSummary? LastBuild { get; private set; }

	public bool TryBegin()
	{
		lock (_lock)
		{
			if (_running)
			{
				return false;
			}
			_running = true;
			return true;
		}
	}

	public void End(LastBuildSummary summary)
	{
		lock (_lock)
		{
			LastBuild = summary;
			_running = false;
		}
	}
}
