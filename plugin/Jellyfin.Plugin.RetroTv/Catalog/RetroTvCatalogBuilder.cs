using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.RetroTv.Catalog;

public class RetroTvCatalogBuilder
{
	public class BuildResult
	{
		public required string OutputDir { get; init; }

		public required bool Pilot { get; init; }

		public required int Version { get; init; }

		public required int ItemCount { get; init; }

		public required int SkippedCount { get; init; }

		public required Dictionary<string, int> ByFolder { get; init; }

		public required Dictionary<string, int> ByTier { get; init; }

		public required TimeSpan Duration { get; init; }

		public string? Error { get; init; }
	}

	public class CatalogDocument
	{
		[JsonPropertyName("library")]
		public string Library { get; set; } = string.Empty;

		[JsonPropertyName("version")]
		public int Version { get; set; }

		[JsonPropertyName("generated_at")]
		public string GeneratedAt { get; set; } = string.Empty;

		[JsonPropertyName("pilot")]
		public bool Pilot { get; set; }

		[JsonPropertyName("counts")]
		public CatalogCounts Counts { get; set; } = new CatalogCounts();

		[JsonPropertyName("items")]
		public List<CatalogEntry> Items { get; set; } = new List<CatalogEntry>();

		[JsonPropertyName("skipped")]
		public List<CatalogSkipped> Skipped { get; set; } = new List<CatalogSkipped>();
	}

	public class CatalogCounts
	{
		[JsonPropertyName("items")]
		public int Items { get; set; }

		[JsonPropertyName("by_folder")]
		public Dictionary<string, int> ByFolder { get; set; } = new Dictionary<string, int>();

		[JsonPropertyName("by_tier")]
		public Dictionary<string, int> ByTier { get; set; } = new Dictionary<string, int>();
	}

	private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
	{
		PropertyNameCaseInsensitive = true,
		WriteIndented = true
	};

	private readonly InternetArchiveClient _ia;

	private readonly ILogger<RetroTvCatalogBuilder> _logger;

	public RetroTvCatalogBuilder(InternetArchiveClient ia, ILogger<RetroTvCatalogBuilder> logger)
	{
		_ia = ia;
		_logger = logger;
	}

	public async Task<BuildResult> BuildAsync(PluginConfiguration config, bool pilot, IProgress<double>? progress, CancellationToken cancellationToken)
	{
		DateTimeOffset startedAt = DateTimeOffset.UtcNow;
		string outputDir = config.OutputFolder;
		if (string.IsNullOrWhiteSpace(outputDir))
		{
			throw new InvalidOperationException("OutputFolder is not set. Open the Retro TV plugin settings and choose the output folder.");
		}
		_ia.RequestsPerSecond = config.RequestsPerSecond;
		List<CatalogFolder> folders = ParseJson<List<CatalogFolder>>(config.FoldersJson, "FoldersJson");
		List<PilotItem> pilotItems = ParseJson<List<PilotItem>>(config.PilotJson, "PilotJson");
		HashSet<string> pruneSet = new HashSet<string>(ParseJson<List<string>>(config.PruneJson, "PruneJson"), StringComparer.Ordinal);
		Dictionary<string, TitleOverride> overrides = ParseJson<Dictionary<string, TitleOverride>>(config.OverridesJson, "OverridesJson");
		Directory.CreateDirectory(outputDir);
		WriteFolderJpg(outputDir);
		string catalogPath = Path.Combine(outputDir, "catalog.json");
		int prevVersion = 0;
		try
		{
			prevVersion = JsonSerializer.Deserialize<CatalogDocument>(await File.ReadAllTextAsync(catalogPath, cancellationToken).ConfigureAwait(continueOnCapturedContext: false), JsonOptions)?.Version ?? 0;
			File.Copy(catalogPath, Path.Combine(outputDir, "catalog.prev.json"), overwrite: true);
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch
		{
		}
		List<(string Folder, string Tier, string Identifier, bool MultiFile)> jobs = new List<(string, string, string, bool)>();
		if (pilot)
		{
			jobs.AddRange(pilotItems.Select((PilotItem p) => (Folder: p.Folder, Tier: p.Tier, Identifier: p.Identifier, false)));
			_logger.LogInformation("[RetroTv] Pilot mode: {Count} curated items", jobs.Count);
		}
		else
		{
			foreach (CatalogFolder folder in folders)
			{
				cancellationToken.ThrowIfCancellationRequested();
				if (folder.Tier == "user-uploaded" && !config.IncludeUserUploadedTier)
				{
					_logger.LogInformation("[RetroTv] Skipping folder \"{Folder}\" (user-uploaded tier disabled in config)", folder.Name);
					continue;
				}
				_logger.LogInformation("[RetroTv] Searching \"{Folder}\" ({Tier}) — {Query} [limit {Limit}]", folder.Name, folder.Tier, folder.Query, folder.Limit);
				var (list, num) = await _ia.SearchAsync(folder.Query, Math.Min(folder.Limit, 1000), 0, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
				_logger.LogInformation("[RetroTv] Found {NumFound} total, taking {Count}", num, list.Count);
				foreach (InternetArchiveClient.IaSearchDoc item in list)
				{
					jobs.Add((folder.Name, folder.Tier, item.Identifier, folder.MultiFile));
				}
			}
		}
		List<CatalogEntry> items = new List<CatalogEntry>();
		List<CatalogSkipped> skipped = new List<CatalogSkipped>();
		for (int i = 0; i < jobs.Count; i++)
		{
			cancellationToken.ThrowIfCancellationRequested();
			(string Folder, string Tier, string Identifier, bool MultiFile) job = jobs[i];
			try
			{
				List<CatalogEntry> list2 = await BuildItemAsync(_ia, outputDir, job.Folder, job.Tier, job.Identifier, job.MultiFile, pruneSet, overrides, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
				if (list2.Count > 0)
				{
					items.AddRange(list2);
					_logger.LogInformation("[RetroTv] - {Identifier} [{Folder} / {Tier}] OK ({Count} entries)", job.Identifier, job.Folder, job.Tier, list2.Count);
				}
				else
				{
					skipped.Add(new CatalogSkipped
					{
						Identifier = job.Identifier,
						Folder = job.Folder,
						Reason = "skipped (see log)"
					});
				}
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (Exception ex3)
			{
				skipped.Add(new CatalogSkipped
				{
					Identifier = job.Identifier,
					Folder = job.Folder,
					Reason = "error: " + ex3.Message
				});
				_logger.LogWarning(ex3, "[RetroTv] - {Identifier} [{Folder} / {Tier}] ERROR ({Message})", job.Identifier, job.Folder, job.Tier, ex3.Message);
			}
			progress?.Report((jobs.Count == 0) ? 1.0 : ((double)(i + 1) / (double)jobs.Count));
		}
		Dictionary<string, int> byFolder = new Dictionary<string, int>(StringComparer.Ordinal);
		Dictionary<string, int> byTier = new Dictionary<string, int>(StringComparer.Ordinal);
		foreach (CatalogEntry item2 in items)
		{
			byFolder[item2.Folder] = ((!byFolder.TryGetValue(item2.Folder, out var value)) ? 1 : (value + 1));
			byTier[item2.Tier] = ((!byTier.TryGetValue(item2.Tier, out var value2)) ? 1 : (value2 + 1));
		}
		CatalogDocument document = new CatalogDocument
		{
			Library = config.LibraryName,
			Version = prevVersion + 1,
			GeneratedAt = DateTimeOffset.UtcNow.ToString("o"),
			Pilot = pilot,
			Counts = new CatalogCounts
			{
				Items = items.Count,
				ByFolder = byFolder,
				ByTier = byTier
			},
			Items = items,
			Skipped = skipped
		};
		await File.WriteAllTextAsync(catalogPath, JsonSerializer.Serialize(document, JsonOptions) + "\n", cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		_logger.LogInformation("[RetroTv] Done: {Items} items, {Skipped} skipped. Catalog v{Version} -> {Path}", items.Count, skipped.Count, document.Version, catalogPath);
		return new BuildResult
		{
			OutputDir = outputDir,
			Pilot = pilot,
			Version = document.Version,
			ItemCount = items.Count,
			SkippedCount = skipped.Count,
			ByFolder = byFolder,
			ByTier = byTier,
			Duration = DateTimeOffset.UtcNow - startedAt
		};
	}

	private async Task<List<CatalogEntry>> BuildItemAsync(InternetArchiveClient client, string outDir, string folder, string tier, string identifier, bool multiFile, HashSet<string> pruneSet, Dictionary<string, TitleOverride> overrides, CancellationToken cancellationToken)
	{
		if (pruneSet.Contains(identifier))
		{
			_logger.LogInformation("[RetroTv] - {Identifier} SKIP (pruned)", identifier);
			return new List<CatalogEntry>();
		}
		InternetArchiveClient.IaMetadataResponse iaMetadataResponse = await client.MetadataAsync(identifier, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		InternetArchiveClient.IaMetadata meta = iaMetadataResponse.Metadata;
		List<InternetArchiveClient.IaFile> files = iaMetadataResponse.Files;
		string licenseUrl = FirstString(meta.LicenseUrl);
		if (tier == "pd" && !licenseUrl.Contains("publicdomain", StringComparison.OrdinalIgnoreCase))
		{
			_logger.LogInformation("[RetroTv] - {Identifier} SKIP (pd tier requires publicdomain licenseurl, got: {License})", identifier, (licenseUrl.Length == 0) ? "(none)" : licenseUrl);
			return new List<CatalogEntry>();
		}
		List<(InternetArchiveClient.IaFile, int)> list = (from f in files
			select (File: f, Score: ScoreMp4(f, identifier)) into x
			where x.Score >= 0
			orderby x.Score descending
			select x).ToList();
		if (list.Count == 0)
		{
			_logger.LogInformation("[RetroTv] - {Identifier} SKIP (no MP4 derivative)", identifier);
			return new List<CatalogEntry>();
		}
		string text = FirstString(meta.Title);
		if (string.IsNullOrWhiteSpace(text))
		{
			text = identifier;
		}
		text = text.Trim();
		int? num = ParseYear(meta.Year);
		string description = StripHtml(FirstString(meta.Description)).Trim();
		if (description.Length > 1000)
		{
			description = description.Substring(0, 1000);
		}
		overrides.TryGetValue(identifier, out TitleOverride value);
		string finalTitle = value?.Title ?? text;
		int? finalYear = value?.Year ?? num;
		List<string> collection = AsStringList(meta.Collection);
		InternetArchiveClient.IaFile posterFile = files.Find((InternetArchiveClient.IaFile f) => f.Name == "__ia_thumb.jpg");
		string posterUrl = ((posterFile == null) ? null : ("https://archive.org/download/" + Uri.EscapeDataString(identifier) + "/__ia_thumb.jpg"));
		string safeFolder = Sanitize(folder);
		if (!multiFile)
		{
			InternetArchiveClient.IaFile item = list[0].Item1;
			InternetArchiveClient.IaFile small = files.Find((InternetArchiveClient.IaFile f) => f.Name.EndsWith("_512kb.mp4", StringComparison.OrdinalIgnoreCase));
			int? runtimeSeconds = ParseRuntimeSeconds(meta, item);
			string mp4Url = $"{"https://archive.org"}/download/{Uri.EscapeDataString(identifier)}/{EncodeUriComponentPath(item.Name)}";
			string baseName = Sanitize(finalYear.HasValue ? $"{finalTitle} ({finalYear.Value})" : finalTitle);
			string itemDir = Path.Combine(outDir, safeFolder, baseName);
			Directory.CreateDirectory(itemDir);
			string strmName = baseName + ".strm";
			string nfoName = baseName + ".nfo";
			await File.WriteAllTextAsync(Path.Combine(itemDir, strmName), mp4Url + "\n", cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
			CatalogEntry entry = new CatalogEntry
			{
				Identifier = identifier,
				Title = finalTitle,
				Year = finalYear,
				RuntimeSeconds = runtimeSeconds,
				LicenseUrl = licenseUrl,
				Tier = tier,
				Collection = collection,
				Folder = folder,
				Mp4Url = mp4Url,
				Mp4512kbUrl = ((small == null) ? null : $"{"https://archive.org"}/download/{Uri.EscapeDataString(identifier)}/{EncodeUriComponentPath(small.Name)}"),
				PosterUrl = posterUrl,
				Description = description,
				Files = new CatalogFiles
				{
					Strm = $"{safeFolder}/{baseName}/{strmName}",
					Nfo = $"{safeFolder}/{baseName}/{nfoName}",
					Poster = ((posterFile == null) ? null : (safeFolder + "/" + baseName + "/poster.jpg"))
				}
			};
			await File.WriteAllTextAsync(Path.Combine(itemDir, nfoName), NfoWriter.BuildNfo(entry), cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
			if (posterFile != null && posterUrl != null)
			{
				byte[] bytes = await client.DownloadBytesAsync(posterUrl, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
				await File.WriteAllBytesAsync(Path.Combine(itemDir, "poster.jpg"), bytes, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
			}
			return new List<CatalogEntry> { entry };
		}
		Dictionary<string, (InternetArchiveClient.IaFile, int)> dictionary = new Dictionary<string, (InternetArchiveClient.IaFile, int)>(StringComparer.OrdinalIgnoreCase);
		foreach (var item5 in list)
		{
			InternetArchiveClient.IaFile item2 = item5.Item1;
			int item3 = item5.Item2;
			string input = Regex.Replace((item2.Name ?? string.Empty).Replace('\\', '/').Split('/').Last(), "\\.mp4$", string.Empty, RegexOptions.IgnoreCase);
			input = Regex.Replace(input, "(\\.ia|_512kb|_edit)$", string.Empty, RegexOptions.IgnoreCase);
			if (input.Length != 0 && (!dictionary.TryGetValue(input, out var value2) || item3 > value2.Item2))
			{
				dictionary[input] = (item2, item3);
			}
		}
		List<CatalogEntry> entries = new List<CatalogEntry>();
		HashSet<string> seenIds = new HashSet<string>(StringComparer.Ordinal);
		foreach (KeyValuePair<string, (InternetArchiveClient.IaFile, int)> item6 in dictionary.OrderBy((KeyValuePair<string, (InternetArchiveClient.IaFile File, int Score)> kv) => kv.Key, StringComparer.OrdinalIgnoreCase))
		{
			item6.Deconstruct(out var key, out var value3);
			(InternetArchiveClient.IaFile, int) tuple = value3;
			string text2 = key;
			InternetArchiveClient.IaFile item4 = tuple.Item1;
			string nfoName = EpisodeTitleFromFileName(text2, finalTitle);
			string strmName = identifier + "--" + Sanitize(text2).Replace(' ', '-').ToLowerInvariant();
			if (strmName.Length > 120)
			{
				strmName = strmName.Substring(0, 120).TrimEnd('-');
			}
			if (seenIds.Add(strmName))
			{
				int? runtimeSeconds = ParseRuntimeSeconds(meta, item4);
				string itemDir = $"{"https://archive.org"}/download/{Uri.EscapeDataString(identifier)}/{EncodeUriComponentPath(item4.Name)}";
				string baseName = Sanitize(nfoName);
				string mp4Url = Path.Combine(outDir, safeFolder, baseName);
				Directory.CreateDirectory(mp4Url);
				string epStrm = baseName + ".strm";
				string epNfo = baseName + ".nfo";
				await File.WriteAllTextAsync(Path.Combine(mp4Url, epStrm), itemDir + "\n", cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
				CatalogEntry entry = new CatalogEntry
				{
					Identifier = strmName,
					Title = nfoName,
					Year = finalYear,
					RuntimeSeconds = runtimeSeconds,
					LicenseUrl = licenseUrl,
					Tier = tier,
					Collection = collection,
					Folder = folder,
					Mp4Url = itemDir,
					Mp4512kbUrl = null,
					PosterUrl = posterUrl,
					Description = description,
					Files = new CatalogFiles
					{
						Strm = $"{safeFolder}/{baseName}/{epStrm}",
						Nfo = $"{safeFolder}/{baseName}/{epNfo}",
						Poster = ((posterFile == null) ? null : (safeFolder + "/" + baseName + "/poster.jpg"))
					}
				};
				await File.WriteAllTextAsync(Path.Combine(mp4Url, epNfo), NfoWriter.BuildNfo(entry), cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
				entries.Add(entry);
			}
		}
		return entries;
	}

	private static string EpisodeTitleFromFileName(string stem, string seriesTitle)
	{
		string input = stem.Replace('_', ' ').Trim();
		input = Regex.Replace(input, "\\s+", " ");
		input = Regex.Replace(input, "\\s+(PAL|NTSC|360p|480p|720p|1080p|UPSCALED|RE-DVDRIP|DVDRIP)$", string.Empty, RegexOptions.IgnoreCase).Trim();
		if (input.Length == 0)
		{
			return seriesTitle;
		}
		string text = Regex.Replace(input.ToLowerInvariant(), "[^a-z0-9]+", string.Empty);
		string text2 = Regex.Replace(seriesTitle.ToLowerInvariant(), "[^a-z0-9]+", string.Empty);
		if (text.StartsWith(text2, StringComparison.Ordinal) || text2.StartsWith(text, StringComparison.Ordinal))
		{
			return input;
		}
		return seriesTitle + " — " + input;
	}

	private void WriteFolderJpg(string outputDir)
	{
		try
		{
			Assembly executingAssembly = Assembly.GetExecutingAssembly();
			string text = executingAssembly.GetManifestResourceNames().FirstOrDefault((string n) => n.EndsWith("folder.jpg", StringComparison.OrdinalIgnoreCase));
			if (text == null)
			{
				_logger.LogWarning("[RetroTv] Embedded folder.jpg was not found in the plugin assembly; the library icon was not written.");
				return;
			}
			using Stream stream = executingAssembly.GetManifestResourceStream(text);
			using FileStream destination = File.Create(Path.Combine(outputDir, "folder.jpg"));
			stream.CopyTo(destination);
			_logger.LogInformation("[RetroTv] Wrote folder.jpg (Retro TV icon) to the library root.");
		}
		catch (Exception ex)
		{
			_logger.LogWarning(ex, "[RetroTv] folder.jpg write failed (the catalog itself is unaffected): {Message}", ex.Message);
		}
	}

	private static T ParseJson<T>(string json, string fieldName)
	{
		try
		{
			T val = JsonSerializer.Deserialize<T>(json, JsonOptions);
			if (val == null)
			{
				throw new InvalidOperationException(fieldName + " deserialized to null");
			}
			return val;
		}
		catch (JsonException ex)
		{
			throw new InvalidOperationException("Invalid JSON in config field " + fieldName + ": " + ex.Message, ex);
		}
	}

	internal static string Sanitize(string? name)
	{
		string input = Regex.Replace(name ?? string.Empty, "[<>:\"/\\\\|?*\\x00-\\x1f]", " ");
		input = Regex.Replace(input, "\\s+", " ").Trim().TrimEnd(new char[2] { '.', ' ' });
		if (input.Length > 100)
		{
			input = input.Substring(0, 100).Trim().TrimEnd(new char[2] { '.', ' ' });
		}
		if (input.Length != 0)
		{
			return input;
		}
		return "untitled";
	}

	internal static int ScoreMp4(InternetArchiveClient.IaFile file, string identifier)
	{
		string text = file.Name ?? string.Empty;
		if (!text.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
		{
			return -1;
		}
		int num = 0;
		if (text == identifier + ".mp4")
		{
			num += 3;
		}
		if (file.Source == "derivative")
		{
			num++;
		}
		if (text.EndsWith(".ia.mp4", StringComparison.OrdinalIgnoreCase))
		{
			return num + 1;
		}
		if (text.EndsWith("_512kb.mp4", StringComparison.OrdinalIgnoreCase))
		{
			return num;
		}
		if (text.EndsWith("_edit.mp4", StringComparison.OrdinalIgnoreCase))
		{
			return num + 1;
		}
		return num + 3;
	}

	internal static int? ParseRuntimeSeconds(InternetArchiveClient.IaMetadata meta, InternetArchiveClient.IaFile? chosenFile)
	{
		if (chosenFile != null && chosenFile.Length.HasValue && chosenFile.Length.Value > 0.0)
		{
			return (int)Math.Round(chosenFile.Length.Value);
		}
		JsonElement runtime = meta.Runtime;
		if (runtime.ValueKind == JsonValueKind.Number && runtime.TryGetDouble(out var value))
		{
			return (int)Math.Round(value);
		}
		string text = FirstString(runtime).Trim();
		if (text.Length == 0)
		{
			return null;
		}
		Match match = Regex.Match(text, "^(\\d+):(\\d{2}):(\\d{2})$");
		if (match.Success)
		{
			return int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) * 3600 + int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) * 60 + int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
		}
		match = Regex.Match(text, "^(\\d+):(\\d{2})$");
		if (match.Success)
		{
			return int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) * 60 + int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
		}
		match = Regex.Match(text, "^(\\d+)\\s*min", RegexOptions.IgnoreCase);
		if (match.Success)
		{
			return int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) * 60;
		}
		return null;
	}

	internal static int? ParseYear(JsonElement yearEl)
	{
		Match match = Regex.Match(FirstString(yearEl), "(\\d{4})");
		if (!match.Success)
		{
			return null;
		}
		return int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
	}

	internal static string StripHtml(string? s)
	{
		return Regex.Replace(Regex.Replace(s ?? string.Empty, "<[^>]+>", " "), "\\s+", " ").Trim();
	}

	internal static string FirstString(JsonElement el)
	{
		switch (el.ValueKind)
		{
		case JsonValueKind.String:
			return el.GetString() ?? string.Empty;
		case JsonValueKind.Number:
			return el.GetRawText();
		case JsonValueKind.Array:
			foreach (JsonElement item in el.EnumerateArray())
			{
				if (item.ValueKind == JsonValueKind.String)
				{
					return item.GetString() ?? string.Empty;
				}
				if (item.ValueKind == JsonValueKind.Number)
				{
					return item.GetRawText();
				}
			}
			return string.Empty;
		default:
			return string.Empty;
		}
	}

	internal static List<string> AsStringList(JsonElement el)
	{
		List<string> list = new List<string>();
		switch (el.ValueKind)
		{
		case JsonValueKind.String:
			list.Add(el.GetString() ?? string.Empty);
			break;
		case JsonValueKind.Array:
			foreach (JsonElement item in el.EnumerateArray())
			{
				if (item.ValueKind == JsonValueKind.String)
				{
					list.Add(item.GetString() ?? string.Empty);
				}
			}
			break;
		}
		return list;
	}

	internal static string EncodeUriComponentPath(string path)
	{
		string[] array = path.Split('/');
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = EncodeUriComponent(array[i]);
		}
		return string.Join("/", array);
	}

	internal static string EncodeUriComponent(string s)
	{
		StringBuilder stringBuilder = new StringBuilder();
		byte[] bytes = Encoding.UTF8.GetBytes(s);
		for (int i = 0; i < bytes.Length; i++)
		{
			byte b = bytes[i];
			char c = (char)b;
			if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-' || c == '_' || c == '.' || c == '!' || c == '~' || c == '*' || c == '\'' || c == '(' || c == ')')
			{
				stringBuilder.Append(c);
			}
			else
			{
				stringBuilder.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
			}
		}
		return stringBuilder.ToString();
	}
}
