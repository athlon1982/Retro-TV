using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.RetroTv.Guide.Channels;

public static class ChannelLineup
{
	private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
	{
		PropertyNameCaseInsensitive = true
	};

	public static IReadOnlyList<ChannelDefinition> Load(ILogger? logger = null)
	{
		Assembly executingAssembly = Assembly.GetExecutingAssembly();
		string text = executingAssembly.GetManifestResourceNames().FirstOrDefault((string n) => n.EndsWith("lineup.json", StringComparison.OrdinalIgnoreCase));
		if (text == null)
		{
			logger?.LogError("[RetroTv] Embedded lineup.json was not found in the plugin assembly; the guide will have no channels.");
			return Array.Empty<ChannelDefinition>();
		}
		try
		{
			using Stream stream = executingAssembly.GetManifestResourceStream(text);
			using StreamReader streamReader = new StreamReader(stream);
			return (JsonSerializer.Deserialize<List<ChannelDefinition>>(streamReader.ReadToEnd(), JsonOptions) ?? new List<ChannelDefinition>()).OrderBy((ChannelDefinition d) => d.Number).ToList();
		}
		catch (Exception ex)
		{
			logger?.LogError(ex, "[RetroTv] Embedded lineup.json failed to parse: {Message}", ex.Message);
			return Array.Empty<ChannelDefinition>();
		}
	}
}
