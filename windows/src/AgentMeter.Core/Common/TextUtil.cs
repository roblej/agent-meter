using System.Globalization;

namespace AgentMeter.Core.Common;

internal static class TextUtil
{
    /// <summary>앞뒤 공백을 지우고, 비어 있으면 null 을 돌려줍니다.</summary>
    public static string? NonEmpty(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    /// <summary>여러 줄 텍스트에서 비어 있지 않은 마지막 줄을 돌려줍니다.</summary>
    public static string? LastNonEmptyLine(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }
        return text
            .Split('\n')
            .Select(line => line.Trim())
            .LastOrDefault(line => line.Length > 0);
    }
}

internal static class IsoDate
{
    /// <summary>
    /// ISO-8601 날짜(소수 초 포함/미포함)를 읽습니다. 1970-01-01 같은 "값 없음" 표시는 null 로 바꿉니다.
    /// </summary>
    public static DateTimeOffset? Parse(string? raw)
    {
        var text = TextUtil.NonEmpty(raw);
        if (text is null)
        {
            return null;
        }
        if (!DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var value))
        {
            return null;
        }
        return value.ToUnixTimeMilliseconds() > 1000 ? value : null;
    }

    public static DateTimeOffset? FromUnixSeconds(long? seconds)
    {
        if (seconds is not { } value || value < -62_135_596_800 || value > 253_402_300_799)
        {
            return null;
        }
        return DateTimeOffset.FromUnixTimeSeconds(value);
    }
}
