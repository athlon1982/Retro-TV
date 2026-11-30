using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.RetroTv.Guide.Themes;

public class ThemeDefinition
{
	[JsonPropertyName("id")]
	public string Id { get; set; } = string.Empty;

	[JsonPropertyName("name")]
	public string Name { get; set; } = string.Empty;

	[JsonPropertyName("description")]
	public string Description { get; set; } = string.Empty;

	[JsonPropertyName("colors")]
	public ThemeColors Colors { get; set; } = new ThemeColors();

	[JsonPropertyName("fonts")]
	public ThemeFonts Fonts { get; set; } = new ThemeFonts();

	[JsonPropertyName("density")]
	public string Density { get; set; } = "comfortable";

	[JsonPropertyName("showPosters")]
	public bool ShowPosters { get; set; } = true;

	[JsonPropertyName("crtOverlay")]
	public CrtOverlay CrtOverlay { get; set; } = new CrtOverlay();

	[JsonPropertyName("channelColumnWidth")]
	public int ChannelColumnWidth { get; set; } = 220;
}
