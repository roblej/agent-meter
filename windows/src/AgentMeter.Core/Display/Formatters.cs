using System.Globalization;

namespace AgentMeter.Core.Display;

public static class ResetTimeFormatter
{
    private static readonly CultureInfo Korean = CultureInfo.GetCultureInfo("ko-KR");

    /// <summary>초기화까지 남은 시간. 예: "3시간 12분 후", "2일 4시간 후", "곧 초기화"</summary>
    public static string FormatRelative(DateTimeOffset resetsAt, DateTimeOffset now)
    {
        var span = resetsAt - now;
        if (span <= TimeSpan.Zero)
        {
            return "곧 초기화";
        }

        var totalMinutes = (long)Math.Ceiling(span.TotalMinutes);
        if (totalMinutes < 60)
        {
            return $"{totalMinutes}분 후";
        }

        var days = totalMinutes / (60 * 24);
        var hours = totalMinutes / 60 % 24;
        var minutes = totalMinutes % 60;
        if (days > 0)
        {
            return hours > 0 ? $"{days}일 {hours}시간 후" : $"{days}일 후";
        }
        return minutes > 0 ? $"{hours}시간 {minutes}분 후" : $"{hours}시간 후";
    }

    /// <summary>초기화 시각. 예: "오늘 오후 2:43", "내일 오전 9:00", "12월 12일 (토) 오후 2:43"</summary>
    public static string FormatAbsolute(DateTimeOffset resetsAt, DateTimeOffset now, TimeZoneInfo? timeZone = null)
    {
        var zone = timeZone ?? TimeZoneInfo.Local;
        var local = TimeZoneInfo.ConvertTime(resetsAt, zone);
        var today = TimeZoneInfo.ConvertTime(now, zone).Date;
        var time = local.ToString("tt h:mm", Korean);

        if (local.Date == today)
        {
            return $"오늘 {time}";
        }
        if (local.Date == today.AddDays(1))
        {
            return $"내일 {time}";
        }
        return local.ToString("M월 d일 (ddd) ", Korean) + time;
    }
}

public static class CompactNumberFormatter
{
    private static readonly (double Divisor, string Unit)[] Units =
    [
        (1_000d, "천"),
        (10_000d, "만"),
        (100_000_000d, "억"),
        (1_000_000_000_000d, "조"),
    ];

    /// <summary>
    /// 큰 수를 한국어 단위로 줄입니다. 예: 999 → "999", 2000 → "2천", 4,395,658 → "439.6만", 123,456,789 → "1.2억"
    /// </summary>
    public static string Format(long value)
    {
        var sign = value < 0 ? "-" : "";
        var magnitude = Math.Abs((double)value);
        if (magnitude < 1_000)
        {
            return value.ToString("N0", CultureInfo.InvariantCulture);
        }

        for (var index = 0; index < Units.Length; index++)
        {
            var (divisor, unit) = Units[index];
            var scaled = Math.Round(magnitude / divisor, 1, MidpointRounding.AwayFromZero);
            var isLast = index == Units.Length - 1;
            var nextDivisor = isLast ? double.MaxValue : Units[index + 1].Divisor;
            // 천 단위는 1만 미만까지만 쓰고, 만 단위는 1억 미만까지만 씁니다(반올림으로 넘어가는 경우 포함).
            if (isLast || scaled * divisor < nextDivisor)
            {
                return sign + scaled.ToString("#,##0.#", CultureInfo.InvariantCulture) + unit;
            }
        }
        return value.ToString("N0", CultureInfo.InvariantCulture);
    }
}
