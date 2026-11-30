using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.RetroTv.Guide;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.RetroTv.LiveTv;

[ApiController]
[Route("RetroTv/Live")]
[AllowAnonymous]
public class LiveTvController : ControllerBase
{
	public const int BatchSeconds = 7200;

	private static readonly string[] FontCandidates = new string[4] { "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf", "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf", "C:\\Windows\\Fonts\\arial.ttf", "C:\\Windows\\Fonts\\segoeui.ttf" };

	private readonly ILogger<LiveTvController> _logger;

	private readonly GuideService _guide;

	private readonly WeatherChannel _weather;

	private readonly string _workDir;

	private readonly object _nvencLock = new object();

	private bool? _nvencAvailable;

	private static readonly HttpClient PlutoHttp = new HttpClient
	{
		Timeout = TimeSpan.FromSeconds(15L)
	};

	private const string PlutoUserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Safari/537.36";

	public LiveTvController(ILogger<LiveTvController> logger, GuideService guide, WeatherChannel weather, IApplicationPaths applicationPaths)
	{
		_logger = logger;
		_guide = guide;
		_weather = weather;
		_workDir = Path.Combine(applicationPaths.ProgramDataPath, "RetroTv", "work");
	}

	[HttpGet("{slug}")]
	public async Task Live(string slug)
	{
		if (!ChannelsEnabled())
		{
			Response.StatusCode = 503;
			await Response.WriteAsync("Retro TV live channels are disabled. Enable them on the Retro TV plugin settings page.").ConfigureAwait(continueOnCapturedContext: false);
			return;
		}
		GuideService.GuideChannel guideChannel = _guide.GetActiveChannels().FirstOrDefault((GuideService.GuideChannel c) => string.Equals(c.Definition.Slug, slug, StringComparison.OrdinalIgnoreCase));
		if (guideChannel == null)
		{
			Response.StatusCode = 404;
			await Response.WriteAsync("Unknown channel: " + slug).ConfigureAwait(continueOnCapturedContext: false);
			return;
		}
		string text = ResolveFfmpegPath();
		if (text == null)
		{
			_logger.LogWarning("[RetroTv] No ffmpeg found (set FfmpegPath on the Retro TV plugin settings page, or put ffmpeg on the PATH); cannot stream channel {Slug}.", slug);
			Response.StatusCode = 503;
			await Response.WriteAsync("ffmpeg is not available on this server. Set FfmpegPath on the Retro TV plugin settings page.").ConfigureAwait(continueOnCapturedContext: false);
		}
		else if (guideChannel.Definition.Weather)
		{
			await StreamWeatherAsync(guideChannel, text).ConfigureAwait(continueOnCapturedContext: false);
		}
		else if (!string.IsNullOrEmpty(guideChannel.Definition.PlutoChannelId))
		{
			await StreamPlutoAsync(guideChannel, text).ConfigureAwait(continueOnCapturedContext: false);
		}
		else
		{
			await StreamChannelAsync(guideChannel, text).ConfigureAwait(continueOnCapturedContext: false);
		}
	}

	private async Task StreamPlutoAsync(GuideService.GuideChannel channel, string ffmpeg)
	{
		string hlsUrl = await ResolvePlutoHlsUrlAsync(channel.Definition.PlutoChannelId, HttpContext.RequestAborted).ConfigureAwait(continueOnCapturedContext: false);
		if (hlsUrl == null)
		{
			Response.StatusCode = 503;
			await Response.WriteAsync("Pluto TV did not return a stream for this channel. Try again in a minute.").ConfigureAwait(continueOnCapturedContext: false);
			return;
		}
		bool useNvenc = UseNvenc(ffmpeg);
		List<string> args = BuildLiveFfmpegArgs(hlsUrl, useNvenc);
		var (num, num2) = await RunFfmpegToResponseAsync(ffmpeg, args, null, channel.Definition.Slug, "Pluto live: " + channel.Definition.Name).ConfigureAwait(continueOnCapturedContext: false);
		if ((num == 0L && num2 != 0) & useNvenc)
		{
			_logger.LogWarning("[RetroTv] [{Slug}] NVENC encode failed at startup (exit {Code}); retrying with libx264.", channel.Definition.Slug, num2);
			args = BuildLiveFfmpegArgs(hlsUrl, nvenc: false);
			await RunFfmpegToResponseAsync(ffmpeg, args, null, channel.Definition.Slug, "Pluto live: " + channel.Definition.Name + " (libx264 fallback)").ConfigureAwait(continueOnCapturedContext: false);
		}
	}

	private async Task<string?> ResolvePlutoHlsUrlAsync(string plutoChannelId, CancellationToken cancellationToken)
	{
		string stringToEscape = Guid.NewGuid().ToString();
		string requestUri = "https://boot.pluto.tv/v4/start?appName=web&appVersion=1.0&deviceId=" + Uri.EscapeDataString(stringToEscape) + "&deviceType=web&deviceModel=web&deviceMake=chrome&deviceVersion=1.0&clientId=" + Uri.EscapeDataString(stringToEscape) + "&clientModelNumber=web";
		try
		{
			using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, requestUri);
			request.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Safari/537.36");
			using HttpResponseMessage response = await PlutoHttp.SendAsync(request, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
			if (!response.IsSuccessStatusCode)
			{
				_logger.LogWarning("[RetroTv] Pluto boot failed for channel {ChannelId}: HTTP {Status}.", plutoChannelId, (int)response.StatusCode);
				return null;
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false));
			JsonElement rootElement = jsonDocument.RootElement;
			if (!rootElement.TryGetProperty("servers", out var value) || !value.TryGetProperty("stitcher", out var value2) || !rootElement.TryGetProperty("stitcherParams", out var value3))
			{
				_logger.LogWarning("[RetroTv] Pluto boot response for channel {ChannelId} had no stitcher host/params.", plutoChannelId);
				return null;
			}
			string text = value2.GetString();
			string text2 = value3.GetString();
			if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(text2))
			{
				return null;
			}
			return text.TrimEnd('/') + "/v1/stitch/embed/hls/channel/" + Uri.EscapeDataString(plutoChannelId) + "/master.m3u8?" + text2;
		}
		catch (Exception ex) when (!(ex is OperationCanceledException))
		{
			_logger.LogWarning(ex, "[RetroTv] Pluto boot failed for channel {ChannelId}: {Message}", plutoChannelId, ex.Message);
			return null;
		}
	}

	private List<string> BuildLiveFfmpegArgs(string hlsUrl, bool nvenc)
	{
		List<string> list = new List<string>
		{
			"-hide_banner", "-loglevel", "info", "-protocol_whitelist", "file,http,https,tcp,tls,crypto,data,httpproxy", "-reconnect", "1", "-reconnect_streamed", "1", "-reconnect_delay_max",
			"5", "-re", "-user_agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Safari/537.36", "-i", hlsUrl, "-map", "0:v:0", "-map", "0:a:0?",
			"-vf", "scale=1280:720:force_original_aspect_ratio=decrease,pad=1280:720:(ow-iw)/2:(oh-ih)/2,fps=30,format=yuv420p"
		};
		if (nvenc)
		{
			list.Add("-c:v");
			list.Add("h264_nvenc");
			list.Add("-gpu");
			list.Add("0");
			list.Add("-preset");
			list.Add("p4");
			list.Add("-cq");
			list.Add("23");
		}
		else
		{
			list.Add("-c:v");
			list.Add("libx264");
			list.Add("-preset");
			list.Add("veryfast");
			list.Add("-crf");
			list.Add("23");
		}
		list.Add("-c:a");
		list.Add("aac");
		list.Add("-b:a");
		list.Add("128k");
		list.Add("-ac");
		list.Add("2");
		list.Add("-ar");
		list.Add("48000");
		list.Add("-g");
		list.Add("60");
		list.Add("-keyint_min");
		list.Add("60");
		list.Add("-sc_threshold");
		list.Add("0");
		list.Add("-f");
		list.Add("mpegts");
		list.Add("pipe:1");
		return list;
	}

	private async Task StreamChannelAsync(GuideService.GuideChannel channel, string ffmpeg)
	{
		List<ScheduleEngine.GuideItem> effectiveItems = _guide.GetEffectiveItems(channel).ToList();
		if (effectiveItems.Count == 0)
		{
			Response.StatusCode = 503;
			await Response.WriteAsync("Channel has no programmes to stream.").ConfigureAwait(continueOnCapturedContext: false);
			return;
		}
		DateTimeOffset utcNow = DateTimeOffset.UtcNow;
		ScheduleEngine.ScheduledProgramme current = ScheduleEngine.ProgramAt(effectiveItems, utcNow);
		List<(ScheduleEngine.GuideItem Item, double OffsetSec)> items = new List<(ScheduleEngine.GuideItem, double)>();
		double num = 0.0;
		int num2 = current.Index;
		DateTimeOffset start = current.Start;
		while (num < 7200.0)
		{
			ScheduleEngine.GuideItem guideItem = effectiveItems[num2 % effectiveItems.Count];
			double num3 = ((num2 == current.Index) ? current.Offset.TotalSeconds : 0.0);
			items.Add((guideItem, num3));
			num += (double)guideItem.EffectiveRuntimeSeconds - num3;
			start += TimeSpan.FromSeconds(guideItem.EffectiveRuntimeSeconds);
			num2++;
		}
		ScheduleEngine.GuideItem batchStart = items[0].Item;
		for (int attempt = 0; attempt < 5; attempt++)
		{
			bool? flag = await ProbeAudioAsync(items[0].Item.Mp4Url, ffmpeg).ConfigureAwait(continueOnCapturedContext: false);
			if (!flag.HasValue)
			{
				_logger.LogInformation("[RetroTv] [{Slug}] audio probe inconclusive for {Id} — proceeding.", channel.Definition.Slug, items[0].Item.Identifier);
				break;
			}
			if (flag.Value)
			{
				break;
			}
			_logger.LogInformation("[RetroTv] [{Slug}] first item {Id} has no audio — advancing batch start.", channel.Definition.Slug, items[0].Item.Identifier);
			items.RemoveAt(0);
			if (items.Count == 0)
			{
				int index = (current.Index + 1) % effectiveItems.Count;
				items.Add((effectiveItems[index], 0.0));
			}
			num = 0.0;
			foreach (var item2 in items)
			{
				ScheduleEngine.GuideItem item = item2.Item;
				num += (double)item.EffectiveRuntimeSeconds;
			}
			int num4;
			if (items.Count != 0)
			{
				num4 = effectiveItems.IndexOf(items[items.Count - 1].Item) + 1;
			}
			else
			{
				num4 = current.Index;
			}
			int num5 = num4 % effectiveItems.Count;
			while (num < 7200.0)
			{
				ScheduleEngine.GuideItem guideItem2 = effectiveItems[num5 % effectiveItems.Count];
				items.Add((guideItem2, 0.0));
				num += (double)guideItem2.EffectiveRuntimeSeconds;
				num5++;
			}
			if (attempt == 4)
			{
				_logger.LogWarning("[RetroTv] [{Slug}] audio probe gave up after 5 silent items — proceeding anyway.", channel.Definition.Slug);
			}
		}
		Directory.CreateDirectory(_workDir);
		string listFile = Path.Combine(_workDir, channel.Definition.Slug + "-batch-" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + ".txt");
		List<string> list = new List<string> { "ffconcat version 1.0" };
		for (int i = 0; i < items.Count; i++)
		{
			list.Add("file '" + (items[i].Item.Mp4Url ?? string.Empty).Replace("'", "'\\''", StringComparison.Ordinal) + "'");
			if (i == 0 && items[i].OffsetSec > 0.0)
			{
				list.Add("inpoint " + items[i].OffsetSec.ToString("F3", CultureInfo.InvariantCulture));
			}
		}
		await System.IO.File.WriteAllTextAsync(listFile, string.Join("\n", list) + "\n", HttpContext.RequestAborted).ConfigureAwait(continueOnCapturedContext: false);
		bool useNvenc = UseNvenc(ffmpeg);
		List<string> args = BuildFfmpegArgs(listFile, useNvenc);
		var (num6, num7) = await RunFfmpegToResponseAsync(ffmpeg, args, listFile, channel.Definition.Slug, "batch of " + items.Count + " programmes from " + batchStart.Identifier).ConfigureAwait(continueOnCapturedContext: false);
		if ((num6 == 0L && num7 != 0) & useNvenc)
		{
			_logger.LogWarning("[RetroTv] [{Slug}] NVENC encode failed at startup (exit {Code}); retrying this batch with libx264.", channel.Definition.Slug, num7);
			args = BuildFfmpegArgs(listFile, nvenc: false);
			await RunFfmpegToResponseAsync(ffmpeg, args, listFile, channel.Definition.Slug, "batch of " + items.Count + " programmes from " + batchStart.Identifier + " (libx264 fallback)").ConfigureAwait(continueOnCapturedContext: false);
		}
	}

	private async Task StreamWeatherAsync(GuideService.GuideChannel channel, string ffmpeg)
	{
		string font = ResolveFontPath();
		if (font == null)
		{
			_logger.LogWarning("[RetroTv] No font found for the weather slate (set WeatherFontPath, or install DejaVu Sans / Arial); the weather channel cannot stream.");
			Response.StatusCode = 503;
			await Response.WriteAsync("No font is available for the weather slate. Set WeatherFontPath on the Retro TV plugin settings page.").ConfigureAwait(continueOnCapturedContext: false);
			return;
		}
		await _weather.RefreshAsync(HttpContext.RequestAborted).ConfigureAwait(continueOnCapturedContext: false);
		DateTimeOffset utcNow = DateTimeOffset.UtcNow;
		List<ScheduleEngine.ScheduledProgramme> schedule = _weather.GetSchedule(utcNow, 1.0);
		if (schedule.Count == 0)
		{
			Response.StatusCode = 503;
			await Response.WriteAsync("Weather schedule is unavailable.").ConfigureAwait(continueOnCapturedContext: false);
			return;
		}
		ScheduleEngine.ScheduledProgramme scheduledProgramme = schedule[0];
		double num = Math.Clamp((scheduledProgramme.Stop - utcNow).TotalSeconds, 30.0, 300.0);
		List<string> lines = _weather.BuildSlateLines(scheduledProgramme.Item.Identifier);
		(string Bg, string Fg, string Accent) tuple = ThemeColors();
		string item = tuple.Bg;
		string item2 = tuple.Fg;
		string item3 = tuple.Accent;
		string item4 = BuildDrawtextFilters(font, lines, item2, item3);
		List<string> args = new List<string>
		{
			"-hide_banner",
			"-loglevel",
			"info",
			"-re",
			"-f",
			"lavfi",
			"-i",
			"color=c=" + item + ":s=640x480:r=30",
			"-f",
			"lavfi",
			"-i",
			"anullsrc=channel_layout=stereo:sample_rate=48000",
			"-vf",
			item4,
			"-t",
			((int)Math.Ceiling(num)).ToString(CultureInfo.InvariantCulture),
			"-c:v",
			"libx264",
			"-preset",
			"veryfast",
			"-crf",
			"23",
			"-c:a",
			"aac",
			"-b:a",
			"128k",
			"-ac",
			"2",
			"-ar",
			"48000",
			"-g",
			"60",
			"-keyint_min",
			"60",
			"-sc_threshold",
			"0",
			"-f",
			"mpegts",
			"pipe:1"
		};
		await RunFfmpegToResponseAsync(ffmpeg, args, null, channel.Definition.Slug, "weather slate: " + scheduledProgramme.Item.Title + " (" + (int)num + "s)").ConfigureAwait(continueOnCapturedContext: false);
	}

	private async Task<(long BytesWritten, int ExitCode)> RunFfmpegToResponseAsync(string ffmpeg, List<string> args, string? listFile, string slug, string what)
	{
		ProcessStartInfo processStartInfo = new ProcessStartInfo
		{
			FileName = ffmpeg,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
			CreateNoWindow = true
		};
		foreach (string arg in args)
		{
			processStartInfo.ArgumentList.Add(arg);
		}
		Process proc = null;
		StringBuilder stderr = new StringBuilder();
		long bytesWritten = 0L;
		int exitCode = -1;
		try
		{
			proc = Process.Start(processStartInfo);
			if (proc == null)
			{
				Response.StatusCode = 500;
				await Response.WriteAsync("ffmpeg failed to start.").ConfigureAwait(continueOnCapturedContext: false);
				return (BytesWritten: 0L, ExitCode: -1);
			}
			Task.Run(async () =>
			{
				try
				{
					string value = await proc.StandardError.ReadToEndAsync().ConfigureAwait(continueOnCapturedContext: false);
					stderr.Append(value);
				}
				catch
				{
				}
			});
			_logger.LogInformation("[RetroTv] [{Slug}] streaming {What}.", slug, what);
			Response.ContentType = "video/MP2T";
			Response.Headers.CacheControl = "no-cache";
			CancellationToken token = HttpContext.RequestAborted;
			try
			{
				byte[] buffer = new byte[65536];
				while (true)
				{
					int num;
					int read = (num = await proc.StandardOutput.BaseStream.ReadAsync(buffer, token).ConfigureAwait(continueOnCapturedContext: false));
					if (num <= 0)
					{
						break;
					}
					await Response.Body.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(continueOnCapturedContext: false);
					bytesWritten += read;
				}
			}
			catch (OperationCanceledException)
			{
			}
			try
			{
				if (!proc.HasExited)
				{
					proc.Kill(entireProcessTree: true);
				}
			}
			catch
			{
			}
			try
			{
				await proc.WaitForExitAsync(token).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (OperationCanceledException)
			{
			}
			exitCode = (proc.HasExited ? proc.ExitCode : (-1));
			if (exitCode != 0 && exitCode != -1)
			{
				string text;
				if (stderr.Length <= 2000)
				{
					text = stderr.ToString();
				}
				else
				{
					string text2 = stderr.ToString();
					text = text2.Substring(text2.Length - 2000);
				}
				string text3 = text;
				_logger.LogWarning("[RetroTv] [{Slug}] ffmpeg exited {Code} while streaming {What}. stderr tail: {Tail}", slug, exitCode, what, text3);
			}
		}
		catch (Exception ex3) when (!(ex3 is OperationCanceledException))
		{
			_logger.LogError(ex3, "[RetroTv] [{Slug}] stream failed for {What}: {Message}", slug, what, ex3.Message);
			if (!Response.HasStarted)
			{
				Response.StatusCode = 500;
				await Response.WriteAsync("Stream failed: " + ex3.Message).ConfigureAwait(continueOnCapturedContext: false);
			}
		}
		finally
		{
			try
			{
				if (proc != null && !proc.HasExited)
				{
					proc.Kill(entireProcessTree: true);
				}
			}
			catch
			{
			}
			proc?.Dispose();
			if (listFile != null)
			{
				try
				{
					System.IO.File.Delete(listFile);
				}
				catch
				{
				}
			}
		}
		return (BytesWritten: bytesWritten, ExitCode: exitCode);
	}

	private List<string> BuildFfmpegArgs(string listFile, bool nvenc)
	{
		List<string> list = new List<string> { "-hide_banner", "-loglevel", "info", "-protocol_whitelist", "file,http,https,tcp,tls,crypto,data,httpproxy", "-re" };
		list.Add("-f");
		list.Add("concat");
		list.Add("-safe");
		list.Add("0");
		list.Add("-i");
		list.Add(listFile);
		list.Add("-map");
		list.Add("0:v:0");
		list.Add("-map");
		list.Add("0:a:0?");
		list.Add("-vf");
		list.Add("scale=1280:720:force_original_aspect_ratio=decrease,pad=1280:720:(ow-iw)/2:(oh-ih)/2,fps=30,format=yuv420p");
		if (nvenc)
		{
			list.Add("-c:v");
			list.Add("h264_nvenc");
			list.Add("-gpu");
			list.Add("0");
			list.Add("-preset");
			list.Add("p4");
			list.Add("-cq");
			list.Add("23");
		}
		else
		{
			list.Add("-c:v");
			list.Add("libx264");
			list.Add("-preset");
			list.Add("veryfast");
			list.Add("-crf");
			list.Add("23");
		}
		list.Add("-c:a");
		list.Add("aac");
		list.Add("-b:a");
		list.Add("128k");
		list.Add("-ac");
		list.Add("2");
		list.Add("-ar");
		list.Add("48000");
		list.Add("-g");
		list.Add("60");
		list.Add("-keyint_min");
		list.Add("60");
		list.Add("-sc_threshold");
		list.Add("0");
		list.Add("-f");
		list.Add("mpegts");
		list.Add("pipe:1");
		return list;
	}

	private static string BuildDrawtextFilters(string font, List<string> lines, string textColor, string accentColor)
	{
		List<string> list = new List<string>();
		for (int i = 0; i < lines.Count; i++)
		{
			string text = ((i == 0) ? accentColor : textColor);
			int num = ((i == 0) ? 30 : 26);
			int num2 = 36 + i * 42;
			list.Add("drawtext=fontfile='" + font.Replace("'", "'\\''", StringComparison.Ordinal) + "':text='" + EscapeDrawtext(lines[i]) + "':fontcolor=" + text + ":fontsize=" + num.ToString(CultureInfo.InvariantCulture) + ":x=32:y=" + num2.ToString(CultureInfo.InvariantCulture));
		}
		return string.Join(",", list);
	}

	private static string EscapeDrawtext(string s)
	{
		return s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "'\\''", StringComparison.Ordinal).Replace(":", "\\:", StringComparison.Ordinal)
			.Replace("%", "\\%", StringComparison.Ordinal);
	}

	private (string Bg, string Fg, string Accent) ThemeColors()
	{
		string text = ((BasePlugin<PluginConfiguration>)(object)Plugin.Instance)?.Configuration.ActiveGuideTheme ?? "woodgrain-78";
		if (!(text == "neon-nights"))
		{
			if (text == "vhs-blue-screen")
			{
				return (Bg: "0x0000a8", Fg: "0xffffff", Accent: "0xffff00");
			}
			return (Bg: "0x2b1d12", Fg: "0xf3e6c8", Accent: "0xe8a33d");
		}
		return (Bg: "0x0a0a1e", Fg: "0xe8f6ff", Accent: "0xff2fb3");
	}

	private bool UseNvenc(string ffmpeg)
	{
		lock (_nvencLock)
		{
			if (_nvencAvailable.HasValue)
			{
				return _nvencAvailable.Value;
			}
		}
		bool flag = false;
		try
		{
			using Process process = Process.Start(new ProcessStartInfo
			{
				FileName = ffmpeg,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				UseShellExecute = false,
				CreateNoWindow = true,
				ArgumentList = 
				{
					"-hide_banner", "-loglevel", "error", "-f", "lavfi", "-i", "nullsrc=s=64x64:d=0.1", "-c:v", "h264_nvenc", "-f",
					"null", "-"
				}
			});
			if (process != null)
			{
				if (!process.WaitForExit(15000) && !process.HasExited)
				{
					process.Kill(entireProcessTree: true);
				}
				else
				{
					flag = process.ExitCode == 0;
				}
			}
		}
		catch (Exception ex)
		{
			_logger.LogWarning(ex, "[RetroTv] NVENC probe failed; using the software encoder: {Message}", ex.Message);
		}
		lock (_nvencLock)
		{
			_nvencAvailable = flag;
		}
		_logger.LogInformation("[RetroTv] Encoder: {Encoder} (NVENC {Available}).", flag ? "h264_nvenc" : "libx264", flag ? "available" : "not available");
		return flag;
	}

	private async Task<bool?> ProbeAudioAsync(string? url, string ffmpeg)
	{
		if (string.IsNullOrWhiteSpace(url))
		{
			return null;
		}
		string text = ResolveFfprobePath(ffmpeg);
		if (text == null)
		{
			return null;
		}
		Process proc = null;
		try
		{
			ProcessStartInfo processStartInfo = new ProcessStartInfo
			{
				FileName = text,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				UseShellExecute = false,
				CreateNoWindow = true
			};
			processStartInfo.ArgumentList.Add("-v");
			processStartInfo.ArgumentList.Add("error");
			processStartInfo.ArgumentList.Add("-select_streams");
			processStartInfo.ArgumentList.Add("a:0");
			processStartInfo.ArgumentList.Add("-show_entries");
			processStartInfo.ArgumentList.Add("stream=codec_type");
			processStartInfo.ArgumentList.Add("-of");
			processStartInfo.ArgumentList.Add("csv=p=0");
			processStartInfo.ArgumentList.Add(url);
			proc = Process.Start(processStartInfo);
			if (proc == null)
			{
				return null;
			}
			using CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromSeconds(15L));
			string stdout = await proc.StandardOutput.ReadToEndAsync(cts.Token).ConfigureAwait(continueOnCapturedContext: false);
			await proc.WaitForExitAsync(cts.Token).ConfigureAwait(continueOnCapturedContext: false);
			return stdout.Contains("audio", StringComparison.Ordinal);
		}
		catch (OperationCanceledException)
		{
			try
			{
				if (!proc.HasExited)
				{
					proc.Kill(entireProcessTree: true);
				}
			}
			catch
			{
			}
			_logger.LogInformation("[RetroTv] Audio probe timed out for {Url} (proceeding).", url);
			return null;
		}
		catch (Exception ex2)
		{
			_logger.LogInformation("[RetroTv] Audio probe failed for {Url} (proceeding): {Message}", url, ex2.Message);
			return null;
		}
		finally
		{
			proc?.Dispose();
		}
	}

	private string? ResolveFfmpegPath()
	{
		string text = ((BasePlugin<PluginConfiguration>)(object)Plugin.Instance)?.Configuration.FfmpegPath;
		if (!string.IsNullOrWhiteSpace(text))
		{
			return text.Trim();
		}
		return "ffmpeg";
	}

	private static string? ResolveFfprobePath(string ffmpeg)
	{
		try
		{
			string directoryName = Path.GetDirectoryName(ffmpeg);
			if (!string.IsNullOrEmpty(directoryName))
			{
				string text = Path.Combine(directoryName, OperatingSystem.IsWindows() ? "ffprobe.exe" : "ffprobe");
				if (System.IO.File.Exists(text))
				{
					return text;
				}
			}
		}
		catch
		{
		}
		return "ffprobe";
	}

	private string? ResolveFontPath()
	{
		string text = ((BasePlugin<PluginConfiguration>)(object)Plugin.Instance)?.Configuration.WeatherFontPath;
		if (!string.IsNullOrWhiteSpace(text) && System.IO.File.Exists(text.Trim()))
		{
			return text.Trim();
		}
		string[] fontCandidates = FontCandidates;
		foreach (string text2 in fontCandidates)
		{
			if (System.IO.File.Exists(text2))
			{
				return text2;
			}
		}
		return null;
	}

	private bool ChannelsEnabled()
	{
		return ((BasePlugin<PluginConfiguration>)(object)Plugin.Instance)?.Configuration.ChannelsEnabled ?? false;
	}
}
