using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.RetroTv.Catalog;

public class CatalogFiles
{
	[JsonPropertyName("strm")]
	public string Strm { get; set; } = string.Empty;

	[JsonPropertyName("nfo")]
	public string Nfo { get; set; } = string.Empty;

	[JsonPropertyName("poster")]
	public string? Poster { get; set; }
}
