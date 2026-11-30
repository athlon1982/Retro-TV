using System;
using System.Collections.Generic;
using System.Linq;

namespace Jellyfin.Plugin.RetroTv.Guide;

public static class ScheduleEngine
{
	public class ScheduledProgramme
	{
		public required GuideItem Item { get; init; }

		public required int Index { get; init; }

		public required DateTimeOffset Start { get; init; }

		public required DateTimeOffset Stop { get; init; }

		public TimeSpan Offset { get; init; }
	}

	public class GuideItem
	{
		public required string Identifier { get; init; }

		public required string Title { get; init; }

		public int? Year { get; init; }

		public int? RuntimeSeconds { get; init; }

		public string Description { get; set; } = string.Empty;

		public string? Mp4Url { get; init; }

		public string? PosterUrl { get; init; }

		public string Tier { get; init; } = "pd";

		public bool IsCommercialBreak { get; init; }

		public int EffectiveRuntimeSeconds
		{
			get
			{
				int? runtimeSeconds = RuntimeSeconds;
				if (!runtimeSeconds.HasValue || runtimeSeconds.GetValueOrDefault() <= 0)
				{
					return 1800;
				}
				return RuntimeSeconds.Value;
			}
		}
	}

	public class BreakSpot
	{
		public required string Identifier { get; init; }

		public required string Title { get; init; }

		public int? Year { get; init; }

		public required int RuntimeSeconds { get; init; }

		public required string Mp4Url { get; init; }

		public string? PosterUrl { get; init; }
	}

	public static class CommercialBreaks
	{
		public const int MinGapSeconds = 3600;

		public const int SpotMinSeconds = 30;

		public const int SpotMaxSeconds = 60;

		public const int EligibleMinSeconds = 20;

		public const int EligibleMaxSeconds = 90;

		public static readonly HashSet<string> ExcludedSlugs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ad-break", "ads-1950s", "ads-1960s", "ads-1970s", "station-break", "audiobooks" };

		public static uint Fnv1aHash(string s)
		{
			uint num = 2166136261u;
			foreach (char c in s)
			{
				num ^= c;
				num *= 16777619;
			}
			return num;
		}

		public static BreakSpot? PickSpot(string channelSlug, int boundaryIndex, IReadOnlyList<BreakSpot> shortPool, IReadOnlyList<BreakSpot> fullPool)
		{
			IReadOnlyList<BreakSpot> readOnlyList = ((shortPool.Count > 0) ? shortPool : fullPool);
			if (readOnlyList.Count == 0)
			{
				return null;
			}
			return readOnlyList[(int)(Fnv1aHash(channelSlug + ":" + boundaryIndex) % (uint)readOnlyList.Count)];
		}

		public static HashSet<int> BreakBoundariesFor(IReadOnlyList<GuideItem> baseItems)
		{
			int num = 0;
			List<int> list = new List<int>();
			for (int i = 0; i < 10; i++)
			{
				List<int> list2 = new List<int>();
				int num2 = num;
				for (int j = 0; j < baseItems.Count; j++)
				{
					num2 += baseItems[j].EffectiveRuntimeSeconds;
					if (num2 >= 3600)
					{
						list2.Add(j);
						num2 = 0;
					}
				}
				int num3;
				if (list2.Count > 0)
				{
					num3 = 0;
					for (int k = list2[list2.Count - 1] + 1; k < baseItems.Count; k++)
					{
						num3 += baseItems[k].EffectiveRuntimeSeconds;
					}
				}
				else
				{
					num3 = 0;
					foreach (GuideItem baseItem in baseItems)
					{
						num3 += baseItem.EffectiveRuntimeSeconds;
					}
				}
				list = list2;
				if (num3 == num)
				{
					break;
				}
				num = num3;
			}
			if (list.Count >= 2)
			{
				int num4 = 0;
				for (int l = 0; l <= list[0]; l++)
				{
					num4 += baseItems[l].EffectiveRuntimeSeconds;
				}
				int num5 = 0;
				List<int> list3 = list;
				for (int m = list3[list3.Count - 1] + 1; m < baseItems.Count; m++)
				{
					num5 += baseItems[m].EffectiveRuntimeSeconds;
				}
				if (num5 + num4 < 3600)
				{
					list = list.Skip(1).ToList();
				}
			}
			return new HashSet<int>(list);
		}

		public static List<GuideItem> BuildEffectiveItems(IReadOnlyList<GuideItem> orig, string channelSlug, IReadOnlyList<BreakSpot> shortPool, IReadOnlyList<BreakSpot> fullPool)
		{
			if (orig.Count == 0)
			{
				return new List<GuideItem>();
			}
			List<GuideItem> list = new List<GuideItem>();
			int num = 0;
			while (num < 7200)
			{
				foreach (GuideItem item in orig)
				{
					list.Add(item);
					num += item.EffectiveRuntimeSeconds;
				}
			}
			HashSet<int> hashSet = BreakBoundariesFor(list);
			List<GuideItem> list2 = new List<GuideItem>();
			for (int i = 0; i < list.Count; i++)
			{
				list2.Add(list[i]);
				if (hashSet.Contains(i))
				{
					BreakSpot breakSpot = PickSpot(channelSlug, i, shortPool, fullPool);
					if (breakSpot != null)
					{
						list2.Add(new GuideItem
						{
							Identifier = "adbreak-" + breakSpot.Identifier,
							Title = "Commercial Break",
							Year = breakSpot.Year,
							RuntimeSeconds = breakSpot.RuntimeSeconds,
							Description = breakSpot.Title,
							Mp4Url = breakSpot.Mp4Url,
							PosterUrl = breakSpot.PosterUrl,
							Tier = "pd",
							IsCommercialBreak = true
						});
					}
				}
			}
			return list2;
		}
	}

	public static readonly DateTimeOffset Anchor = new DateTimeOffset(2026, 11, 8, 0, 0, 0, TimeSpan.Zero);

	public const int DefaultRuntimeSeconds = 1800;

	public static ScheduledProgramme ProgramAt(IReadOnlyList<GuideItem> items, DateTimeOffset time)
	{
		if (items.Count == 0)
		{
			throw new ArgumentException("A channel needs at least one item to schedule.", "items");
		}
		long num = 0L;
		foreach (GuideItem item in items)
		{
			num += (long)item.EffectiveRuntimeSeconds * 1000L;
		}
		long num2 = (long)((time - Anchor).TotalMilliseconds % (double)num);
		if (num2 < 0)
		{
			num2 += num;
		}
		for (int i = 0; i < items.Count; i++)
		{
			long num3 = (long)items[i].EffectiveRuntimeSeconds * 1000L;
			if (num2 < num3)
			{
				DateTimeOffset dateTimeOffset = time - TimeSpan.FromMilliseconds(num2);
				return new ScheduledProgramme
				{
					Item = items[i],
					Index = i,
					Start = dateTimeOffset,
					Stop = dateTimeOffset + TimeSpan.FromMilliseconds(num3),
					Offset = TimeSpan.FromMilliseconds(num2)
				};
			}
			num2 -= num3;
		}
		return new ScheduledProgramme
		{
			Item = items[0],
			Index = 0,
			Start = time,
			Stop = time + TimeSpan.FromSeconds(items[0].EffectiveRuntimeSeconds),
			Offset = TimeSpan.Zero
		};
	}

	public static List<ScheduledProgramme> ScheduleFrom(IReadOnlyList<GuideItem> items, DateTimeOffset from, double hours)
	{
		DateTimeOffset dateTimeOffset = from + TimeSpan.FromHours(hours);
		ScheduledProgramme scheduledProgramme = ProgramAt(items, from);
		List<ScheduledProgramme> list = new List<ScheduledProgramme>();
		DateTimeOffset start = scheduledProgramme.Start;
		int num = scheduledProgramme.Index;
		while (start < dateTimeOffset)
		{
			GuideItem guideItem = items[num % items.Count];
			TimeSpan timeSpan = TimeSpan.FromSeconds(guideItem.EffectiveRuntimeSeconds);
			list.Add(new ScheduledProgramme
			{
				Item = guideItem,
				Index = num % items.Count,
				Start = start,
				Stop = start + timeSpan,
				Offset = ((start == scheduledProgramme.Start) ? scheduledProgramme.Offset : TimeSpan.Zero)
			});
			start += timeSpan;
			num++;
		}
		return list;
	}

	public static List<GuideItem> OrderItems(IReadOnlyList<GuideItem> items, bool oldestFirst)
	{
		List<GuideItem> list = new List<GuideItem>(items);
		if (!oldestFirst)
		{
			return list;
		}
		list.Sort((GuideItem a, GuideItem b) =>
		{
			int num = a.Year ?? int.MaxValue;
			int value = b.Year ?? int.MaxValue;
			int num2 = num.CompareTo(value);
			return (num2 == 0) ? string.Compare(a.Title, b.Title, StringComparison.Ordinal) : num2;
		});
		return list;
	}
}
