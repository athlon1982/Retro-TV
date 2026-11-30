using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.RetroTv.Guide.Channels;

public class ChannelDefinition
{
	[JsonPropertyName("number")]
	public int Number { get; set; }

	[JsonPropertyName("name")]
	public string Name { get; set; } = string.Empty;

	[JsonPropertyName("slug")]
	public string Slug { get; set; } = string.Empty;

	[JsonPropertyName("group")]
	public string Group { get; set; } = string.Empty;

	[JsonPropertyName("folder")]
	public string? Folder { get; set; }

	[JsonPropertyName("tier")]
	public string Tier { get; set; } = "pd";

	[JsonPropertyName("titleKeywords")]
	public List<string>? TitleKeywords { get; set; }

	[JsonPropertyName("genreKeywords")]
	public List<string>? GenreKeywords { get; set; }

	[JsonPropertyName("year")]
	public int? Year { get; set; }

	[JsonPropertyName("oldestFirst")]
	public bool OldestFirst { get; set; }

	[JsonPropertyName("plutoChannelId")]
	public string? PlutoChannelId { get; set; }

	[JsonPropertyName("weather")]
	public bool Weather { get; set; }

	[JsonPropertyName("enabled")]
	public bool Enabled { get; set; } = true;

	[JsonPropertyName("notes")]
	public string? Notes { get; set; }

	public string ChannelId => "retrotv-" + Slug;

	public bool Matches(string folder, string title, string description, int? year)
	{
		if (!Enabled || Weather)
		{
			return false;
		}
		if (!string.IsNullOrEmpty(PlutoChannelId))
		{
			return false;
		}
		if (!string.Equals(folder, Folder, StringComparison.Ordinal))
		{
			return false;
		}
		List<string> titleKeywords = TitleKeywords;
		if (titleKeywords != null && titleKeywords.Count > 0 && !TitleKeywords.Any((string k) => title.Contains(k, StringComparison.OrdinalIgnoreCase)))
		{
			return false;
		}
		titleKeywords = GenreKeywords;
		if (titleKeywords != null && titleKeywords.Count > 0)
		{
			string haystack = title + " " + description;
			if (!GenreKeywords.Any((string k) => haystack.Contains(k, StringComparison.OrdinalIgnoreCase)))
			{
				return false;
			}
		}
		if (Year.HasValue && year != Year.Value)
		{
			return false;
		}
		return true;
	}
}
