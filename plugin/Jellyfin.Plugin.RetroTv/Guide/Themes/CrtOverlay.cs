using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.RetroTv.Guide.Themes;

public class CrtOverlay
{
	[JsonPropertyName("enabled")]
	public bool Enabled { get; set; }

	[JsonPropertyName("scanlines")]
	public double Scanlines { get; set; }

	[JsonPropertyName("vignette")]
	public double Vignette { get; set; }

	[JsonPropertyName("trackingNoise")]
	public double TrackingNoise { get; set; }
}
