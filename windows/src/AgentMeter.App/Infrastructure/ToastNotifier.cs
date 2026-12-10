using System.Runtime.InteropServices;
using System.Security;
using System.Windows;
using Microsoft.Win32;

namespace AgentMeter.App.Infrastructure;

/// <summary>
/// Windows 알림(토스트)을 보냅니다.
/// MSIX 로 설치하는 앱이 아니므로 HKCU\Software\Classes\AppUserModelId 에 앱 ID·이름·아이콘을 등록하고
/// 같은 앱 ID 의 시작 메뉴 바로가기(<see cref="StartMenuShortcut"/>)를 둔 뒤,
/// WinRT ToastNotificationManager 를 combase 로 직접 부릅니다.
/// (Windows SDK 프로젝션을 쓰면 배포 파일이 수십 MB 커지기 때문입니다.)
/// </summary>
internal static class ToastNotifier
{
    public const string AppUserModelId = "AgentMeter.App";

    private const string ManagerClass = "Windows.UI.Notifications.ToastNotificationManager";
    private const string NotificationClass = "Windows.UI.Notifications.ToastNotification";
    private const string XmlDocumentClass = "Windows.Data.Xml.Dom.XmlDocument";

    private static readonly Guid IidToastNotificationManagerStatics = new("50AC103F-D235-4598-BBEF-98FE4D1A3AD4");
    private static readonly Guid IidToastNotificationFactory = new("04124B20-82C6-4229-B109-FD9ED4662B53");
    private static readonly Guid IidXmlDocument = new("F7F3A506-1E87-42D6-BCFB-B8C809FA5494");
    private static readonly Guid IidXmlDocumentIO = new("6CD0E74E-EE65-4489-9EBF-CA43E87BA637");

    // vtable 칸 번호: IUnknown(0~2)과 IInspectable(3~5) 다음부터 각 인터페이스의 메서드가 선언 순서대로 놓입니다.
    private const int QueryInterfaceSlot = 0;
    private const int CreateToastNotifierWithIdSlot = 7; // IToastNotificationManagerStatics
    private const int LoadXmlSlot = 6;                   // IXmlDocumentIO
    private const int CreateToastNotificationSlot = 6;   // IToastNotificationFactory
    private const int ShowSlot = 6;                      // IToastNotifier
    private const int GetSettingSlot = 8;                // IToastNotifier.Setting

    private static bool _registered;

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int QueryInterfaceMethod(IntPtr self, ref Guid iid, out IntPtr result);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int InMethod(IntPtr self, IntPtr argument);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int InOutMethod(IntPtr self, IntPtr argument, out IntPtr result);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int IntOutMethod(IntPtr self, out int result);

    /// <summary>
    /// 알림을 보내기 전에(앱 시작 때) 앱 ID 등록과 시작 메뉴 바로가기를 맞춰 둡니다.
    /// 새로 만든 바로가기는 Windows 가 알아보는 데 몇 초 걸리므로 첫 알림보다 미리 해 둡니다.
    /// </summary>
    public static void Prepare()
    {
        try
        {
            EnsureRegistered();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
        {
            Log.Error("알림용 앱 ID 를 등록하지 못했습니다", exception);
        }
        StartMenuShortcut.Ensure(AppUserModelId);
    }

    /// <summary>알림을 보냅니다. 실패하면(알림을 지원하지 않는 환경 등) 로그만 남기고 false 를 돌려줍니다.</summary>
    public static bool TryShow(string title, string body)
    {
        try
        {
            EnsureRegistered();
            Show("<toast><visual><binding template=\"ToastGeneric\">"
                + $"<text>{SecurityElement.Escape(title)}</text><text>{SecurityElement.Escape(body)}</text>"
                + "</binding></visual></toast>");
            return true;
        }
        catch (Exception exception)
        {
            // 알림은 부가 기능이라 어떤 이유로 실패해도 앱은 계속 동작해야 합니다.
            Log.Error("Windows 알림을 보내지 못했습니다", exception);
            return false;
        }
    }

    /// <summary>알림 센터에 "Agent Meter" 이름과 아이콘으로 나오도록 앱 ID 를 등록합니다(실행마다 한 번).</summary>
    private static void EnsureRegistered()
    {
        if (_registered)
        {
            return;
        }
        using var key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\AppUserModelId\{AppUserModelId}");
        key.SetValue("DisplayName", "Agent Meter");
        if (WriteIcon() is { } iconPath)
        {
            key.SetValue("IconUri", iconPath);
        }
        _registered = true;
    }

    /// <summary>알림에 쓸 앱 아이콘을 %LOCALAPPDATA%\AgentMeter\AgentMeter.png 로 꺼내 둡니다.</summary>
    private static string? WriteIcon()
    {
        try
        {
            if (Application.GetResourceStream(new Uri("pack://application:,,,/Assets/AgentMeter.png")) is not { } resource)
            {
                return null;
            }
            using var stream = resource.Stream;
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AgentMeter");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, "AgentMeter.png");
            if (!File.Exists(path) || new FileInfo(path).Length != stream.Length)
            {
                using var file = File.Create(path);
                stream.CopyTo(file);
            }
            return path;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Error("알림 아이콘을 저장하지 못했습니다", exception);
            return null;
        }
    }

    private static void Show(string xml)
    {
        var handles = new List<IntPtr>();
        try
        {
            var manager = Track(handles, GetActivationFactory(ManagerClass, IidToastNotificationManagerStatics));
            IntPtr notifier;
            using (var appId = new HString(AppUserModelId))
            {
                Check(Method<InOutMethod>(manager, CreateToastNotifierWithIdSlot)(manager, appId.Handle, out notifier), "CreateToastNotifier");
            }
            Track(handles, notifier);

            var document = Track(handles, ActivateInstance(XmlDocumentClass));
            var documentIo = Track(handles, QueryInterface(document, IidXmlDocumentIO));
            using (var content = new HString(xml))
            {
                Check(Method<InMethod>(documentIo, LoadXmlSlot)(documentIo, content.Handle), "LoadXml");
            }
            var xmlDocument = Track(handles, QueryInterface(document, IidXmlDocument));

            var factory = Track(handles, GetActivationFactory(NotificationClass, IidToastNotificationFactory));
            Check(Method<InOutMethod>(factory, CreateToastNotificationSlot)(factory, xmlDocument, out var toast), "CreateToastNotification");
            Track(handles, toast);

            LogIfDisabled(notifier);
            Check(Method<InMethod>(notifier, ShowSlot)(notifier, toast), "Show");
        }
        finally
        {
            foreach (var handle in handles)
            {
                Marshal.Release(handle);
            }
        }
    }

    /// <summary>Windows 설정에서 이 앱의 알림을 껐으면 알림이 조용히 사라지므로 로그에 남깁니다.</summary>
    private static void LogIfDisabled(IntPtr notifier)
    {
        if (Method<IntOutMethod>(notifier, GetSettingSlot)(notifier, out var setting) >= 0 && setting != 0)
        {
            Log.Info($"Windows 설정에서 Agent Meter 알림이 꺼져 있습니다(NotificationSetting={setting}).");
        }
    }

    private static T Method<T>(IntPtr instance, int slot) where T : Delegate
    {
        var vtable = Marshal.ReadIntPtr(instance);
        return Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(vtable, slot * IntPtr.Size));
    }

    private static IntPtr QueryInterface(IntPtr instance, Guid iid)
    {
        Check(Method<QueryInterfaceMethod>(instance, QueryInterfaceSlot)(instance, ref iid, out var result), "QueryInterface");
        return result;
    }

    private static IntPtr GetActivationFactory(string className, Guid iid)
    {
        using var name = new HString(className);
        Check(RoGetActivationFactory(name.Handle, ref iid, out var factory), $"RoGetActivationFactory({className})");
        return factory;
    }

    private static IntPtr ActivateInstance(string className)
    {
        using var name = new HString(className);
        Check(RoActivateInstance(name.Handle, out var instance), $"RoActivateInstance({className})");
        return instance;
    }

    private static IntPtr Track(List<IntPtr> handles, IntPtr handle)
    {
        if (handle != IntPtr.Zero)
        {
            handles.Add(handle);
        }
        return handle;
    }

    private static void Check(int hresult, string step)
    {
        if (hresult < 0)
        {
            throw new COMException($"{step} 실패", hresult);
        }
    }

    [DllImport("combase.dll", ExactSpelling = true)]
    private static extern int WindowsCreateString([MarshalAs(UnmanagedType.LPWStr)] string sourceString, uint length, out IntPtr hstring);

    [DllImport("combase.dll", ExactSpelling = true)]
    private static extern int WindowsDeleteString(IntPtr hstring);

    [DllImport("combase.dll", ExactSpelling = true)]
    private static extern int RoGetActivationFactory(IntPtr activatableClassId, ref Guid iid, out IntPtr factory);

    [DllImport("combase.dll", ExactSpelling = true)]
    private static extern int RoActivateInstance(IntPtr activatableClassId, out IntPtr instance);

    /// <summary>WinRT 문자열(HSTRING).</summary>
    private sealed class HString : IDisposable
    {
        private IntPtr _handle;

        public HString(string value) =>
            Check(WindowsCreateString(value, (uint)value.Length, out _handle), "WindowsCreateString");

        public IntPtr Handle => _handle;

        public void Dispose()
        {
            if (_handle != IntPtr.Zero)
            {
                WindowsDeleteString(_handle);
                _handle = IntPtr.Zero;
            }
        }
    }
}
