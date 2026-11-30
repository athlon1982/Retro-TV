using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.RetroTv.Catalog;

public class CatalogEntry
{
	[JsonPropertyName("identifier")]
	public string Identifier { get; set; } = string.Empty;

	[JsonPropertyName("title")]
	public string Title { get; set; } = string.Empty;

	[JsonPropertyName("year")]
	public int? Year { get; set; }

	[JsonPropertyName("runtime_seconds")]
	public int? RuntimeSeconds { get; set; }

	[JsonPropertyName("licenseurl")]
	public string LicenseUrl { get; set; } = string.Empty;

	[JsonPropertyName("tier")]
	public string Tier { get; set; } = string.Empty;

	[JsonPropertyName("collection")]
	public List<string> Collection { get; set; } = new List<string>();

	[JsonPropertyName("folder")]
	public string Folder { get; set; } = string.Empty;

	[JsonPropertyName("mp4_url")]
	public string Mp4Url { get; set; } = string.Empty;

	[JsonPropertyName("mp4_512kb_url")]
	public string? Mp4512kbUrl { get; set; }

	[JsonPropertyName("poster_url")]
	public string? PosterUrl { get; set; }

	[JsonPropertyName("description")]
	public string Description { get; set; } = string.Empty;

	[JsonPropertyName("files")]
	public CatalogFiles Files { get; set; } = new CatalogFiles();
}
