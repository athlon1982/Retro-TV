using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.RetroTv.Catalog;

public class InternetArchiveClient
{
	public class IaSearchResponse
	{
		[JsonPropertyName("response")]
		public IaSearchResponseBody? Response { get; set; }
	}

	public class IaSearchResponseBody
	{
		[JsonPropertyName("numFound")]
		public int NumFound { get; set; }

		[JsonPropertyName("docs")]
		public List<IaSearchDoc> Docs { get; set; } = new List<IaSearchDoc>();
	}

	public class IaSearchDoc
	{
		[JsonPropertyName("identifier")]
		public string Identifier { get; set; } = string.Empty;

		[JsonPropertyName("title")]
		public JsonElement Title { get; set; }
	}

	public class IaMetadataResponse
	{
		[JsonPropertyName("metadata")]
		public IaMetadata? Metadata { get; set; }

		[JsonPropertyName("files")]
		public List<IaFile> Files { get; set; } = new List<IaFile>();
	}

	public class IaMetadata
	{
		[JsonPropertyName("identifier")]
		public string? Identifier { get; set; }

		[JsonPropertyName("title")]
		public JsonElement Title { get; set; }

		[JsonPropertyName("year")]
		public JsonElement Year { get; set; }

		[JsonPropertyName("runtime")]
		public JsonElement Runtime { get; set; }

		[JsonPropertyName("description")]
		public JsonElement Description { get; set; }

		[JsonPropertyName("licenseurl")]
		public JsonElement LicenseUrl { get; set; }

		[JsonPropertyName("collection")]
		public JsonElement Collection { get; set; }
	}

	public class IaFile
	{
		[JsonPropertyName("name")]
		public string Name { get; set; } = string.Empty;

		[JsonPropertyName("format")]
		public string? Format { get; set; }

		[JsonPropertyName("source")]
		public string? Source { get; set; }

		[JsonPropertyName("length")]
		[JsonConverter(typeof(LenientNullableDoubleConverter))]
		public double? Length { get; set; }
	}

	public sealed class LenientNullableDoubleConverter : JsonConverter<double?>
	{
		public override double? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
		{
			double result;
			return reader.TokenType switch
			{
				JsonTokenType.Number => reader.GetDouble(), 
				JsonTokenType.String => double.TryParse(reader.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out result) ? new double?(result) : ((double?)null), 
				JsonTokenType.Null => null, 
				_ => null, 
			};
		}

		public override void Write(Utf8JsonWriter writer, double? value, JsonSerializerOptions options)
		{
			if (value.HasValue)
			{
				writer.WriteNumberValue(value.Value);
			}
			else
			{
				writer.WriteNullValue();
			}
		}
	}

	public const string BaseUrl = "https://archive.org";

	private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
	{
		PropertyNameCaseInsensitive = true
	};

	private readonly HttpClient _http;

	private readonly ILogger<InternetArchiveClient> _logger;

	private readonly SemaphoreSlim _throttleLock = new SemaphoreSlim(1, 1);

	private DateTimeOffset _lastRequestAt = DateTimeOffset.MinValue;

	private const int MaxSafeQueryLength = 1800;

	public double RequestsPerSecond { get; set; } = 1.0;

	public string UserAgent { get; set; } = "RetroTV/0.1 (personal Jellyfin project)";

	public InternetArchiveClient(HttpClient http, ILogger<InternetArchiveClient> logger)
	{
		_http = http;
		_logger = logger;
	}

	private async Task ThrottleAsync(CancellationToken cancellationToken)
	{
		TimeSpan minGap = TimeSpan.FromMilliseconds(Math.Ceiling(1000.0 / Math.Max(0.1, RequestsPerSecond)));
		await _throttleLock.WaitAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			TimeSpan timeSpan = minGap - (DateTimeOffset.UtcNow - _lastRequestAt);
			if (timeSpan > TimeSpan.Zero)
			{
				await Task.Delay(timeSpan, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
			}
			_lastRequestAt = DateTimeOffset.UtcNow;
		}
		finally
		{
			_throttleLock.Release();
		}
	}

	private async Task<HttpResponseMessage> SendAsync(string url, CancellationToken cancellationToken, int tries = 5)
	{
		for (int attempt = 0; attempt < tries; attempt++)
		{
			await ThrottleAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
			HttpResponseMessage res;
			try
			{
				using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
				req.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
				res = await _http.SendAsync(req, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception ex) when (attempt < tries - 1 && !(ex is OperationCanceledException))
			{
				_logger.LogWarning("[RetroTv] IA request failed ({Message}); retry {Attempt}/{Tries}", ex.Message, attempt + 1, tries);
				await Task.Delay(TimeSpan.FromSeconds(2.0 * Math.Pow(2.0, attempt)), cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
				continue;
			}
			HttpStatusCode statusCode = res.StatusCode;
			if ((statusCode == HttpStatusCode.TooManyRequests || statusCode == HttpStatusCode.ServiceUnavailable) ? true : false)
			{
				TimeSpan delay = res.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(2.0 * Math.Pow(2.0, attempt));
				_logger.LogInformation("[RetroTv] IA rate-limited ({Status}); waiting {Seconds}s", (int)res.StatusCode, Math.Round(delay.TotalSeconds));
				res.Dispose();
				await Task.Delay(delay, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
				continue;
			}
			if (!res.IsSuccessStatusCode)
			{
				string body = string.Empty;
				try
				{
					body = await res.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
				}
				catch
				{
				}
				res.Dispose();
				throw new HttpRequestException($"IA HTTP {(int)res.StatusCode} for {url} {body}");
			}
			return res;
		}
		throw new HttpRequestException($"IA request failed after {tries} tries: {url}");
	}

	public async Task<(List<IaSearchDoc> Docs, int NumFound)> SearchAsync(string query, int rows, int page, CancellationToken cancellationToken)
	{
		List<(string, int)> list = ((page == 0) ? SplitIdentifierQuery(query) : null);
		if (list == null)
		{
			return await SearchOnceAsync(query, rows, page, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		}
		_logger.LogInformation("[RetroTv] Identifier list too long for one IA search ({Length} chars); split into {Count} chunks", query.Length, list.Count);
		List<IaSearchDoc> allDocs = new List<IaSearchDoc>();
		int total = 0;
		foreach (var (query2, val) in list)
		{
			var (collection, num) = await SearchOnceAsync(query2, Math.Max(rows, val), 0, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
			allDocs.AddRange(collection);
			total += num;
		}
		if (allDocs.Count > rows)
		{
			allDocs.RemoveRange(rows, allDocs.Count - rows);
		}
		return (Docs: allDocs, NumFound: total);
	}

	private async Task<(List<IaSearchDoc> Docs, int NumFound)> SearchOnceAsync(string query, int rows, int page, CancellationToken cancellationToken)
	{
		string url = $"{"https://archive.org"}/advancedsearch.php?q={Uri.EscapeDataString(query)}&fl%5B%5D=identifier&fl%5B%5D=title&rows={rows}&page={page}&output=json";
		using HttpResponseMessage res = await SendAsync(url, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		IaSearchResponse iaSearchResponse = JsonSerializer.Deserialize<IaSearchResponse>(await res.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false), JsonOptions);
		return (Docs: iaSearchResponse?.Response?.Docs ?? new List<IaSearchDoc>(), NumFound: (iaSearchResponse?.Response?.NumFound).GetValueOrDefault());
	}

	private static List<(string Query, int IdCount)>? SplitIdentifierQuery(string query)
	{
		if (query.Length <= 1800 || !query.StartsWith("identifier:(", StringComparison.Ordinal) || !query.EndsWith(")", StringComparison.Ordinal))
		{
			return null;
		}
		string[] array = query.Substring("identifier:(".Length, query.Length - "identifier:(".Length - 1).Split(new string[1] { " OR " }, StringSplitOptions.None);
		if (array.Length < 2)
		{
			return null;
		}
		List<(string, int)> list = new List<(string, int)>();
		List<string> list2 = new List<string>();
		int num = "identifier:(".Length + 1;
		string[] array2 = array;
		foreach (string text in array2)
		{
			int num2 = text.Length + ((list2.Count > 0) ? 4 : 0);
			if (list2.Count > 0 && num + num2 > 1800)
			{
				list.Add(("identifier:(" + string.Join(" OR ", list2) + ")", list2.Count));
				list2 = new List<string>();
				num = "identifier:(".Length + 1;
				num2 = text.Length;
			}
			list2.Add(text);
			num += num2;
		}
		if (list2.Count > 0)
		{
			list.Add(("identifier:(" + string.Join(" OR ", list2) + ")", list2.Count));
		}
		if (list.Count <= 1)
		{
			return null;
		}
		return list;
	}

	public async Task<IaMetadataResponse> MetadataAsync(string identifier, CancellationToken cancellationToken)
	{
		string url = "https://archive.org/metadata/" + Uri.EscapeDataString(identifier);
		using HttpResponseMessage res = await SendAsync(url, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		IaMetadataResponse? iaMetadataResponse = JsonSerializer.Deserialize<IaMetadataResponse>(await res.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false), JsonOptions) ?? throw new InvalidOperationException("No metadata for " + identifier);
		if (iaMetadataResponse.Metadata == null)
		{
			throw new InvalidOperationException("No metadata for " + identifier);
		}
		return iaMetadataResponse;
	}

	public async Task<byte[]> DownloadBytesAsync(string url, CancellationToken cancellationToken)
	{
		using HttpResponseMessage res = await SendAsync(url, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		return await res.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
	}
}
