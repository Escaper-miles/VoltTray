using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using VoltTray.Models;
using VoltTray.Services;
using VoltTray.Services.Native;
using VoltTray.UI;

namespace VoltTray
{
    public class AppController : IDisposable
    {
        private const int WM_DEVICECHANGE = 0x0219;
        private const int DBT_DEVICEARRIVAL = 0x8000;
        private const int DBT_DEVICEREMOVECOMPLETE = 0x8004;
        private const int DBT_DEVNODES_CHANGED = 0x0007;
        private const int DBT_DEVTYP_DEVICEINTERFACE = 5;
        private const uint DEVICE_NOTIFY_WINDOW_HANDLE = 0x00000000;

        private static readonly Guid GUID_DEVINTERFACE_HID = new Guid("4D1E55B2-F16F-11CF-88CB-001111000030");
        private static readonly Guid GUID_DEVINTERFACE_USB_DEVICE = new Guid("A5DCBF10-6530-11D2-901F-00C04FB951ED");

        private readonly AppSettings _settings;
        private readonly BatteryMonitorService _monitor;
        private readonly Dispatcher _dispatcher;

        private NotifyIcon _notifyIcon;
        private ContextMenuStrip _trayMenu;
        private ToolStripMenuItem _menuWidget;
        private ToolStripMenuItem _menuAutoStart;
        private Icon _currentTrayIcon;

        private TrayPopupWindow _popup;
        private FloatingWidgetWindow _floatingWidget;

        private DispatcherTimer _pollTimer;
        private DispatcherTimer _hotplugDebounceTimer;

        private HwndSource _messageHwnd;
        private IntPtr _hidNotifyHandle = IntPtr.Zero;
        private IntPtr _usbNotifyHandle = IntPtr.Zero;

        private EventWaitHandle _activateEvent;
        private Thread _activateListenerThread;
        private volatile bool _disposed = false;

        public AppController(AppSettings settings, EventWaitHandle activateEvent)
        {
            _settings = settings;
            _activateEvent = activateEvent;
            _dispatcher = System.Windows.Application.Current.Dispatcher;
            _monitor = new BatteryMonitorService(_settings);
            _monitor.SnapshotUpdated += OnSnapshotUpdated;
            _monitor.LowBatteryAlert += OnLowBatteryAlert;
        }

        public void Start(bool startMinimized)
        {
            // Sync auto-start toggle with real Registry state
            _settings.AutoStart = AutoStartService.IsAutoStartEnabled();
            _settings.Save();

            InitTrayIcon();
            InitWindows();
            InitDeviceHotplugListener();
            InitTimers();

            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

            if (_activateEvent != null)
            {
                _activateListenerThread = new Thread(ListenForSecondInstance);
                _activateListenerThread.IsBackground = true;
                _activateListenerThread.Start();
            }

            if (_settings.ShowFloatingWidget)
            {
                ShowFloatingWidget(true);
            }

            // Trigger initial async scan immediately
            TriggerRefresh();

            if (!startMinimized)
            {
                _popup.ShowAtTray(false);
            }
        }

        private void InitTrayIcon()
        {
            _trayMenu = new ContextMenuStrip();

            ToolStripMenuItem miOpen = new ToolStripMenuItem("打开外设电量面板");
            miOpen.Font = new Font(miOpen.Font, System.Drawing.FontStyle.Bold);
            miOpen.Click += delegate { _dispatcher.BeginInvoke(new Action(delegate { _popup.ShowAtTray(false); })); };
            _trayMenu.Items.Add(miOpen);

            ToolStripMenuItem miRefresh = new ToolStripMenuItem("立即扫描刷新");
            miRefresh.Click += delegate { _dispatcher.BeginInvoke(new Action(TriggerRefresh)); };
            _trayMenu.Items.Add(miRefresh);

            _trayMenu.Items.Add(new ToolStripSeparator());

            _menuWidget = new ToolStripMenuItem("桌面悬浮小组件");
            _menuWidget.Checked = _settings.ShowFloatingWidget;
            _menuWidget.Click += delegate
            {
                _dispatcher.BeginInvoke(new Action(delegate
                {
                    _settings.ShowFloatingWidget = !_settings.ShowFloatingWidget;
                    _settings.Save();
                    OnSettingsChanged();
                }));
            };
            _trayMenu.Items.Add(_menuWidget);

            _menuAutoStart = new ToolStripMenuItem("开机自启动");
            _menuAutoStart.Checked = AutoStartService.IsAutoStartEnabled();
            _menuAutoStart.Click += delegate
            {
                _dispatcher.BeginInvoke(new Action(delegate
                {
                    bool next = !AutoStartService.IsAutoStartEnabled();
                    AutoStartService.SetAutoStart(next);
                    _settings.AutoStart = AutoStartService.IsAutoStartEnabled();
                    _settings.Save();
                    OnSettingsChanged();
                }));
            };
            _trayMenu.Items.Add(_menuAutoStart);

            _trayMenu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem miSettings = new ToolStripMenuItem("偏好设置…");
            miSettings.Click += delegate { _dispatcher.BeginInvoke(new Action(delegate { _popup.ShowAtTray(true); })); };
            _trayMenu.Items.Add(miSettings);

            ToolStripMenuItem miExit = new ToolStripMenuItem("退出 VoltTray");
            miExit.Click += delegate { _dispatcher.BeginInvoke(new Action(RequestExit)); };
            _trayMenu.Items.Add(miExit);

            _trayMenu.Opening += delegate
            {
                _menuWidget.Checked = _settings.ShowFloatingWidget;
                _menuAutoStart.Checked = AutoStartService.IsAutoStartEnabled();
            };

            _notifyIcon = new NotifyIcon();
            _notifyIcon.ContextMenuStrip = _trayMenu;
            _notifyIcon.Text = "VoltTray 外设电量监控";
            _notifyIcon.MouseUp += OnTrayMouseUp;

            UpdateTrayVisual(null);
            _notifyIcon.Visible = true;
        }

        private void InitWindows()
        {
            _popup = new TrayPopupWindow(
                _settings,
                _monitor,
                OnSettingsChanged,
                TriggerRefresh,
                RequestExit);
        }

        private void InitTimers()
        {
            _pollTimer = new DispatcherTimer();
            _pollTimer.Interval = TimeSpan.FromSeconds(_settings.RefreshIntervalSeconds);
            _pollTimer.Tick += delegate { TriggerRefresh(); };
            _pollTimer.Start();

            _hotplugDebounceTimer = new DispatcherTimer();
            _hotplugDebounceTimer.Interval = TimeSpan.FromMilliseconds(1800);
            _hotplugDebounceTimer.Tick += delegate
            {
                _hotplugDebounceTimer.Stop();
                TriggerRefresh();
            };
        }

        private void InitDeviceHotplugListener()
        {
            try
            {
                HwndSourceParameters p = new HwndSourceParameters("VoltTray_DeviceListener");
                p.Width = 0;
                p.Height = 0;
                p.WindowStyle = 0;
                _messageHwnd = new HwndSource(p);
                _messageHwnd.AddHook(WndProc);

                _hidNotifyHandle = RegisterInterfaceNotification(_messageHwnd.Handle, GUID_DEVINTERFACE_HID);
                _usbNotifyHandle = RegisterInterfaceNotification(_messageHwnd.Handle, GUID_DEVINTERFACE_USB_DEVICE);
            }
            catch
            {
            }
        }

        private static IntPtr RegisterInterfaceNotification(IntPtr hwnd, Guid interfaceGuid)
        {
            HidNative.DEV_BROADCAST_DEVICEINTERFACE filter = new HidNative.DEV_BROADCAST_DEVICEINTERFACE();
            filter.dbcc_size = Marshal.SizeOf(typeof(HidNative.DEV_BROADCAST_DEVICEINTERFACE));
            filter.dbcc_devicetype = DBT_DEVTYP_DEVICEINTERFACE;
            filter.dbcc_classguid = interfaceGuid;

            IntPtr buffer = Marshal.AllocHGlobal(filter.dbcc_size);
            try
            {
                Marshal.StructureToPtr(filter, buffer, false);
                return HidNative.RegisterDeviceNotificationW(hwnd, buffer, DEVICE_NOTIFY_WINDOW_HANDLE);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_DEVICECHANGE)
            {
                int ev = wParam.ToInt32();
                if (ev == DBT_DEVICEARRIVAL || ev == DBT_DEVICEREMOVECOMPLETE || ev == DBT_DEVNODES_CHANGED)
                {
                    if (_hotplugDebounceTimer != null)
                    {
                        _hotplugDebounceTimer.Stop();
                        _hotplugDebounceTimer.Start();
                    }
                }
            }
            return IntPtr.Zero;
        }

        private void OnTrayMouseUp(object sender, System.Windows.Forms.MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;

            _dispatcher.BeginInvoke(new Action(delegate
            {
                // Avoid instant reopen if click just deactivated the popup moments ago
                if (_popup.IsVisible)
                {
                    _popup.Hide();
                    return;
                }
                if ((DateTime.UtcNow - _popup.LastDeactivatedUtc).TotalMilliseconds < 240)
                {
                    return;
                }
                _popup.ShowAtTray(false);
            }));
        }

        private void TriggerRefresh()
        {
            Task ignored = _monitor.RefreshAsync();
        }

        private void OnSnapshotUpdated(ScanSnapshot snapshot)
        {
            if (_disposed) return;
            _dispatcher.BeginInvoke(new Action(delegate
            {
                if (_disposed) return;
                UpdateTrayVisual(snapshot);
                if (_popup != null)
                {
                    _popup.UpdateSnapshot(snapshot);
                }
                if (_floatingWidget != null && _floatingWidget.IsVisible)
                {
                    _floatingWidget.UpdateSnapshot(snapshot);
                }
            }));
        }

        private void OnLowBatteryAlert(DeviceBatteryInfo dev)
        {
            if (_disposed || dev == null) return;
            _dispatcher.BeginInvoke(new Action(delegate
            {
                if (_disposed || _notifyIcon == null) return;
                try
                {
                    string title = "外设电量偏低";
                    string body = string.Format("{0} 当前剩余 {1}%，请及时充电。",
                        dev.EffectiveName,
                        dev.BatteryPercent.HasValue ? dev.BatteryPercent.Value : 0);
                    _notifyIcon.ShowBalloonTip(5000, title, body, ToolTipIcon.Warning);
                }
                catch
                {
                }
            }));
        }

        private void UpdateTrayVisual(ScanSnapshot snapshot)
        {
            if (_notifyIcon == null) return;
            try
            {
                DeviceBatteryInfo target = _monitor.SelectTrayDisplayDevice(snapshot);
                bool darkTaskbar = ThemeManager.IsTaskbarDark();
                Icon nextIcon = TrayIconRenderer.RenderTrayIcon(target, _settings.TrayIconMode, darkTaskbar);

                Icon oldIcon = _currentTrayIcon;
                _currentTrayIcon = nextIcon;
                _notifyIcon.Icon = nextIcon;
                if (oldIcon != null)
                {
                    oldIcon.Dispose();
                }

                _notifyIcon.Text = TrayIconRenderer.BuildTrayTooltip(snapshot);
            }
            catch
            {
            }
        }

        private void OnSettingsChanged()
        {
            if (_disposed) return;

            if (_pollTimer != null)
            {
                _pollTimer.Interval = TimeSpan.FromSeconds(_settings.RefreshIntervalSeconds);
            }

            if (_menuWidget != null) _menuWidget.Checked = _settings.ShowFloatingWidget;
            if (_menuAutoStart != null) _menuAutoStart.Checked = AutoStartService.IsAutoStartEnabled();

            ThemePalette palette = ThemeManager.Resolve(_settings.ThemeMode);
            if (_popup != null)
            {
                _popup.ApplyTheme(palette);
            }

            ShowFloatingWidget(_settings.ShowFloatingWidget);
            if (_floatingWidget != null)
            {
                _floatingWidget.SetTopMostState(_settings.WidgetTopMost);
                _floatingWidget.ApplyTheme(palette);
            }

            UpdateTrayVisual(_monitor.LatestSnapshot);
        }

        private void ShowFloatingWidget(bool show)
        {
            if (show)
            {
                if (_floatingWidget == null)
                {
                    _floatingWidget = new FloatingWidgetWindow(
                        _settings,
                        delegate { _popup.ShowAtTray(false); },
                        TriggerRefresh,
                        delegate
                        {
                            _settings.ShowFloatingWidget = false;
                            _settings.Save();
                            OnSettingsChanged();
                        });
                }
                _floatingWidget.UpdateSnapshot(_monitor.LatestSnapshot);
                if (!_floatingWidget.IsVisible)
                {
                    _floatingWidget.Show();
                }
            }
            else
            {
                if (_floatingWidget != null && _floatingWidget.IsVisible)
                {
                    _floatingWidget.Hide();
                }
            }
        }

        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume)
            {
                _dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_hotplugDebounceTimer != null)
                    {
                        _hotplugDebounceTimer.Stop();
                        _hotplugDebounceTimer.Interval = TimeSpan.FromSeconds(3);
                        _hotplugDebounceTimer.Start();
                    }
                }));
            }
        }

        private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category == UserPreferenceCategory.General)
            {
                _dispatcher.BeginInvoke(new Action(OnSettingsChanged));
            }
        }

        private void ListenForSecondInstance()
        {
            while (!_disposed && _activateEvent != null)
            {
                try
                {
                    if (_activateEvent.WaitOne(1000))
                    {
                        if (_disposed) break;
                        _dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (_popup != null)
                            {
                                _popup.ShowAtTray(false);
                            }
                        }));
                    }
                }
                catch
                {
                    break;
                }
            }
        }

        private void RequestExit()
        {
            Dispose();
            if (System.Windows.Application.Current != null)
            {
                System.Windows.Application.Current.Shutdown();
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            try { SystemEvents.PowerModeChanged -= OnPowerModeChanged; } catch { }
            try { SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged; } catch { }

            if (_pollTimer != null) _pollTimer.Stop();
            if (_hotplugDebounceTimer != null) _hotplugDebounceTimer.Stop();

            if (_hidNotifyHandle != IntPtr.Zero)
            {
                HidNative.UnregisterDeviceNotification(_hidNotifyHandle);
                _hidNotifyHandle = IntPtr.Zero;
            }
            if (_usbNotifyHandle != IntPtr.Zero)
            {
                HidNative.UnregisterDeviceNotification(_usbNotifyHandle);
                _usbNotifyHandle = IntPtr.Zero;
            }
            if (_messageHwnd != null)
            {
                _messageHwnd.Dispose();
                _messageHwnd = null;
            }

            if (_floatingWidget != null)
            {
                try { _floatingWidget.Close(); } catch { }
                _floatingWidget = null;
            }
            if (_popup != null)
            {
                try { _popup.Close(); } catch { }
                _popup = null;
            }

            if (_notifyIcon != null)
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
                _notifyIcon = null;
            }
            if (_currentTrayIcon != null)
            {
                _currentTrayIcon.Dispose();
                _currentTrayIcon = null;
            }
            if (_trayMenu != null)
            {
                _trayMenu.Dispose();
                _trayMenu = null;
            }
        }
    }
}
