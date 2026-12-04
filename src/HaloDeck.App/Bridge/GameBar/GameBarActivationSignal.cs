using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace HaloDeck.App.Bridge.GameBar;

/// <summary>
/// “第二个实例通知第一个实例去连接 Game Bar 小组件”的跨进程信号（命名自动重置事件）。
///
/// 场景：小组件打开时用 FullTrustProcessLauncher 拉起 HaloDeck.exe --gamebar。如果已有一个 HaloDeck.exe 在跑
/// （常见情况是开机自启任务以管理员身份运行），新实例只调用 <see cref="TrySignalExisting"/> 然后退出，
/// 已运行的实例收到 <see cref="Signaled"/> 后主动连接小组件的 AppService。
///
/// 安全考虑：
/// - 高完整性（提权）进程创建的内核对象默认 DACL 只给 SYSTEM / Administrators，且默认带 High 完整性标签，
///   中等完整性的新实例打不开。所以这里显式设置安全描述符：
///   * DACL（受保护，不继承）：SYSTEM、Administrators 完全控制；**仅当前登录用户 SID** 获得
///     SYNCHRONIZE | EVENT_MODIFY_STATE（只能“按一下”，不能改权限、不能改所有者）；没有 Everyone / 匿名。
///   * SACL 完整性标签：Medium + No-Write-Up，低完整性 / AppContainer 进程（包括小组件自身、浏览器沙箱）都无法置位。
/// - 事件不携带任何数据，被置位的唯一后果是 HaloDeck 尝试连接**同包**的 AppService（小组件端还会校验调用方包族名），
///   所以即使被同用户的其他中等完整性进程恶意置位，也只会触发一次无害的连接尝试。
/// - 名称放在 Local\（当前会话）命名空间，不同登录会话互不影响；预先抢注同名对象最多导致信号失效（DoS），不会提权。
/// </summary>
public sealed class GameBarActivationSignal : IDisposable
{
    public const string DefaultName = @"Local\AllyDeck.GameBar.Connect";

    private const uint EVENT_MODIFY_STATE = 0x0002;
    private const uint SYNCHRONIZE = 0x00100000;
    private const int ERROR_FILE_NOT_FOUND = 2;
    private const int ERROR_ALREADY_EXISTS = 183;
    private const uint SDDL_REVISION_1 = 1;

    private readonly EventWaitHandle _event;
    private readonly RegisteredWaitHandle _registration;
    private int _disposed;

    private GameBarActivationSignal(string name, EventWaitHandle evt, bool openedExisting)
    {
        Name = name;
        _event = evt;
        OpenedExisting = openedExisting;
        _registration = ThreadPool.RegisterWaitForSingleObject(
            _event,
            (_, timedOut) =>
            {
                if (timedOut || Volatile.Read(ref _disposed) != 0) return;
                try { Signaled?.Invoke(); } catch { }
            },
            null,
            Timeout.Infinite,
            executeOnlyOnce: false);
    }

    public string Name { get; }

    /// <summary>创建时同名对象已存在（被抢注或残留），仅用于诊断日志。</summary>
    public bool OpenedExisting { get; }

    /// <summary>有其他实例请求连接小组件（线程池线程触发）。</summary>
    public event Action? Signaled;

    /// <summary>
    /// 主实例调用：创建带跨完整性级别 DACL 的命名事件并开始监听。
    /// </summary>
    public static GameBarActivationSignal CreatePrimary(string name = DefaultName)
    {
        string sddl = BuildSecurityDescriptorSddl(CurrentUserSid());
        if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(sddl, SDDL_REVISION_1, out IntPtr sd, IntPtr.Zero))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "ConvertStringSecurityDescriptorToSecurityDescriptor failed");
        }

        try
        {
            var sa = new SECURITY_ATTRIBUTES
            {
                nLength = Marshal.SizeOf<SECURITY_ATTRIBUTES>(),
                lpSecurityDescriptor = sd,
                bInheritHandle = 0
            };
            SafeWaitHandle handle = CreateEventW(ref sa, bManualReset: false, bInitialState: false, name);
            int err = Marshal.GetLastWin32Error();
            if (handle.IsInvalid)
            {
                handle.Dispose();
                throw new Win32Exception(err, $"CreateEvent({name}) failed");
            }

            var evt = new EventWaitHandle(false, EventResetMode.AutoReset);
            evt.SafeWaitHandle.Dispose();
            evt.SafeWaitHandle = handle;
            return new GameBarActivationSignal(name, evt, openedExisting: err == ERROR_ALREADY_EXISTS);
        }
        finally
        {
            LocalFree(sd);
        }
    }

    /// <summary>
    /// 新实例调用：如果主实例存在就置位事件并返回 true；不存在（或无权限）返回 false。
    /// 只申请 EVENT_MODIFY_STATE，满足最小权限。
    /// </summary>
    public static bool TrySignalExisting(string name = DefaultName)
    {
        using SafeWaitHandle handle = OpenEventW(EVENT_MODIFY_STATE, false, name);
        if (handle.IsInvalid)
        {
            return false;
        }
        return SetEvent(handle);
    }

    /// <summary>
    /// 安全描述符（SDDL）：
    /// D:P            受保护 DACL，不从父对象继承
    /// (A;;GA;;;SY)   SYSTEM 完全控制
    /// (A;;GA;;;BA)   Administrators 完全控制（提权主实例自身）
    /// (A;;0x100002;;;&lt;user&gt;)  当前用户：SYNCHRONIZE | EVENT_MODIFY_STATE
    /// S:(ML;;NW;;;ME) 完整性标签 Medium，No-Write-Up：低于 Medium 的进程不能置位
    /// </summary>
    public static string BuildSecurityDescriptorSddl(string userSid)
    {
        if (string.IsNullOrWhiteSpace(userSid) || !userSid.StartsWith("S-1-", StringComparison.Ordinal))
        {
            throw new ArgumentException("invalid user SID", nameof(userSid));
        }
        uint userRights = SYNCHRONIZE | EVENT_MODIFY_STATE;
        return $"D:P(A;;GA;;;SY)(A;;GA;;;BA)(A;;0x{userRights:x};;;{userSid})S:(ML;;NW;;;ME)";
    }

    public static string CurrentUserSid()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.User?.Value ?? throw new InvalidOperationException("cannot resolve current user SID");
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        try
        {
            // 等线程池真正停止等待后再关句柄，保证 Dispose 返回后对象已销毁（新实例不会再“通知”到一个已退出的进程）
            using var unregistered = new ManualResetEvent(false);
            if (_registration.Unregister(unregistered))
            {
                unregistered.WaitOne(TimeSpan.FromSeconds(2));
            }
        }
        catch { }
        _event.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SECURITY_ATTRIBUTES
    {
        public int nLength;
        public IntPtr lpSecurityDescriptor;
        public int bInheritHandle;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    private static extern bool ConvertStringSecurityDescriptorToSecurityDescriptorW(
        string stringSecurityDescriptor, uint stringSdRevision, out IntPtr securityDescriptor, IntPtr securityDescriptorSize);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    private static extern SafeWaitHandle CreateEventW(ref SECURITY_ATTRIBUTES lpEventAttributes, bool bManualReset, bool bInitialState, string lpName);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    private static extern SafeWaitHandle OpenEventW(uint dwDesiredAccess, bool bInheritHandle, string lpName);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetEvent(SafeWaitHandle hEvent);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr hMem);
}
