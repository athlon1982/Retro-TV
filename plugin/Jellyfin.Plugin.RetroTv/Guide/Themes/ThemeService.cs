using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using MediaBrowser.Common.Configuration;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.RetroTv.Guide.Themes;

public class ThemeService
{
	private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
	{
		PropertyNameCaseInsensitive = true
	};

	private readonly ILogger<ThemeService> _logger;

	private readonly string _userThemesDir;

	private readonly Dictionary<string, ThemeDefinition> _themes = new Dictionary<string, ThemeDefinition>(StringComparer.OrdinalIgnoreCase);

	public const string DefaultThemeId = "woodgrain-78";

	public ThemeService(IApplicationPaths applicationPaths, ILogger<ThemeService> logger)
	{
		_logger = logger;
		_userThemesDir = Path.Combine(applicationPaths.ProgramDataPath, "RetroTv", "Themes");
		LoadThemes();
	}

	public IReadOnlyList<ThemeDefinition> GetAllThemes()
	{
		lock (_themes)
		{
			return _themes.Values.OrderBy((ThemeDefinition t) => t.Name, StringComparer.Ordinal).ToList();
		}
	}

	public ThemeDefinition? GetTheme(string id)
	{
		lock (_themes)
		{
			if (_themes.TryGetValue(id, out ThemeDefinition value))
			{
				return value;
			}
			return null;
		}
	}

	private void LoadThemes()
	{
		Assembly executingAssembly = Assembly.GetExecutingAssembly();
		string[] manifestResourceNames = executingAssembly.GetManifestResourceNames();
		foreach (string text in manifestResourceNames)
		{
			if (!text.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || !text.Contains("Themes", StringComparison.Ordinal))
			{
				continue;
			}
			try
			{
				using Stream stream = executingAssembly.GetManifestResourceStream(text);
				if (stream != null)
				{
					using StreamReader streamReader = new StreamReader(stream);
					AddTheme(JsonSerializer.Deserialize<ThemeDefinition>(streamReader.ReadToEnd(), JsonOptions), "built-in " + text);
				}
			}
			catch (Exception ex)
			{
				_logger.LogWarning(ex, "[RetroTv] Built-in theme resource {Resource} failed to load: {Message}", text, ex.Message);
			}
		}
		try
		{
			Directory.CreateDirectory(_userThemesDir);
			manifestResourceNames = Directory.GetFiles(_userThemesDir, "*.json");
			foreach (string text2 in manifestResourceNames)
			{
				try
				{
					string json = File.ReadAllText(text2);
					AddTheme(JsonSerializer.Deserialize<ThemeDefinition>(json, JsonOptions), "user theme " + Path.GetFileName(text2));
				}
				catch (Exception ex2)
				{
					_logger.LogWarning(ex2, "[RetroTv] User theme file {File} is invalid and was ignored: {Message}", text2, ex2.Message);
				}
			}
		}
		catch (Exception ex3)
		{
			_logger.LogWarning(ex3, "[RetroTv] Could not read the user themes folder {Dir}: {Message}", _userThemesDir, ex3.Message);
		}
		if (!_themes.ContainsKey("woodgrain-78"))
		{
			_logger.LogError("[RetroTv] Default guide theme '{Id}' is missing from the embedded resources; the guide will have no theme to fall back to.", "woodgrain-78");
		}
	}

	private void AddTheme(ThemeDefinition? theme, string source)
	{
		if (theme == null || string.IsNullOrWhiteSpace(theme.Id) || string.IsNullOrWhiteSpace(theme.Name) || theme.Colors == null)
		{
			_logger.LogWarning("[RetroTv] Theme from {Source} is missing id, name, or colors and was ignored.", source);
			return;
		}
		lock (_themes)
		{
			_themes[theme.Id] = theme;
		}
	}
}
