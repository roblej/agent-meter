using System.Text.Json;

namespace AgentMeter.Core.Common;

/// <summary>
/// 선택적 필드가 많은 응답을 느슨하게 읽기 위한 <see cref="JsonElement"/> 확장 메서드입니다.
/// 없는 필드와 null 은 모두 null 로 돌려줍니다.
/// </summary>
internal static class JsonUtil
{
    public static JsonElement? Get(this JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value))
        {
            return null;
        }
        return value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? null : value;
    }

    public static JsonElement? Get(this JsonElement? element, string name) =>
        element is { } value ? value.Get(name) : null;

    public static bool IsObject(this JsonElement? element) =>
        element is { ValueKind: JsonValueKind.Object };

    public static bool IsArray(this JsonElement? element) =>
        element is { ValueKind: JsonValueKind.Array };

    public static string? AsString(this JsonElement? element) =>
        element is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    public static double? AsDouble(this JsonElement? element)
    {
        if (element is not { ValueKind: JsonValueKind.Number } value || !value.TryGetDouble(out var number))
        {
            return null;
        }
        return double.IsFinite(number) ? number : null;
    }

    /// <summary>정수로 읽습니다. 소수는 0 쪽으로 버립니다(Swift NSNumber.int64Value 와 같은 동작).</summary>
    public static long? AsInt64(this JsonElement? element)
    {
        if (element is not { ValueKind: JsonValueKind.Number } value)
        {
            return null;
        }
        if (value.TryGetInt64(out var integer))
        {
            return integer;
        }
        if (value.TryGetDouble(out var number) && double.IsFinite(number) && number > long.MinValue && number < long.MaxValue)
        {
            return (long)Math.Truncate(number);
        }
        return null;
    }

    public static bool? AsBool(this JsonElement? element) => element?.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null,
    };

    /// <summary>문자열 전체를 JSON 객체로 읽어 봅니다. 객체가 아니면 null.</summary>
    public static JsonDocument? TryParseObject(string text)
    {
        try
        {
            var document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                return document;
            }
            document.Dispose();
        }
        catch (JsonException)
        {
        }
        return null;
    }
}
