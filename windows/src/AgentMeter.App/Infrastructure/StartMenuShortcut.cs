using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace AgentMeter.App.Infrastructure;

/// <summary>
/// 시작 메뉴의 "Agent Meter" 바로가기를 지금 실행 중인 파일과 알림용 앱 ID(<see cref="ToastNotifier.AppUserModelId"/>)로 맞춥니다.
/// 설치형(MSIX)이 아닌 앱은 이 앱 ID 를 가진 시작 메뉴 바로가기가 있어야 Windows 가 알림을 화면에 배너로 띄웁니다
/// (없으면 알림 센터에만 쌓입니다). install.ps1 이 만든 바로가기도 여기서 앱 ID 를 붙입니다.
/// </summary>
internal static class StartMenuShortcut
{
    private const ushort VtLpwstr = 31;
    private const uint AppUserModelIdPropertyId = 5;
    private static readonly Guid AppUserModelIdFormatId = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");

    public static string LinkPath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Agent Meter.lnk");

    public static void Ensure(string appId)
    {
        if (Environment.ProcessPath is not { } target)
        {
            return;
        }
        try
        {
            if (File.Exists(LinkPath) && Matches(target, appId))
            {
                return;
            }
            var link = (IShellLinkW)new ShellLink();
            link.SetPath(target);
            link.SetWorkingDirectory(Path.GetDirectoryName(target) ?? "");
            link.SetDescription("AI coding agent usage meter");
            var store = (IPropertyStore)link;
            var key = new PropertyKey(AppUserModelIdFormatId, AppUserModelIdPropertyId);
            var value = new PropVariant { Type = VtLpwstr, Pointer = Marshal.StringToCoTaskMemUni(appId) };
            try
            {
                store.SetValue(ref key, ref value);
                store.Commit();
            }
            finally
            {
                Marshal.FreeCoTaskMem(value.Pointer);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(LinkPath)!);
            ((IPersistFile)link).Save(LinkPath, true);
            Log.Info("알림 배너를 위해 시작 메뉴 바로가기를 맞췄습니다.");
        }
        catch (Exception exception) when (exception is COMException or IOException or UnauthorizedAccessException or InvalidCastException)
        {
            Log.Error("시작 메뉴 바로가기를 맞추지 못했습니다(알림이 알림 센터에만 쌓일 수 있음)", exception);
        }
    }

    /// <summary>이미 있는 바로가기가 이 실행 파일을 가리키고 같은 앱 ID 를 갖는지.</summary>
    private static bool Matches(string target, string appId)
    {
        var link = (IShellLinkW)new ShellLink();
        ((IPersistFile)link).Load(LinkPath, 0);

        var path = new StringBuilder(1024);
        link.GetPath(path, path.Capacity, IntPtr.Zero, 0);
        if (!string.Equals(path.ToString(), target, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var key = new PropertyKey(AppUserModelIdFormatId, AppUserModelIdPropertyId);
        ((IPropertyStore)link).GetValue(ref key, out var value);
        try
        {
            return value.Type == VtLpwstr && Marshal.PtrToStringUni(value.Pointer) == appId;
        }
        finally
        {
            PropVariantClear(ref value);
        }
    }

    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern int PropVariantClear(ref PropVariant value);

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private readonly struct PropertyKey(Guid formatId, uint propertyId)
    {
        public readonly Guid FormatId = formatId;
        public readonly uint PropertyId = propertyId;
    }

    /// <summary>문자열(VT_LPWSTR) 값만 쓰는 PROPVARIANT. 64비트 크기(24바이트)에 맞춥니다.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PropVariant
    {
        [FieldOffset(0)]
        public ushort Type;

        [FieldOffset(8)]
        public IntPtr Pointer;
    }

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink
    {
    }

    [ComImport]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int maxPath, IntPtr findData, uint flags);

        void GetIDList(out IntPtr idList);

        void SetIDList(IntPtr idList);

        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int maxName);

        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);

        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder directory, int maxPath);

        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string directory);

        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder arguments, int maxPath);

        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);

        void GetHotkey(out short hotkey);

        void SetHotkey(short hotkey);

        void GetShowCmd(out int showCommand);

        void SetShowCmd(int showCommand);

        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder iconPath, int maxPath, out int iconIndex);

        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string iconPath, int iconIndex);

        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string relativePath, uint reserved);

        void Resolve(IntPtr window, uint flags);

        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }

    [ComImport]
    [Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        void GetCount(out uint count);

        void GetAt(uint index, out PropertyKey key);

        void GetValue(ref PropertyKey key, out PropVariant value);

        void SetValue(ref PropertyKey key, ref PropVariant value);

        void Commit();
    }
}
