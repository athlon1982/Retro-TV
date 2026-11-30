using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.RetroTv.Guide.Themes;

public class ThemeFonts
{
	[JsonPropertyName("display")]
	public string Display { get; set; } = "Georgia, 'Times New Roman', serif";

	[JsonPropertyName("body")]
	public string Body { get; set; } = "Georgia, serif";

	[JsonPropertyName("mono")]
	public string Mono { get; set; } = "'Courier New', monospace";
}
