using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.RetroTv.Guide.Themes;

public class ThemeColors
{
	[JsonPropertyName("background")]
	public string Background { get; set; } = "#000000";

	[JsonPropertyName("panel")]
	public string Panel { get; set; } = "#111111";

	[JsonPropertyName("text")]
	public string Text { get; set; } = "#ffffff";

	[JsonPropertyName("mutedText")]
	public string MutedText { get; set; } = "#aaaaaa";

	[JsonPropertyName("accent")]
	public string Accent { get; set; } = "#e8a33d";

	[JsonPropertyName("header")]
	public string Header { get; set; } = "#000000";

	[JsonPropertyName("gridLine")]
	public string GridLine { get; set; } = "#333333";

	[JsonPropertyName("nowLine")]
	public string NowLine { get; set; } = "#ff5a3c";

	[JsonPropertyName("programBlock")]
	public string ProgramBlock { get; set; } = "#222222";

	[JsonPropertyName("programBlockHover")]
	public string ProgramBlockHover { get; set; } = "#333333";

	[JsonPropertyName("liveBadge")]
	public string LiveBadge { get; set; } = "#c0392b";
}
