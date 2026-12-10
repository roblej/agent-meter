using System.Text.Json;
using AgentMeter.Core;

namespace AgentMeter.App.Infrastructure;

/// <summary>%APPDATA%\AgentMeter\settings.json 에 저장되는 사용자 설정입니다.</summary>
internal sealed class AppSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AgentMeter", "settings.json");

    /// <summary>에이전트별 표시 여부. 값이 없으면 켜진 것으로 봅니다.</summary>
    public Dictionary<string, bool> Providers { get; set; } = new();

    /// <summary>작업 표시줄 빈칸에 남은 %를 표시할지(끄면 트레이 아이콘으로 표시).</summary>
    public bool TaskbarDisplayEnabled { get; set; } = true;

    /// <summary>첫 실행 때 트레이 위치 안내를 보여 줬는지.</summary>
    public bool TrayHintShown { get; set; }

    /// <summary>절반 넘게 쓴 한도가 초기화되어 다시 차면 Windows 알림을 보낼지.</summary>
    public bool RefillNotificationsEnabled { get; set; } = true;

    public bool IsProviderEnabled(ProviderId id) =>
        !Providers.TryGetValue(id.ToString(), out var enabled) || enabled;

    public void SetProviderEnabled(ProviderId id, bool enabled) =>
        Providers[id.ToString()] = enabled;

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOptions) ?? new AppSettings();
                // 더 이상 없는 에이전트(예: 예전 Gemini 항목)의 설정은 버립니다.
                settings.Providers = settings.Providers
                    .Where(entry => Enum.TryParse<ProviderId>(entry.Key, out _))
                    .ToDictionary(entry => entry.Key, entry => entry.Value);
                return settings;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Error("설정 파일을 읽지 못해 기본값을 씁니다", exception);
        }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var temporary = FilePath + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(this, JsonOptions));
            File.Move(temporary, FilePath, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Error("설정 파일을 저장하지 못했습니다", exception);
        }
    }
}
