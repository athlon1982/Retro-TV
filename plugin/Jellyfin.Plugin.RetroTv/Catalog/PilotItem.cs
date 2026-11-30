using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.RetroTv.Catalog;

public class PilotItem
{
	[JsonPropertyName("folder")]
	public string Folder { get; set; } = string.Empty;

	[JsonPropertyName("tier")]
	public string Tier { get; set; } = string.Empty;

	[JsonPropertyName("identifier")]
	public string Identifier { get; set; } = string.Empty;
}
