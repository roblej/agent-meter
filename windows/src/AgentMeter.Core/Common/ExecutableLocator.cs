namespace AgentMeter.Core.Common;

/// <summary>
/// CLI 실행 파일을 찾습니다. Windows 에서는 .exe/.cmd/.bat/.com 만 실행 대상으로 봅니다
/// (npm 이 함께 만드는 확장자 없는 sh 스크립트를 실수로 고르지 않기 위해서입니다).
/// </summary>
public static class ExecutableLocator
{
    private static readonly string[] WindowsExtensions = [".exe", ".cmd", ".bat", ".com"];

    /// <summary>후보 경로 중 실제로 있는 첫 실행 파일을 돌려줍니다. 확장자가 없으면 .exe/.cmd 등을 붙여 봅니다.</summary>
    public static string? FirstExisting(IEnumerable<string?> candidates)
    {
        foreach (var candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            string path;
            try
            {
                path = Path.GetFullPath(Environment.ExpandEnvironmentVariables(candidate.Trim().Trim('"')));
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                continue;
            }

            if (File.Exists(path) && IsLaunchable(path))
            {
                return path;
            }

            if (OperatingSystem.IsWindows() && Path.GetExtension(path).Length == 0)
            {
                foreach (var extension in WindowsExtensions)
                {
                    if (File.Exists(path + extension))
                    {
                        return path + extension;
                    }
                }
            }
        }
        return null;
    }

    /// <summary>PATH 에서 명령을 찾습니다(같은 폴더에서는 .exe 를 .cmd 보다 먼저 봅니다).</summary>
    public static string? FindOnPath(string command, string? pathValue = null)
    {
        var searchPath = pathValue ?? BuildSearchPath();
        var extensions = OperatingSystem.IsWindows() ? WindowsExtensions : [""];

        foreach (var entry in searchPath.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            foreach (var extension in extensions)
            {
                try
                {
                    var directory = Environment.ExpandEnvironmentVariables(entry.Trim('"'));
                    var candidate = Path.Combine(directory, command + extension);
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
                catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
                {
                }
            }
        }
        return null;
    }

    /// <summary>
    /// 앱이 켜진 뒤에 설치한 CLI 도 찾을 수 있도록, 현재 프로세스 PATH 뒤에
    /// 레지스트리의 사용자·시스템 PATH 를 이어 붙입니다(중복 제거).
    /// </summary>
    public static string BuildSearchPath()
    {
        var parts = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Add(string? value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return;
            }
            foreach (var part in value.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var expanded = Environment.ExpandEnvironmentVariables(part);
                if (seen.Add(expanded))
                {
                    parts.Add(expanded);
                }
            }
        }

        Add(Environment.GetEnvironmentVariable("PATH"));
        if (OperatingSystem.IsWindows())
        {
            Add(Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User));
            Add(Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine));
        }
        return string.Join(Path.PathSeparator, parts);
    }

    private static bool IsLaunchable(string path) =>
        !OperatingSystem.IsWindows() || WindowsExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
}
