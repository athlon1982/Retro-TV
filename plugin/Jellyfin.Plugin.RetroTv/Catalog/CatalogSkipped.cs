using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.RetroTv.Catalog;

public class CatalogSkipped
{
	[JsonPropertyName("identifier")]
	public string Identifier { get; set; } = string.Empty;

	[JsonPropertyName("folder")]
	public string Folder { get; set; } = string.Empty;

	[JsonPropertyName("reason")]
	public string Reason { get; set; } = string.Empty;
}
