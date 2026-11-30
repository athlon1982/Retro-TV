using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.RetroTv.Catalog;

public class TitleOverride
{
	[JsonPropertyName("title")]
	public string? Title { get; set; }

	[JsonPropertyName("year")]
	public int? Year { get; set; }
}
