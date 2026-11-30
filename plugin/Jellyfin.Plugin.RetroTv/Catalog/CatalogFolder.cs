using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.RetroTv.Catalog;

public class CatalogFolder
{
	[JsonPropertyName("name")]
	public string Name { get; set; } = string.Empty;

	[JsonPropertyName("tier")]
	public string Tier { get; set; } = string.Empty;

	[JsonPropertyName("query")]
	public string Query { get; set; } = string.Empty;

	[JsonPropertyName("limit")]
	public int Limit { get; set; } = 100;

	[JsonPropertyName("multiFile")]
	public bool MultiFile { get; set; }
}
