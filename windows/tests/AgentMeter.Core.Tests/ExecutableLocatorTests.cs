using AgentMeter.Core.Common;

namespace AgentMeter.Core.Tests;

public class ExecutableLocatorTests
{
    [Fact]
    public void PrefersExeOverCmdAndSkipsExtensionlessScripts()
    {
        var directory = Directory.CreateTempSubdirectory("agent-meter-path-");
        try
        {
            // npm 은 같은 폴더에 sh 스크립트(확장자 없음)와 .cmd 를 함께 만듭니다.
            File.WriteAllText(Path.Combine(directory.FullName, "tool"), "#!/bin/sh");
            File.WriteAllText(Path.Combine(directory.FullName, "tool.cmd"), "@echo off");

            var found = ExecutableLocator.FindOnPath("tool", directory.FullName);
            Assert.Equal(Path.Combine(directory.FullName, "tool.cmd"), found);

            File.WriteAllText(Path.Combine(directory.FullName, "tool.exe"), "");
            found = ExecutableLocator.FindOnPath("tool", directory.FullName);
            Assert.Equal(Path.Combine(directory.FullName, "tool.exe"), found);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void FirstExistingAddsMissingExtension()
    {
        var directory = Directory.CreateTempSubdirectory("agent-meter-path-");
        try
        {
            var exe = Path.Combine(directory.FullName, "codex.exe");
            File.WriteAllText(exe, "");

            Assert.Equal(exe, ExecutableLocator.FirstExisting([null, "  ", Path.Combine(directory.FullName, "missing.exe"), Path.Combine(directory.FullName, "codex")]));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void ReturnsNullWhenNothingFound()
    {
        Assert.Null(ExecutableLocator.FindOnPath("definitely-not-a-real-command-agent-meter", Path.GetTempPath()));
    }

    [Fact]
    public void SearchPathIncludesProcessPath()
    {
        var first = (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault();

        if (first is not null)
        {
            Assert.Contains(Environment.ExpandEnvironmentVariables(first), ExecutableLocator.BuildSearchPath().Split(Path.PathSeparator));
        }
    }
}
