using System;
using System.Text;

namespace Jellyfin.Plugin.RetroTv.Catalog;

public static class NfoWriter
{
	public static string BuildNfo(CatalogEntry entry)
	{
		int num = (entry.RuntimeSeconds.HasValue ? ((entry.RuntimeSeconds.Value > 0) ? Math.Max(1, (int)Math.Round((double)entry.RuntimeSeconds.Value / 60.0)) : 0) : 0);
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
		stringBuilder.AppendLine("<movie>");
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(17, 1, stringBuilder2);
		handler.AppendLiteral("  <title>");
		handler.AppendFormatted(EscXml(entry.Title));
		handler.AppendLiteral("</title>");
		stringBuilder3.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder4 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(33, 1, stringBuilder2);
		handler.AppendLiteral("  <originaltitle>");
		handler.AppendFormatted(EscXml(entry.Title));
		handler.AppendLiteral("</originaltitle>");
		stringBuilder4.AppendLine(ref handler);
		if (entry.Year.HasValue)
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder5 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(15, 1, stringBuilder2);
			handler.AppendLiteral("  <year>");
			handler.AppendFormatted(entry.Year.Value);
			handler.AppendLiteral("</year>");
			stringBuilder5.AppendLine(ref handler);
		}
		if (!string.IsNullOrEmpty(entry.Description))
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder6 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(15, 1, stringBuilder2);
			handler.AppendLiteral("  <plot>");
			handler.AppendFormatted(EscXml(entry.Description));
			handler.AppendLiteral("</plot>");
			stringBuilder6.AppendLine(ref handler);
		}
		if (num > 0)
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder7 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(21, 1, stringBuilder2);
			handler.AppendLiteral("  <runtime>");
			handler.AppendFormatted(num);
			handler.AppendLiteral("</runtime>");
			stringBuilder7.AppendLine(ref handler);
		}
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder8 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(17, 1, stringBuilder2);
		handler.AppendLiteral("  <genre>");
		handler.AppendFormatted(EscXml(entry.Folder));
		handler.AppendLiteral("</genre>");
		stringBuilder8.AppendLine(ref handler);
		if (!string.IsNullOrEmpty(entry.PosterUrl))
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder9 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(17, 1, stringBuilder2);
			handler.AppendLiteral("  <thumb>");
			handler.AppendFormatted(EscXml(entry.PosterUrl));
			handler.AppendLiteral("</thumb>");
			stringBuilder9.AppendLine(ref handler);
		}
		stringBuilder.AppendLine("  <tag>Retro TV</tag>");
		stringBuilder.AppendLine((entry.Tier == "pd") ? "  <tag>public domain</tag>" : "  <tag>user-uploaded - rights unverified</tag>");
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder10 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(57, 1, stringBuilder2);
		handler.AppendLiteral("  <uniqueid type=\"archive.org\" default=\"true\">");
		handler.AppendFormatted(EscXml(entry.Identifier));
		handler.AppendLiteral("</uniqueid>");
		stringBuilder10.AppendLine(ref handler);
		stringBuilder.AppendLine("</movie>");
		return stringBuilder.ToString();
	}

	internal static string EscXml(string? s)
	{
		return (s ?? string.Empty).Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal)
			.Replace("\"", "&quot;", StringComparison.Ordinal)
			.Replace("'", "&apos;", StringComparison.Ordinal);
	}
}
