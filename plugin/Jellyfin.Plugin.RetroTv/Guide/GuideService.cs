using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Jellyfin.Plugin.RetroTv.Catalog;
using Jellyfin.Plugin.RetroTv.Guide.Channels;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.RetroTv.Guide;

public class GuideService
{
	public class GuideChannel
	{
		public required ChannelDefinition Definition { get; init; }

		public required List<ScheduleEngine.GuideItem> Items { get; init; }
	}

	private class BreakPoolDocument
	{
		[JsonPropertyName("spots")]
		public List<BreakPoolSpot> Spots { get; set; } = new List<BreakPoolSpot>();
	}

	private class BreakPoolSpot
	{
		[JsonPropertyName("identifier")]
		public string Identifier { get; set; } = string.Empty;

		[JsonPropertyName("title")]
		public string Title { get; set; } = string.Empty;

		[JsonPropertyName("year")]
		public int? Year { get; set; }

		[JsonPropertyName("runtime_seconds")]
		public int RuntimeSeconds { get; set; }

		[JsonPropertyName("mp4_url")]
		public string Mp4Url { get; set; } = string.Empty;

		[JsonPropertyName("poster_url")]
		public string? PosterUrl { get; set; }
	}

	public class PoolsDocument
	{
		[JsonPropertyName("library")]
		public string Library { get; set; } = "Retro TV";

		[JsonPropertyName("generated_at")]
		public string GeneratedAt { get; set; } = string.Empty;

		[JsonPropertyName("channels")]
		public List<PoolChannel> Channels { get; set; } = new List<PoolChannel>();

		[JsonPropertyName("counts")]
		public PoolsCounts? Counts { get; set; }
	}

	public class PoolsCounts
	{
		[JsonPropertyName("channels")]
		public int Channels { get; set; }

		[JsonPropertyName("items")]
		public int Items { get; set; }
	}

	public class PoolChannel
	{
		[JsonPropertyName("id")]
		public string Id { get; set; } = string.Empty;

		[JsonPropertyName("slug")]
		public string Slug { get; set; } = string.Empty;

		[JsonPropertyName("name")]
		public string Name { get; set; } = string.Empty;

		[JsonPropertyName("tier")]
		public string Tier { get; set; } = "pd";

		[JsonPropertyName("items")]
		public List<PoolItem> Items { get; set; } = new List<PoolItem>();
	}

	public class PoolItem
	{
		[JsonPropertyName("identifier")]
		public string Identifier { get; set; } = string.Empty;

		[JsonPropertyName("title")]
		public string Title { get; set; } = string.Empty;

		[JsonPropertyName("year")]
		public int? Year { get; set; }

		[JsonPropertyName("runtime_seconds")]
		public int RuntimeSeconds { get; set; }

		[JsonPropertyName("licenseurl")]
		public string LicenseUrl { get; set; } = string.Empty;

		[JsonPropertyName("tier")]
		public string Tier { get; set; } = "pd";

		[JsonPropertyName("collection")]
		public List<string> Collection { get; set; } = new List<string>();

		[JsonPropertyName("mp4_url")]
		public string Mp4Url { get; set; } = string.Empty;

		[JsonPropertyName("poster_url")]
		public string? PosterUrl { get; set; }

		[JsonPropertyName("description")]
		public string Description { get; set; } = string.Empty;
	}

	private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
	{
		PropertyNameCaseInsensitive = true,
		WriteIndented = true
	};

	private readonly ILogger<GuideService> _logger;

	private readonly WeatherChannel _weather;

	private readonly string _poolsPath;

	private readonly object _lock = new object();

	private IReadOnlyList<ChannelDefinition> _lineup = Array.Empty<ChannelDefinition>();

	private List<GuideChannel> _channels = new List<GuideChannel>();

	private bool _loaded;

	private IReadOnlyList<ScheduleEngine.BreakSpot> _breakPool = Array.Empty<ScheduleEngine.BreakSpot>();

	private IReadOnlyList<ScheduleEngine.BreakSpot> _breakPoolShort = Array.Empty<ScheduleEngine.BreakSpot>();

	public bool CommercialBreaksEnabled => ((BasePlugin<PluginConfiguration>)(object)Plugin.Instance)?.Configuration.CommercialBreaksEnabled ?? true;

	public (int Pool, int ShortPool, int Channels) BreakStats => (Pool: _breakPool.Count, ShortPool: _breakPoolShort.Count, Channels: Enumerable.Count(GetActiveChannels(), (GuideChannel c) => ChannelGetsBreaks(c.Definition)));

	public GuideService(IApplicationPaths applicationPaths, ILogger<GuideService> logger, WeatherChannel weather)
	{
		_logger = logger;
		_weather = weather;
		_poolsPath = Path.Combine(applicationPaths.ProgramDataPath, "RetroTv", "pools.json");
		_lineup = ChannelLineup.Load(logger);
		LoadBreakPool();
	}

	public static bool ChannelGetsBreaks(ChannelDefinition def)
	{
		if (def.Weather)
		{
			return false;
		}
		return !ScheduleEngine.CommercialBreaks.ExcludedSlugs.Contains(def.Slug);
	}

	public IReadOnlyList<ScheduleEngine.GuideItem> GetEffectiveItems(GuideChannel channel)
	{
		if (channel.Definition.Weather || !string.IsNullOrEmpty(channel.Definition.PlutoChannelId) || !CommercialBreaksEnabled || !ChannelGetsBreaks(channel.Definition))
		{
			return channel.Items;
		}
		if (_breakPool.Count == 0)
		{
			return channel.Items;
		}
		return ScheduleEngine.CommercialBreaks.BuildEffectiveItems(channel.Items, channel.Definition.Slug, _breakPoolShort, _breakPool);
	}

	public IReadOnlyList<GuideChannel> GetActiveChannels()
	{
		EnsureLoaded();
		lock (_lock)
		{
			return _channels.ToList();
		}
	}

	public IReadOnlyList<ChannelDefinition> GetLineup()
	{
		EnsureLoaded();
		return _lineup;
	}

	public List<ScheduleEngine.ScheduledProgramme> GetSchedule(GuideChannel channel, DateTimeOffset from, double hours)
	{
		if (channel.Definition.Weather)
		{
			return _weather.GetSchedule(from, hours);
		}
		return ScheduleEngine.ScheduleFrom(GetEffectiveItems(channel), from, hours);
	}

	public ScheduleEngine.ScheduledProgramme? GetNowPlaying(GuideChannel channel, DateTimeOffset at)
	{
		if (channel.Definition.Weather)
		{
			List<ScheduleEngine.ScheduledProgramme> schedule = _weather.GetSchedule(at, 1.0);
			if (schedule.Count != 0)
			{
				return schedule[0];
			}
			return null;
		}
		IReadOnlyList<ScheduleEngine.GuideItem> effectiveItems = GetEffectiveItems(channel);
		if (effectiveItems.Count != 0)
		{
			return ScheduleEngine.ProgramAt(effectiveItems, at);
		}
		return null;
	}

	public bool RefreshPoolsFromCatalog(string catalogPath)
	{
		try
		{
			if (!File.Exists(catalogPath))
			{
				_logger.LogWarning("[RetroTv] Cannot refresh guide pools: catalog.json not found at {Path}", catalogPath);
				return false;
			}
			RetroTvCatalogBuilder.CatalogDocument catalogDocument = JsonSerializer.Deserialize<RetroTvCatalogBuilder.CatalogDocument>(File.ReadAllText(catalogPath), JsonOptions);
			if (catalogDocument?.Items == null)
			{
				_logger.LogWarning("[RetroTv] Cannot refresh guide pools: catalog.json at {Path} did not parse as a catalog.", catalogPath);
				return false;
			}
			EnsureLoaded();
			PoolsDocument poolsDocument = ((!File.Exists(_poolsPath)) ? new PoolsDocument
			{
				Library = "Retro TV",
				GeneratedAt = DateTimeOffset.UtcNow.ToString("o")
			} : (JsonSerializer.Deserialize<PoolsDocument>(File.ReadAllText(_poolsPath), JsonOptions) ?? new PoolsDocument
			{
				Library = "Retro TV",
				GeneratedAt = DateTimeOffset.UtcNow.ToString("o")
			}));
			poolsDocument.GeneratedAt = DateTimeOffset.UtcNow.ToString("o");
			Dictionary<string, PoolChannel> dictionary = poolsDocument.Channels.ToDictionary((PoolChannel c) => c.Name, (PoolChannel c) => c, StringComparer.OrdinalIgnoreCase);
			int num = 0;
			int num2 = 0;
			foreach (ChannelDefinition def in _lineup)
			{
				if (!def.Enabled || def.Weather || string.IsNullOrEmpty(def.Folder))
				{
					continue;
				}
				if (!dictionary.TryGetValue(def.Name, out var value))
				{
					value = new PoolChannel
					{
						Id = def.ChannelId,
						Slug = def.Slug,
						Name = def.Name,
						Tier = def.Tier,
						Items = new List<PoolItem>()
					};
					poolsDocument.Channels.Add(value);
					dictionary[def.Name] = value;
				}
				List<CatalogEntry> list = catalogDocument.Items.Where((CatalogEntry e) => e.Tier == def.Tier && def.Matches(e.Folder, e.Title, e.Description, e.Year)).ToList();
				if (list.Count == 0)
				{
					continue;
				}
				Dictionary<string, PoolItem> dictionary2 = value.Items.ToDictionary((PoolItem i) => i.Identifier, (PoolItem i) => i, StringComparer.Ordinal);
				foreach (CatalogEntry item in list)
				{
					if (dictionary2.TryGetValue(item.Identifier, out var value2))
					{
						value2.Title = item.Title;
						value2.Year = item.Year;
						value2.RuntimeSeconds = item.RuntimeSeconds ?? 1800;
						value2.Mp4Url = item.Mp4Url;
						value2.PosterUrl = item.PosterUrl;
						value2.Description = item.Description;
						num2++;
						continue;
					}
					PoolItem poolItem = new PoolItem
					{
						Identifier = item.Identifier,
						Title = item.Title,
						Year = item.Year,
						RuntimeSeconds = (item.RuntimeSeconds ?? 1800),
						LicenseUrl = item.LicenseUrl,
						Tier = item.Tier,
						Collection = item.Collection,
						Mp4Url = item.Mp4Url,
						PosterUrl = item.PosterUrl,
						Description = item.Description
					};
					value.Items.Add(poolItem);
					dictionary2[item.Identifier] = poolItem;
					num++;
				}
				if (def.OldestFirst)
				{
					value.Items.Sort((PoolItem a, PoolItem b) =>
					{
						int num3 = a.Year ?? int.MaxValue;
						int value3 = b.Year ?? int.MaxValue;
						int num4 = num3.CompareTo(value3);
						return (num4 == 0) ? string.Compare(a.Title, b.Title, StringComparison.Ordinal) : num4;
					});
				}
			}
			poolsDocument.Counts = new PoolsCounts
			{
				Channels = poolsDocument.Channels.Count,
				Items = poolsDocument.Channels.Sum((PoolChannel c) => c.Items.Count)
			};
			Directory.CreateDirectory(Path.GetDirectoryName(_poolsPath));
			File.WriteAllText(_poolsPath, JsonSerializer.Serialize(poolsDocument, JsonOptions) + "\n");
			_logger.LogInformation("[RetroTv] Guide pools merged from catalog: {Channels} channels, {Items} items ({Added} added, {Updated} updated) -> {Path}", poolsDocument.Channels.Count, poolsDocument.Counts.Items, num, num2, _poolsPath);
			lock (_lock)
			{
				_loaded = false;
			}
			EnsureLoaded();
			return true;
		}
		catch (Exception ex)
		{
			_logger.LogWarning(ex, "[RetroTv] Guide pool refresh from catalog failed (old pools keep serving): {Message}", ex.Message);
			return false;
		}
	}

	public string BuildM3u(string baseUrl)
	{
		List<string> list = new List<string> { "#EXTM3U x-tvg-url=\"" + baseUrl + "/RetroTv/guide.xml\"" };
		foreach (GuideChannel activeChannel in GetActiveChannels())
		{
			ChannelDefinition definition = activeChannel.Definition;
			list.Add("#EXTINF:-1 tvg-id=\"" + definition.ChannelId + "\" tvg-chno=\"" + definition.Number.ToString(CultureInfo.InvariantCulture) + "\" tvg-name=\"" + XmlEscape(definition.Name) + "\" tvg-logo=\"" + baseUrl + "/RetroTv/Guide/Icon\" group-title=\"Retro TV\"," + definition.Name);
			list.Add(baseUrl + "/RetroTv/Live/" + definition.Slug);
		}
		return string.Join("\n", list) + "\n";
	}

	public string BuildXmltv(double hours = 96.0)
	{
		DateTimeOffset utcNow = DateTimeOffset.UtcNow;
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
		stringBuilder.Append("<tv generator-info-name=\"Retro TV\" generator-info-url=\"https://github.com/athlon1982/retro-tv\">\n");
		foreach (GuideChannel activeChannel in GetActiveChannels())
		{
			stringBuilder.Append("  <channel id=\"").Append(activeChannel.Definition.ChannelId).Append("\">\n");
			stringBuilder.Append("    <display-name>").Append(XmlEscape(activeChannel.Definition.Name)).Append("</display-name>\n");
			stringBuilder.Append("  </channel>\n");
		}
		foreach (GuideChannel activeChannel2 in GetActiveChannels())
		{
			foreach (ScheduleEngine.ScheduledProgramme item in GetSchedule(activeChannel2, utcNow, hours))
			{
				stringBuilder.Append("  <programme start=\"").Append(XmltvTime(item.Start)).Append("\" stop=\"")
					.Append(XmltvTime(item.Stop))
					.Append("\" channel=\"")
					.Append(activeChannel2.Definition.ChannelId)
					.Append("\">\n");
				stringBuilder.Append("    <title>").Append(XmlEscape(item.Item.Title)).Append("</title>\n");
				if (!string.IsNullOrWhiteSpace(item.Item.Description))
				{
					stringBuilder.Append("    <desc>").Append(XmlEscape(item.Item.Description)).Append("</desc>\n");
				}
				if (!string.IsNullOrWhiteSpace(item.Item.PosterUrl))
				{
					stringBuilder.Append("    <icon src=\"").Append(XmlEscape(item.Item.PosterUrl)).Append("\"/>\n");
				}
				stringBuilder.Append("    <category>Retro TV</category>\n");
				if (item.Item.IsCommercialBreak)
				{
					stringBuilder.Append("    <category>Commercial Break</category>\n");
				}
				else
				{
					stringBuilder.Append("    <category>").Append((item.Item.Tier == "user-uploaded") ? "User-Uploaded Recording" : "Public Domain").Append("</category>\n");
				}
				stringBuilder.Append("  </programme>\n");
			}
		}
		stringBuilder.Append("</tv>\n");
		return stringBuilder.ToString();
	}

	public object BuildGuideJson(double hours = 96.0)
	{
		DateTimeOffset now = DateTimeOffset.UtcNow;
		(int, int, int) breakStats = BreakStats;
		return new
		{
			library = "Retro TV",
			generated_at = now.ToString("o"),
			hours = hours,
			anchor = ScheduleEngine.Anchor.ToString("o"),
			attribution = "Program data from the Internet Archive. Weather data by Open-Meteo.com.",
			commercial_breaks = (CommercialBreaksEnabled && _breakPool.Count > 0),
			commercial_break_pool = breakStats.Item1,
			commercial_break_channels = breakStats.Item3,
			channels = (from ch in GetActiveChannels()
				select new
				{
					id = ch.Definition.ChannelId,
					slug = ch.Definition.Slug,
					number = ch.Definition.Number,
					name = ch.Definition.Name,
					@group = ch.Definition.Group,
					tier = ch.Definition.Tier,
					weather = ch.Definition.Weather,
					programs = (from p in GetSchedule(ch, now, hours)
						select new
						{
							start = p.Start.ToString("o"),
							stop = p.Stop.ToString("o"),
							title = p.Item.Title,
							year = p.Item.Year,
							description = p.Item.Description,
							identifier = p.Item.Identifier,
							poster_url = p.Item.PosterUrl,
							tier = p.Item.Tier,
							runtime_seconds = p.Item.EffectiveRuntimeSeconds,
							commercial_break = p.Item.IsCommercialBreak
						}).ToList()
				}).ToList()
		};
	}

	private void EnsureLoaded()
	{
		lock (_lock)
		{
			if (!_loaded)
			{
				_channels = LoadPools();
				_loaded = true;
			}
		}
	}

	private void LoadBreakPool()
	{
		try
		{
			Assembly executingAssembly = Assembly.GetExecutingAssembly();
			string text = executingAssembly.GetManifestResourceNames().FirstOrDefault((string n) => n.EndsWith("breaks-pool.json", StringComparison.OrdinalIgnoreCase));
			if (text == null)
			{
				_logger.LogWarning("[RetroTv] Embedded breaks-pool.json was not found; commercial breaks are disabled.");
				return;
			}
			using Stream stream = executingAssembly.GetManifestResourceStream(text);
			using StreamReader streamReader = new StreamReader(stream);
			BreakPoolDocument breakPoolDocument = JsonSerializer.Deserialize<BreakPoolDocument>(streamReader.ReadToEnd(), JsonOptions);
			if (breakPoolDocument?.Spots == null)
			{
				_logger.LogWarning("[RetroTv] breaks-pool.json did not parse; commercial breaks are disabled.");
				return;
			}
			_breakPoolShort = (_breakPool = (from s in breakPoolDocument.Spots
				where !string.IsNullOrWhiteSpace(s.Mp4Url) && s.RuntimeSeconds >= 20 && s.RuntimeSeconds <= 90
				select new ScheduleEngine.BreakSpot
				{
					Identifier = s.Identifier,
					Title = s.Title,
					Year = s.Year,
					RuntimeSeconds = s.RuntimeSeconds,
					Mp4Url = s.Mp4Url,
					PosterUrl = s.PosterUrl
				}).ToList()).Where((ScheduleEngine.BreakSpot s) => s.RuntimeSeconds >= 30 && s.RuntimeSeconds <= 60).ToList();
			_logger.LogInformation("[RetroTv] Break pool loaded: {Pool} eligible spots, {Short} in the 30–60 s break range.", _breakPool.Count, _breakPoolShort.Count);
		}
		catch (Exception ex)
		{
			_logger.LogWarning(ex, "[RetroTv] Break pool failed to load: {Message} — commercial breaks are disabled.", ex.Message);
			_breakPool = Array.Empty<ScheduleEngine.BreakSpot>();
			_breakPoolShort = Array.Empty<ScheduleEngine.BreakSpot>();
		}
	}

	private List<GuideChannel> LoadPools()
	{
		List<GuideChannel> list = new List<GuideChannel>();
		PoolsDocument poolsDocument = null;
		try
		{
			if (File.Exists(_poolsPath))
			{
				poolsDocument = JsonSerializer.Deserialize<PoolsDocument>(File.ReadAllText(_poolsPath), JsonOptions);
			}
			else
			{
				Assembly executingAssembly = Assembly.GetExecutingAssembly();
				string text = executingAssembly.GetManifestResourceNames().FirstOrDefault((string n) => n.EndsWith("pools-seed.json", StringComparison.OrdinalIgnoreCase));
				if (text != null)
				{
					using Stream stream = executingAssembly.GetManifestResourceStream(text);
					using StreamReader streamReader = new StreamReader(stream);
					string text2 = streamReader.ReadToEnd();
					poolsDocument = JsonSerializer.Deserialize<PoolsDocument>(text2, JsonOptions);
					if (poolsDocument != null)
					{
						Directory.CreateDirectory(Path.GetDirectoryName(_poolsPath));
						File.WriteAllText(_poolsPath, text2);
						_logger.LogInformation("[RetroTv] Seeded guide pools from the built-in snapshot: {Channels} channels, {Items} items.", poolsDocument.Channels.Count, poolsDocument.Channels.Sum((PoolChannel c) => c.Items.Count));
					}
				}
			}
		}
		catch (Exception ex)
		{
			_logger.LogWarning(ex, "[RetroTv] Guide pools failed to load ({Path}): {Message}", _poolsPath, ex.Message);
			poolsDocument = null;
		}
		if (poolsDocument == null)
		{
			return list;
		}
		Dictionary<string, ChannelDefinition> dictionary = _lineup.Where((ChannelDefinition d) => d.Enabled && !d.Weather && !string.IsNullOrEmpty(d.Folder)).ToDictionary((ChannelDefinition d) => d.Name, (ChannelDefinition d) => d, StringComparer.OrdinalIgnoreCase);
		foreach (PoolChannel channel in poolsDocument.Channels)
		{
			if (!dictionary.TryGetValue(channel.Name, out var value))
			{
				_logger.LogInformation("[RetroTv] Pool channel \"{Name}\" has no lineup definition and was ignored.", channel.Name);
				continue;
			}
			List<ScheduleEngine.GuideItem> items = (from i in channel.Items
				where !string.IsNullOrWhiteSpace(i.Mp4Url) && i.RuntimeSeconds > 0
				select new ScheduleEngine.GuideItem
				{
					Identifier = i.Identifier,
					Title = i.Title,
					Year = i.Year,
					RuntimeSeconds = i.RuntimeSeconds,
					Description = (i.Description ?? string.Empty),
					Mp4Url = i.Mp4Url,
					PosterUrl = i.PosterUrl,
					Tier = (string.IsNullOrWhiteSpace(i.Tier) ? "pd" : i.Tier)
				}).ToList();
			items = ScheduleEngine.OrderItems(items, value.OldestFirst);
			if (items.Count != 0)
			{
				list.Add(new GuideChannel
				{
					Definition = value,
					Items = items
				});
			}
		}
		ChannelDefinition channelDefinition = _lineup.FirstOrDefault((ChannelDefinition d) => d.Weather && d.Enabled);
		if (channelDefinition != null)
		{
			list.Add(new GuideChannel
			{
				Definition = channelDefinition,
				Items = new List<ScheduleEngine.GuideItem>()
			});
		}
		foreach (ChannelDefinition item in _lineup.Where((ChannelDefinition d) => d.Enabled && !string.IsNullOrEmpty(d.PlutoChannelId)))
		{
			list.Add(new GuideChannel
			{
				Definition = item,
				Items = new List<ScheduleEngine.GuideItem>
				{
					new ScheduleEngine.GuideItem
					{
						Identifier = "pluto-" + item.PlutoChannelId + "--live",
						Title = item.Name + " • LIVE",
						RuntimeSeconds = 86400,
						Description = "Live from Pluto TV.",
						Mp4Url = string.Empty,
						Tier = item.Tier
					}
				}
			});
		}
		list.Sort((GuideChannel a, GuideChannel b) => a.Definition.Number.CompareTo(b.Definition.Number));
		_logger.LogInformation("[RetroTv] Guide loaded: {Count} active channels ({Names}).", list.Count, string.Join(", ", list.Select((GuideChannel c) => c.Definition.Number + " " + c.Definition.Name)));
		return list;
	}

	internal static string XmlEscape(string? s)
	{
		return (s ?? string.Empty).Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal)
			.Replace("\"", "&quot;", StringComparison.Ordinal)
			.Replace("'", "&apos;", StringComparison.Ordinal);
	}

	internal static string XmltvTime(DateTimeOffset t)
	{
		return t.UtcDateTime.ToString("yyyyMMddHHmmss +0000", CultureInfo.InvariantCulture);
	}
}
