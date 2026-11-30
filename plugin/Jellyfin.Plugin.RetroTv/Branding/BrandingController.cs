using System;
using System.IO;
using System.Reflection;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Branding;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.RetroTv.Branding;

[ApiController]
[Route("RetroTv/Branding")]
[Authorize(Policy = "RequiresElevation")]
public class BrandingController : ControllerBase
{
	private const string StartMarker = "/* Retro TV theme:";

	private const string EndMarker = "/* end Retro TV theme */";

	private readonly ILogger<BrandingController> _logger;

	private readonly IConfigurationManager _configManager;

	public BrandingController(ILogger<BrandingController> logger, IConfigurationManager configManager)
	{
		_logger = logger;
		_configManager = configManager;
	}

	[HttpPost("ApplyTheme")]
	public ActionResult<object> ApplyTheme([FromQuery] string? theme = null)
	{
		//IL_006a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0070: Expected Obj, but got Unknown
		string text = (theme ?? ((BasePlugin<PluginConfiguration>)(object)Plugin.Instance)?.Configuration.ActiveGuideTheme ?? "woodgrain-78").Trim().ToLowerInvariant();
		string text2 = LoadBrandingCss(text);
		if (text2 == null)
		{
			return NotFound(new
			{
				error = "No branding CSS for theme '" + text + "'."
			});
		}
		BrandingOptions val = (BrandingOptions)_configManager.GetConfiguration("branding");
		string text3 = val.CustomCss ?? string.Empty;
		string text4 = StripRetroTvBlock(text3);
		bool flag = text4.Length != text3.Length;
		bool flag2 = text4.Trim().Length > 0;
		string text5 = $"{"/* Retro TV theme:"} {text} — applied by the Retro TV plugin. Delete this block to remove the theme. */\n{text2}\n{"/* end Retro TV theme */"}";
		val.CustomCss = (flag2 ? (text4.TrimEnd() + "\n\n") : string.Empty) + text5 + "\n";
		_configManager.SaveConfiguration("branding", (object)val);
		_logger.LogInformation("[RetroTv] Applied branding theme {Theme} (replaced previous: {Replaced}, preserved other CSS: {Preserved}).", text, flag, flag2);
		return Ok(new
		{
			applied = true,
			theme = text,
			customCssLength = val.CustomCss.Length,
			replacedPrevious = flag,
			preservedExistingCss = flag2
		});
	}

	[HttpGet("Status")]
	public ActionResult<object> Status()
	{
		//IL_0010: Unknown result type (might be due to invalid IL or missing references)
		string text = ((BrandingOptions)_configManager.GetConfiguration("branding")).CustomCss ?? string.Empty;
		string text2 = ExtractThemeId(text);
		return Ok(new
		{
			hasRetroTvTheme = (text2 != null),
			theme = (text2 ?? string.Empty),
			customCssLength = text.Length
		});
	}

	private static string? LoadBrandingCss(string themeId)
	{
		Assembly executingAssembly = Assembly.GetExecutingAssembly();
		string name = "Jellyfin.Plugin.RetroTv.Guide.Themes.Branding.retro-tv-livetv-" + themeId + ".css";
		using Stream stream = executingAssembly.GetManifestResourceStream(name);
		if (stream == null)
		{
			return null;
		}
		using StreamReader streamReader = new StreamReader(stream);
		return streamReader.ReadToEnd();
	}

	private static string StripRetroTvBlock(string css)
	{
		int num = css.IndexOf("/* Retro TV theme:", StringComparison.Ordinal);
		if (num < 0)
		{
			return css;
		}
		int num2 = css.IndexOf("/* end Retro TV theme */", num, StringComparison.Ordinal);
		if (num2 < 0)
		{
			return css;
		}
		return css.Remove(num, num2 + "/* end Retro TV theme */".Length - num);
	}

	private static string? ExtractThemeId(string css)
	{
		int num = css.IndexOf("/* Retro TV theme:", StringComparison.Ordinal);
		if (num < 0)
		{
			return null;
		}
		string text = css.Substring(num + "/* Retro TV theme:".Length).TrimStart();
		int num2 = text.IndexOfAny(new char[4] { ' ', '\n', '\r', '\t' });
		if (num2 <= 0)
		{
			return null;
		}
		return text.Substring(0, num2).Trim();
	}
}
