using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace PCMonitoring.src.UI.Wpf.Services
{
    public enum TrayNotificationKind
    {
        Info,
        Warning,
        Error
    }

    /// <summary>
    /// Native Shell_NotifyIcon tray icon service. Works in WPF without WinForms.
    /// </summary>
    public sealed class TrayIconService : IDisposable
    {
        private const int WM_APP = 0x8000;
        private const int WM_TRAYICON = WM_APP + 1;
        private const int WM_LBUTTONDBLCLK = 0x0203;
        private const int WM_RBUTTONUP = 0x0205;

        private const uint NIM_ADD = 0x00000000;
        private const uint NIM_MODIFY = 0x00000001;
        private const uint NIM_DELETE = 0x00000002;
        private const uint NIF_MESSAGE = 0x00000001;
        private const uint NIF_ICON = 0x00000002;
        private const uint NIF_TIP = 0x00000004;
        private const uint NIF_INFO = 0x00000010;

        private const uint NIIF_INFO = 0x00000001;
        private const uint NIIF_WARNING = 0x00000002;
        private const uint NIIF_ERROR = 0x00000003;

        private const uint IMAGE_ICON = 1;
        private const uint LR_LOADFROMFILE = 0x00000010;
        private const uint LR_DEFAULTSIZE = 0x00000040;

        private static readonly int TaskbarCreatedMessage = RegisterWindowMessage("TaskbarCreated");

        private readonly uint _id;
        private HwndSource? _source;
        private IntPtr _iconHandle;
        private bool _ownsIcon;
        private bool _visible;
        private string _tooltip = "PC-Monitoring";

        public event Action? RightClick;
        public event Action? LeftDoubleClick;

        public bool Visible => _visible;

        public TrayIconService()
        {
            _id = (uint)Math.Abs(Environment.ProcessId % 100000) + 1u;
        }

        public void Initialize(bool visible)
        {
            EnsureSource();
            LoadAppIcon();
            _visible = visible;
            ApplyAddOrModify(visible);
        }

        public void SetVisible(bool visible)
        {
            if (_visible == visible) return;
            _visible = visible;
            ApplyAddOrModify(visible);
        }

        public void SetTooltip(string text)
        {
            _tooltip = text ?? "PC-Monitoring";
            if (_visible) ApplyAddOrModify(true);
        }

        public void ShowBalloon(string title, string text, TrayNotificationKind kind)
        {
            if (!_visible || _source == null || _source.Handle == IntPtr.Zero) return;

            var data = CreateData();
            data.uFlags = NIF_INFO;
            data.szInfoTitle = Truncate(title, 63);
            data.szInfo = Truncate(text, 255);
            data.dwInfoFlags = kind switch
            {
                TrayNotificationKind.Warning => NIIF_WARNING,
                TrayNotificationKind.Error => NIIF_ERROR,
                _ => NIIF_INFO
            };
            data.uTimeoutOrVersion = 5000;
            Shell_NotifyIcon(NIM_MODIFY, ref data);
        }

        private void EnsureSource()
        {
            if (_source != null) return;

            var parameters = new HwndSourceParameters("PC-Monitoring.TrayHost")
            {
                Width = 0,
                Height = 0,
                WindowStyle = 0,
                ExtendedWindowStyle = 0,
                ParentWindow = IntPtr.Zero
            };
            _source = new HwndSource(parameters);
            _source.AddHook(WndProc);
        }

        private void LoadAppIcon()
        {
            if (_iconHandle != IntPtr.Zero) return;

            string iconPath = Path.Combine(AppContext.BaseDirectory, "resources", "assets", "app.ico");
            if (File.Exists(iconPath))
            {
                IntPtr h = LoadImage(IntPtr.Zero, iconPath, IMAGE_ICON, 0, 0, LR_LOADFROMFILE | LR_DEFAULTSIZE);
                if (h != IntPtr.Zero)
                {
                    _iconHandle = h;
                    _ownsIcon = true;
                    return;
                }
            }
            _iconHandle = LoadIcon(IntPtr.Zero, new IntPtr(32512)); // IDI_APPLICATION
            _ownsIcon = false;
        }

        private NOTIFYICONDATA CreateData()
        {
            return new NOTIFYICONDATA
            {
                cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATA>(),
                hWnd = _source?.Handle ?? IntPtr.Zero,
                uID = _id,
                szTip = Truncate(_tooltip, 127),
                szInfo = "",
                szInfoTitle = ""
            };
        }

        private void ApplyAddOrModify(bool add)
        {
            if (_source == null || _source.Handle == IntPtr.Zero)
                EnsureSource();
            if (_source == null || _source.Handle == IntPtr.Zero) return;

            if (!add)
            {
                var del = CreateData();
                Shell_NotifyIcon(NIM_DELETE, ref del);
                return;
            }

            var data = CreateData();
            data.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP;
            data.uCallbackMessage = WM_TRAYICON;
            data.hIcon = _iconHandle;
            if (!Shell_NotifyIcon(NIM_ADD, ref data))
            {
                Shell_NotifyIcon(NIM_MODIFY, ref data);
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_TRAYICON)
            {
                int evt = (int)(lParam.ToInt64() & 0xFFFF);
                if (evt == WM_RBUTTONUP)
                {
                    handled = true;
                    RightClick?.Invoke();
                }
                else if (evt == WM_LBUTTONDBLCLK)
                {
                    handled = true;
                    LeftDoubleClick?.Invoke();
                }
            }
            else if (TaskbarCreatedMessage != 0 && msg == TaskbarCreatedMessage)
            {
                // Explorer restarted: shell forgot our icon.
                if (_visible)
                {
                    var data = CreateData();
                    data.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP;
                    data.uCallbackMessage = WM_TRAYICON;
                    data.hIcon = _iconHandle;
                    Shell_NotifyIcon(NIM_ADD, ref data);
                }
                handled = true;
            }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            if (_source != null && _source.Handle != IntPtr.Zero)
            {
                var data = CreateData();
                Shell_NotifyIcon(NIM_DELETE, ref data);
            }
            _visible = false;
            if (_source != null)
            {
                _source.RemoveHook(WndProc);
                _source.Dispose();
                _source = null;
            }
            if (_ownsIcon && _iconHandle != IntPtr.Zero)
            {
                DestroyIcon(_iconHandle);
            }
            _iconHandle = IntPtr.Zero;
        }

        private static string Truncate(string? value, int maxLength)
        {
            if (string.IsNullOrEmpty(value)) return "";
            return value.Length <= maxLength ? value : value.Substring(0, maxLength);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct NOTIFYICONDATA
        {
            public uint cbSize;
            public IntPtr hWnd;
            public uint uID;
            public uint uFlags;
            public uint uCallbackMessage;
            public IntPtr hIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
            public uint dwState;
            public uint dwStateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
            public uint uTimeoutOrVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
            public uint dwInfoFlags;
            public Guid guidItem;
            public IntPtr hBalloonIcon;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern bool Shell_NotifyIcon(uint dwMessage, ref NOTIFYICONDATA lpData);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int RegisterWindowMessage(string lpString);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadImage(IntPtr hInst, string name, uint type, int cx, int cy, uint fuLoad);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr LoadIcon(IntPtr hInstance, IntPtr lpIconName);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);
    }
}
