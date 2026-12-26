using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using VoltTray.Models;
using VoltTray.Services;

namespace VoltTray.UI
{
    public class TrayPopupWindow : Window
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        private readonly AppSettings _settings;
        private readonly BatteryMonitorService _monitor;
        private readonly Action _onSettingsChanged;
        private readonly Action _onRequestRefresh;
        private readonly Action _onRequestExit;

        private ThemePalette _palette;
        private ScanSnapshot _snapshot;
        private string _activeFilter = "All"; // "All", "USB", "BT"
        private bool _inSettingsView = false;
        private bool _isPinned = false;
        private bool _diagnosticsExpanded = false;
        private bool _suppressDeactivate = false;
        private DateTime _lastDeactivatedUtc = DateTime.MinValue;
        private string _renamingDeviceId = null;

        private Border _rootBorder;
        private Border _headerDivider;
        private Border _footerDivider;
        private TextBlock _headerTitle;
        private Border _countBadge;
        private TextBlock _countBadgeText;
        private Button _btnRefresh;
        private Button _btnWidget;
        private Button _btnPin;
        private Button _btnSettings;
        private Grid _bodyHost;
        private TextBlock _footerStatus;
        private TextBlock _footerOffline;
        private Button _btnExit;
        private TextBlock _toastBanner;
        private Border _toastBorder;

        public DateTime LastDeactivatedUtc { get { return _lastDeactivatedUtc; } }

        public TrayPopupWindow(
            AppSettings settings,
            BatteryMonitorService monitor,
            Action onSettingsChanged,
            Action onRequestRefresh,
            Action onRequestExit)
        {
            _settings = settings;
            _monitor = monitor;
            _onSettingsChanged = onSettingsChanged;
            _onRequestRefresh = onRequestRefresh;
            _onRequestExit = onRequestExit;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            Width = 396;
            Height = 520;
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");

            SourceInitialized += OnSourceInitialized;
            Deactivated += OnWindowDeactivated;
            PreviewKeyDown += OnPreviewKeyDown;

            BuildShell();
            ApplyTheme(ThemeManager.Resolve(_settings.ThemeMode));
            RenderBody();
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_TOOLWINDOW);
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                if (_renamingDeviceId != null)
                {
                    _renamingDeviceId = null;
                    RenderBody();
                }
                else if (_inSettingsView)
                {
                    _inSettingsView = false;
                    RenderBody();
                }
                else
                {
                    Hide();
                }
            }
        }

        private void OnWindowDeactivated(object sender, EventArgs e)
        {
            _lastDeactivatedUtc = DateTime.UtcNow;
            if (!_isPinned && !_suppressDeactivate)
            {
                Hide();
            }
        }

        public void ShowAtTray(bool openSettingsDirectly)
        {
            _inSettingsView = openSettingsDirectly;
            _renamingDeviceId = null;
            RenderBody();
            PositionNearTray(false);

            if (!IsVisible)
            {
                Show();
            }
            Activate();
            Focus();
        }

        public void PositionNearTray(bool forceResetToTray)
        {
            try
            {
                System.Drawing.Point cursor = System.Windows.Forms.Cursor.Position;
                System.Windows.Forms.Screen screen = System.Windows.Forms.Screen.FromPoint(cursor);
                System.Drawing.Rectangle wa = screen.WorkingArea;

                double dpiX = 1.0;
                double dpiY = 1.0;
                PresentationSource src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null)
                {
                    dpiX = src.CompositionTarget.TransformToDevice.M11;
                    dpiY = src.CompositionTarget.TransformToDevice.M22;
                }
                else
                {
                    using (System.Drawing.Graphics g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero))
                    {
                        dpiX = g.DpiX / 96.0;
                        dpiY = g.DpiY / 96.0;
                    }
                }

                double workLeft = wa.Left / dpiX;
                double workTop = wa.Top / dpiY;
                double workRight = wa.Right / dpiX;
                double workBottom = wa.Bottom / dpiY;

                double maxH = Math.Max(340, Math.Min(560, (workBottom - workTop) - 24));
                Height = maxH;

                if (!forceResetToTray && _settings.HasCustomPopupPosition)
                {
                    double minX = SystemParameters.VirtualScreenLeft - Width + 80;
                    double maxX = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 80;
                    double minY = SystemParameters.VirtualScreenTop;
                    double maxY = SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 60;

                    if (_settings.PopupLeft >= minX && _settings.PopupLeft <= maxX &&
                        _settings.PopupTop >= minY && _settings.PopupTop <= maxY)
                    {
                        Left = _settings.PopupLeft;
                        Top = _settings.PopupTop;
                        return;
                    }
                }

                double targetLeft = workRight - Width - 8;
                double targetTop = workBottom - Height - 8;

                if (targetLeft < workLeft + 8) targetLeft = workLeft + 8;
                if (targetTop < workTop + 8) targetTop = workTop + 8;

                Left = targetLeft;
                Top = targetTop;
            }
            catch
            {
                Rect wa = SystemParameters.WorkArea;
                Left = wa.Right - Width - 10;
                Top = wa.Bottom - Height - 10;
            }
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette;
            _rootBorder.Background = palette.WindowBackground;
            _rootBorder.BorderBrush = palette.WindowBorder;
            _headerTitle.Foreground = palette.TextPrimary;
            _countBadge.Background = palette.PillBackground;
            _countBadgeText.Foreground = palette.TextSecondary;
            _headerDivider.Background = palette.Divider;
            _footerDivider.Background = palette.Divider;
            _footerStatus.Foreground = palette.TextMuted;
            _footerOffline.Foreground = palette.Emerald;
            _btnExit.Foreground = palette.TextMuted;
            _toastBorder.Background = palette.CardBackground;
            _toastBorder.BorderBrush = palette.AccentPrimary;
            _toastBanner.Foreground = palette.TextPrimary;

            UpdateHeaderButtonsVisual();
            RenderBody();
        }

        public void UpdateSnapshot(ScanSnapshot snapshot)
        {
            _snapshot = snapshot;
            if (_snapshot != null)
            {
                _footerStatus.Text = string.Format("更新于 {0}", _snapshot.Timestamp.ToString("HH:mm:ss"));
                int count = _snapshot.Devices != null ? _snapshot.Devices.Count : 0;
                _countBadgeText.Text = string.Format("{0} 台", count);
            }
            if (!_inSettingsView && _renamingDeviceId == null)
            {
                RenderBody();
            }
        }

        public void ShowInlineToast(string message)
        {
            _toastBanner.Text = message;
            _toastBorder.Visibility = Visibility.Visible;

            System.Windows.Threading.DispatcherTimer t = new System.Windows.Threading.DispatcherTimer();
            t.Interval = TimeSpan.FromSeconds(2.4);
            t.Tick += delegate
            {
                t.Stop();
                _toastBorder.Visibility = Visibility.Collapsed;
            };
            t.Start();
        }

        private void BuildShell()
        {
            Grid outer = new Grid();
            outer.Margin = new Thickness(10);

            _rootBorder = new Border();
            _rootBorder.CornerRadius = new CornerRadius(14);
            _rootBorder.BorderThickness = new Thickness(1);
            _rootBorder.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 22,
                ShadowDepth = 4,
                Opacity = 0.34
            };

            DockPanel layout = new DockPanel();
            layout.LastChildFill = true;

            // 1. Header (draggable title bar; double-click snaps back to taskbar tray corner)
            StackPanel headerWrap = new StackPanel();
            DockPanel.SetDock(headerWrap, Dock.Top);

            Border headerHitArea = new Border();
            headerHitArea.Padding = new Thickness(16, 14, 14, 12);
            headerHitArea.Background = Brushes.Transparent;
            headerHitArea.Cursor = Cursors.SizeAll;
            headerHitArea.ToolTip = "按住标题栏可拖动窗口 · 双击复位到托盘角落";
            headerHitArea.MouseLeftButtonDown += OnHeaderMouseLeftButtonDown;

            DockPanel headerBar = new DockPanel();
            headerBar.LastChildFill = true;

            StackPanel rightBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(rightBtns, Dock.Right);

            _btnRefresh = CreateIconButton("立即扫描刷新", delegate
            {
                if (_onRequestRefresh != null) _onRequestRefresh();
                ShowInlineToast("正在扫描 USB 与蓝牙外设电量…");
            });
            _btnWidget = CreateIconButton("切换桌面悬浮小组件", delegate
            {
                _settings.ShowFloatingWidget = !_settings.ShowFloatingWidget;
                _settings.Save();
                UpdateHeaderButtonsVisual();
                if (_onSettingsChanged != null) _onSettingsChanged();
                ShowInlineToast(_settings.ShowFloatingWidget ? "已开启桌面悬浮小组件" : "已关闭桌面悬浮小组件");
            });
            _btnPin = CreateIconButton("固定弹窗不自动收起", delegate
            {
                _isPinned = !_isPinned;
                UpdateHeaderButtonsVisual();
                ShowInlineToast(_isPinned ? "弹窗已固定" : "已取消固定");
            });
            _btnSettings = CreateIconButton("设置", delegate
            {
                _inSettingsView = !_inSettingsView;
                _renamingDeviceId = null;
                UpdateHeaderButtonsVisual();
                RenderBody();
            });

            rightBtns.Children.Add(_btnRefresh);
            rightBtns.Children.Add(_btnWidget);
            rightBtns.Children.Add(_btnPin);
            rightBtns.Children.Add(_btnSettings);
            headerBar.Children.Add(rightBtns);

            StackPanel titleLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _headerTitle = new TextBlock
            {
                Text = "外设电量监控",
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            titleLeft.Children.Add(_headerTitle);

            _countBadge = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _countBadgeText = new TextBlock
            {
                Text = "0 台",
                FontSize = 11,
                FontWeight = FontWeights.Medium
            };
            _countBadge.Child = _countBadgeText;
            titleLeft.Children.Add(_countBadge);

            headerBar.Children.Add(titleLeft);
            headerHitArea.Child = headerBar;
            headerWrap.Children.Add(headerHitArea);

            _headerDivider = new Border { Height = 1 };
            headerWrap.Children.Add(_headerDivider);
            layout.Children.Add(headerWrap);

            // 2. Footer
            StackPanel footerWrap = new StackPanel();
            DockPanel.SetDock(footerWrap, Dock.Bottom);

            _footerDivider = new Border { Height = 1 };
            footerWrap.Children.Add(_footerDivider);

            DockPanel footerBar = new DockPanel();
            footerBar.Margin = new Thickness(16, 9, 14, 10);
            footerBar.LastChildFill = true;

            _btnExit = new Button
            {
                Content = "退出",
                FontSize = 11.5,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Padding = new Thickness(6, 2, 6, 2),
                VerticalAlignment = VerticalAlignment.Center
            };
            _btnExit.Template = CreateFlatButtonTemplate(6);
            _btnExit.Click += delegate { if (_onRequestExit != null) _onRequestExit(); };
            DockPanel.SetDock(_btnExit, Dock.Right);
            footerBar.Children.Add(_btnExit);

            StackPanel footerLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _footerOffline = new TextBlock
            {
                Text = "● 纯本地离线",
                FontSize = 11,
                FontWeight = FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center
            };
            _footerStatus = new TextBlock
            {
                Text = "正在初始化…",
                FontSize = 11,
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            footerLeft.Children.Add(_footerOffline);
            footerLeft.Children.Add(_footerStatus);
            footerBar.Children.Add(footerLeft);

            footerWrap.Children.Add(footerBar);
            layout.Children.Add(footerWrap);

            // 3. Body + overlay toast
            Grid centerArea = new Grid();
            _bodyHost = new Grid();
            centerArea.Children.Add(_bodyHost);

            _toastBorder = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 6, 12, 6),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(14, 0, 14, 10),
                Visibility = Visibility.Collapsed
            };
            _toastBanner = new TextBlock { FontSize = 11.5 };
            _toastBorder.Child = _toastBanner;
            centerArea.Children.Add(_toastBorder);

            layout.Children.Add(centerArea);

            _rootBorder.Child = layout;
            outer.Children.Add(_rootBorder);
            Content = outer;
        }

        private void OnHeaderMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                _settings.HasCustomPopupPosition = false;
                _settings.PopupLeft = -1;
                _settings.PopupTop = -1;
                _settings.Save();
                PositionNearTray(true);
                ShowInlineToast("已复位到任务栏托盘位置");
                return;
            }

            if (e.LeftButton == MouseButtonState.Pressed)
            {
                try
                {
                    DragMove();
                    _settings.HasCustomPopupPosition = true;
                    _settings.PopupLeft = Left;
                    _settings.PopupTop = Top;
                    _settings.Save();
                }
                catch
                {
                }
            }
        }

        private void UpdateHeaderButtonsVisual()
        {
            if (_palette == null) return;
            _btnRefresh.Content = IconPaths.CreateIcon(IconPaths.Refresh, _palette.TextSecondary, 14, 1.9);
            _btnWidget.Content = IconPaths.CreateIcon(IconPaths.Widget,
                _settings.ShowFloatingWidget ? _palette.AccentPrimary : _palette.TextSecondary, 14, 1.9);
            _btnWidget.Background = _settings.ShowFloatingWidget ? _palette.PillBackground : Brushes.Transparent;

            _btnPin.Content = IconPaths.CreateIcon(IconPaths.Pin,
                _isPinned ? _palette.AccentPrimary : _palette.TextSecondary, 14, 1.9);
            _btnPin.Background = _isPinned ? _palette.PillBackground : Brushes.Transparent;

            _btnSettings.Content = IconPaths.CreateIcon(_inSettingsView ? IconPaths.Back : IconPaths.Settings,
                _inSettingsView ? _palette.AccentPrimary : _palette.TextSecondary, 14, 1.9);
            _btnSettings.Background = _inSettingsView ? _palette.PillBackground : Brushes.Transparent;

            _headerTitle.Text = _inSettingsView ? "偏好设置" : "外设电量监控";
            _countBadge.Visibility = _inSettingsView ? Visibility.Collapsed : Visibility.Visible;
        }

        private Button CreateIconButton(string tooltip, Action onClick)
        {
            Button btn = new Button
            {
                Width = 28,
                Height = 28,
                Margin = new Thickness(4, 0, 0, 0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                ToolTip = tooltip,
                Template = CreateFlatButtonTemplate(7)
            };
            btn.Click += delegate { onClick(); };
            return btn;
        }

        private static ControlTemplate CreateFlatButtonTemplate(double radius)
        {
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory borderFactory = new FrameworkElementFactory(typeof(Border));
            borderFactory.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            borderFactory.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            borderFactory.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            borderFactory.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            borderFactory.AppendChild(cp);

            tpl.VisualTree = borderFactory;
            return tpl;
        }

        private void RenderBody()
        {
            if (_palette == null) return;
            UpdateHeaderButtonsVisual();
            _bodyHost.Children.Clear();

            if (_inSettingsView)
            {
                _bodyHost.Children.Add(BuildSettingsView());
            }
            else
            {
                _bodyHost.Children.Add(BuildDevicesView());
            }
        }

        private UIElement BuildDevicesView()
        {
            DockPanel container = new DockPanel();
            container.LastChildFill = true;

            // Filter bar
            StackPanel filterBar = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(16, 10, 16, 6)
            };
            DockPanel.SetDock(filterBar, Dock.Top);

            List<DeviceBatteryInfo> allDevices = (_snapshot != null && _snapshot.Devices != null)
                ? _snapshot.Devices
                : new List<DeviceBatteryInfo>();

            int usbCount = 0;
            int btCount = 0;
            for (int i = 0; i < allDevices.Count; i++)
            {
                if (allDevices[i].IsUsbFamily) usbCount++;
                if (allDevices[i].IsBluetoothFamily) btCount++;
            }

            filterBar.Children.Add(CreateFilterPill("All", string.Format("全部 ({0})", allDevices.Count)));
            filterBar.Children.Add(CreateFilterPill("USB", string.Format("USB 2.0 ({0})", usbCount)));
            filterBar.Children.Add(CreateFilterPill("BT", string.Format("蓝牙 ({0})", btCount)));
            container.Children.Add(filterBar);

            ScrollViewer scroller = CreateModernScrollViewer(new Thickness(16, 4, 14, 12));

            StackPanel stack = new StackPanel();

            List<DeviceBatteryInfo> filtered = new List<DeviceBatteryInfo>();
            for (int i = 0; i < allDevices.Count; i++)
            {
                DeviceBatteryInfo d = allDevices[i];
                if (_activeFilter == "USB" && !d.IsUsbFamily) continue;
                if (_activeFilter == "BT" && !d.IsBluetoothFamily) continue;
                filtered.Add(d);
            }

            if (filtered.Count == 0)
            {
                stack.Children.Add(BuildEmptyStateCard(allDevices.Count > 0));
            }
            else
            {
                for (int i = 0; i < filtered.Count; i++)
                {
                    stack.Children.Add(BuildDeviceCard(filtered[i]));
                }
            }

            // Diagnostics / discovered non-battery devices collapsible section
            List<DiscoveredPeripheralInfo> discovered = (_snapshot != null && _snapshot.DiscoveredPeripherals != null)
                ? _snapshot.DiscoveredPeripherals
                : new List<DiscoveredPeripheralInfo>();

            stack.Children.Add(BuildDiagnosticsSection(discovered));

            scroller.Content = stack;
            container.Children.Add(scroller);
            return container;
        }

        private Button CreateFilterPill(string key, string label)
        {
            bool active = string.Equals(_activeFilter, key, StringComparison.OrdinalIgnoreCase);
            Button btn = new Button
            {
                Content = label,
                FontSize = 11.5,
                FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = active ? _palette.PillActiveForeground : _palette.TextSecondary,
                Background = active ? _palette.PillActiveBackground : _palette.PillBackground,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(11, 4, 11, 4),
                Margin = new Thickness(0, 0, 7, 0),
                Cursor = Cursors.Hand,
                Template = CreateFlatButtonTemplate(12)
            };
            btn.Click += delegate
            {
                _activeFilter = key;
                RenderBody();
            };
            return btn;
        }

        private UIElement BuildDeviceCard(DeviceBatteryInfo dev)
        {
            SolidColorBrush accent = ThemeManager.GetBatteryBrush(_palette, dev.BatteryPercent, dev.IsCharging);
            int pct = dev.BatteryPercent.HasValue ? dev.BatteryPercent.Value : 0;
            bool isCharging = dev.IsCharging.HasValue && dev.IsCharging.Value;
            bool isPinnedToTray = _settings.TrayIconMode == "Pinned" &&
                                  string.Equals(_settings.PinnedDeviceId, dev.Id, StringComparison.OrdinalIgnoreCase);

            Border card = new Border
            {
                Background = _palette.CardBackground,
                BorderBrush = _palette.CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(12, 11, 12, 11),
                Margin = new Thickness(0, 0, 0, 9),
                Cursor = Cursors.Arrow,
                ToolTip = "右键点击可固定到托盘、重命名或隐藏设备"
            };

            card.MouseEnter += delegate { card.Background = _palette.CardHoverBackground; };
            card.MouseLeave += delegate { card.Background = _palette.CardBackground; };

            // Context menu for rename / pin to tray / hide
            ContextMenu cm = new ContextMenu();
            cm.Opened += delegate { _suppressDeactivate = true; };
            cm.Closed += delegate { _suppressDeactivate = false; };

            MenuItem miPin = new MenuItem
            {
                Header = isPinnedToTray ? "取消托盘固定显示" : "在托盘图标固定显示此设备电量"
            };
            miPin.Click += delegate
            {
                if (isPinnedToTray)
                {
                    _settings.TrayIconMode = "Lowest";
                    _settings.PinnedDeviceId = string.Empty;
                }
                else
                {
                    _settings.TrayIconMode = "Pinned";
                    _settings.PinnedDeviceId = dev.Id;
                }
                _settings.Save();
                if (_onSettingsChanged != null) _onSettingsChanged();
                RenderBody();
                ShowInlineToast(isPinnedToTray ? "托盘已恢复显示最低电量设备" : ("托盘已固定追踪: " + dev.EffectiveName));
            };
            cm.Items.Add(miPin);

            MenuItem miRename = new MenuItem { Header = "重命名设备…" };
            miRename.Click += delegate
            {
                _renamingDeviceId = dev.Id;
                RenderBody();
            };
            cm.Items.Add(miRename);

            MenuItem miHide = new MenuItem { Header = "隐藏此设备" };
            miHide.Click += delegate
            {
                _settings.HideDevice(dev.Id);
                _settings.Save();
                if (_onSettingsChanged != null) _onSettingsChanged();
                if (_onRequestRefresh != null) _onRequestRefresh();
                ShowInlineToast("已隐藏 " + dev.EffectiveName + "（可在设置中恢复）");
            };
            cm.Items.Add(miHide);
            card.ContextMenu = cm;

            StackPanel content = new StackPanel();

            // Top row: Icon + Name/Badges + Big Percentage
            DockPanel topRow = new DockPanel { LastChildFill = true };

            // Right percentage block
            StackPanel pctBlock = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };
            DockPanel.SetDock(pctBlock, Dock.Right);

            StackPanel pctLine = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            if (isCharging)
            {
                UIElement bolt = IconPaths.CreateIcon(IconPaths.Bolt, accent, 14, 2.0);
                pctLine.Children.Add(bolt);
            }
            TextBlock pctNum = new TextBlock
            {
                Text = pct + "%",
                FontSize = 20,
                FontWeight = FontWeights.Bold,
                Foreground = accent,
                Margin = new Thickness(isCharging ? 2 : 0, 0, 0, 0)
            };
            pctLine.Children.Add(pctNum);
            pctBlock.Children.Add(pctLine);

            TextBlock statusLabel = new TextBlock
            {
                Text = dev.BatteryStatusText,
                FontSize = 10.5,
                Foreground = _palette.TextMuted,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            pctBlock.Children.Add(statusLabel);
            topRow.Children.Add(pctBlock);

            // Left icon badge
            Border iconCircle = new Border
            {
                Width = 36,
                Height = 36,
                CornerRadius = new CornerRadius(10),
                Background = _palette.SubtleSurface,
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            iconCircle.Child = IconPaths.CreateIcon(IconPaths.GetCategoryPath(dev.Category), accent, 18, 1.8);
            DockPanel.SetDock(iconCircle, Dock.Left);
            topRow.Children.Add(iconCircle);

            // Middle title + pills
            StackPanel infoCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

            if (string.Equals(_renamingDeviceId, dev.Id, StringComparison.OrdinalIgnoreCase))
            {
                StackPanel renameRow = new StackPanel { Orientation = Orientation.Horizontal };
                TextBox box = new TextBox
                {
                    Text = dev.EffectiveName,
                    Width = 148,
                    FontSize = 12,
                    Padding = new Thickness(5, 2, 5, 2),
                    Background = _palette.SubtleSurface,
                    Foreground = _palette.TextPrimary,
                    BorderBrush = _palette.AccentPrimary,
                    CaretBrush = _palette.TextPrimary
                };
                Button okBtn = new Button
                {
                    Content = "保存",
                    FontSize = 11,
                    Padding = new Thickness(7, 2, 7, 2),
                    Margin = new Thickness(5, 0, 0, 0),
                    Background = _palette.AccentPrimary,
                    Foreground = _palette.PillActiveForeground,
                    BorderThickness = new Thickness(0),
                    Cursor = Cursors.Hand,
                    Template = CreateFlatButtonTemplate(5)
                };
                Action commitRename = delegate
                {
                    _settings.SetCustomName(dev.Id, box.Text);
                    _settings.Save();
                    dev.DisplayName = box.Text.Trim();
                    _renamingDeviceId = null;
                    if (_onSettingsChanged != null) _onSettingsChanged();
                    RenderBody();
                };
                okBtn.Click += delegate { commitRename(); };
                box.KeyDown += delegate(object s, KeyEventArgs ke)
                {
                    if (ke.Key == Key.Enter) commitRename();
                };
                renameRow.Children.Add(box);
                renameRow.Children.Add(okBtn);
                infoCol.Children.Add(renameRow);
            }
            else
            {
                TextBlock nameText = new TextBlock
                {
                    Text = dev.EffectiveName,
                    FontSize = 13.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = _palette.TextPrimary,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                infoCol.Children.Add(nameText);
            }

            StackPanel tagRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
            tagRow.Children.Add(CreateMiniTag(dev.TransportLabel, _palette.PillBackground, _palette.TextSecondary));
            if (isPinnedToTray)
            {
                tagRow.Children.Add(CreateMiniTag("托盘固定", _palette.PillBackground, _palette.AccentPrimary));
            }
            if (dev.VoltageMv.HasValue)
            {
                tagRow.Children.Add(CreateMiniTag(string.Format("{0:0.00}V", dev.VoltageMv.Value / 1000.0), _palette.PillBackground, _palette.TextMuted));
            }
            infoCol.Children.Add(tagRow);

            topRow.Children.Add(infoCol);
            content.Children.Add(topRow);

            // Progress bar
            Grid barGrid = new Grid { Height = 6, Margin = new Thickness(0, 10, 0, 6) };
            Border track = new Border { Background = _palette.ProgressTrack, CornerRadius = new CornerRadius(3) };
            Border fill = new Border
            {
                Background = accent,
                CornerRadius = new CornerRadius(3),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            barGrid.SizeChanged += delegate
            {
                double w = barGrid.ActualWidth;
                if (w > 0)
                {
                    fill.Width = Math.Max(pct > 0 ? 6 : 0, w * pct / 100.0);
                }
            };
            barGrid.Children.Add(track);
            barGrid.Children.Add(fill);
            content.Children.Add(barGrid);

            // Bottom subtle protocol & hardware line
            DockPanel metaRow = new DockPanel();
            TextBlock hwText = new TextBlock
            {
                Text = dev.HardwareSummary,
                FontSize = 10.5,
                Foreground = _palette.TextMuted,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            DockPanel.SetDock(hwText, Dock.Right);
            metaRow.Children.Add(hwText);

            TextBlock protoText = new TextBlock
            {
                Text = dev.ProtocolName,
                FontSize = 10.5,
                Foreground = _palette.TextMuted,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 8, 0)
            };
            metaRow.Children.Add(protoText);
            content.Children.Add(metaRow);

            card.Child = content;
            return card;
        }

        private Border CreateMiniTag(string text, Brush bg, Brush fg)
        {
            Border b = new Border
            {
                Background = bg,
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(6, 1.5, 6, 1.5),
                Margin = new Thickness(0, 0, 5, 0)
            };
            b.Child = new TextBlock
            {
                Text = text,
                FontSize = 10,
                Foreground = fg,
                FontWeight = FontWeights.Medium
            };
            return b;
        }

        private UIElement BuildEmptyStateCard(bool filteredOut)
        {
            Border card = new Border
            {
                Background = _palette.CardBackground,
                BorderBrush = _palette.CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(16, 20, 16, 18),
                Margin = new Thickness(0, 4, 0, 10)
            };

            StackPanel sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            UIElement ico = IconPaths.CreateIcon(IconPaths.GenericDevice, _palette.TextMuted, 32, 1.6);
            sp.Children.Add(ico);

            TextBlock title = new TextBlock
            {
                Text = filteredOut ? "当前筛选分类下暂无外设" : "暂未检测到上报电量的外设",
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = _palette.TextPrimary,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 10, 0, 6)
            };
            sp.Children.Add(title);

            TextBlock desc = new TextBlock
            {
                Text = filteredOut
                    ? "可以切换回“全部”查看已连接的外设。"
                    : "已自动监测蓝牙 (PnP / BLE GATT) 与 USB 2.0 (HID / Logitech / Razer / 手柄)。\n若您的 2.4G 接收器使用小众厂商私有协议，可展开下方“设备诊断”查看 VID/PID。",
                FontSize = 11.5,
                Foreground = _palette.TextSecondary,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            sp.Children.Add(desc);

            if (!filteredOut && !_settings.ShowSystemBattery)
            {
                Button tryLaptop = new Button
                {
                    Content = "开启本机电池显示（用于预览/笔记本）",
                    FontSize = 11.5,
                    Foreground = _palette.AccentPrimary,
                    Background = _palette.PillBackground,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(12, 6, 12, 6),
                    Margin = new Thickness(0, 12, 0, 0),
                    Cursor = Cursors.Hand,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Template = CreateFlatButtonTemplate(8)
                };
                tryLaptop.Click += delegate
                {
                    _settings.ShowSystemBattery = true;
                    _settings.Save();
                    if (_onSettingsChanged != null) _onSettingsChanged();
                    if (_onRequestRefresh != null) _onRequestRefresh();
                };
                sp.Children.Add(tryLaptop);
            }

            card.Child = sp;
            return card;
        }

        private UIElement BuildDiagnosticsSection(List<DiscoveredPeripheralInfo> discovered)
        {
            Border box = new Border
            {
                Background = _palette.SubtleSurface,
                BorderBrush = _palette.CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(11, 8, 11, 8),
                Margin = new Thickness(0, 4, 0, 4)
            };

            StackPanel sp = new StackPanel();

            DockPanel header = new DockPanel { Cursor = Cursors.Hand };
            TextBlock chevron = new TextBlock
            {
                Text = _diagnosticsExpanded ? "▾" : "▸",
                FontSize = 12,
                Foreground = _palette.TextMuted,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(chevron, Dock.Right);
            header.Children.Add(chevron);

            TextBlock lbl = new TextBlock
            {
                Text = string.Format("设备诊断 · 未上报电量的 USB/蓝牙设备 ({0})", discovered.Count),
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                Foreground = _palette.TextSecondary
            };
            header.Children.Add(lbl);
            header.MouseLeftButtonUp += delegate
            {
                _diagnosticsExpanded = !_diagnosticsExpanded;
                RenderBody();
            };
            sp.Children.Add(header);

            if (_diagnosticsExpanded)
            {
                if (discovered.Count == 0)
                {
                    sp.Children.Add(new TextBlock
                    {
                        Text = "未发现其他未上报电量的外设。",
                        FontSize = 11,
                        Foreground = _palette.TextMuted,
                        Margin = new Thickness(0, 8, 0, 4)
                    });
                }
                else
                {
                    for (int i = 0; i < discovered.Count; i++)
                    {
                        DiscoveredPeripheralInfo d = discovered[i];
                        Border item = new Border
                        {
                            Background = _palette.CardBackground,
                            CornerRadius = new CornerRadius(7),
                            Padding = new Thickness(8, 6, 8, 6),
                            Margin = new Thickness(0, 6, 0, 0)
                        };
                        StackPanel isp = new StackPanel();
                        isp.Children.Add(new TextBlock
                        {
                            Text = d.Name,
                            FontSize = 11.5,
                            FontWeight = FontWeights.Medium,
                            Foreground = _palette.TextPrimary,
                            TextTrimming = TextTrimming.CharacterEllipsis
                        });
                        string vidPid = d.VendorId > 0
                            ? string.Format("VID_{0:X4} PID_{1:X4} · ", d.VendorId, d.ProductId)
                            : "";
                        isp.Children.Add(new TextBlock
                        {
                            Text = string.Format("{0} · {1}{2}", d.Transport, vidPid, d.UsageSummary),
                            FontSize = 10.5,
                            Foreground = _palette.TextMuted,
                            TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(0, 2, 0, 0)
                        });
                        item.Child = isp;
                        sp.Children.Add(item);
                    }
                }

                StackPanel btnRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 2) };
                Button copyBtn = new Button
                {
                    Content = "复制诊断报告",
                    FontSize = 11,
                    Foreground = _palette.TextPrimary,
                    Background = _palette.PillBackground,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(9, 4, 9, 4),
                    Cursor = Cursors.Hand,
                    Template = CreateFlatButtonTemplate(6)
                };
                copyBtn.Click += delegate
                {
                    try
                    {
                        Clipboard.SetText(_monitor.BuildDiagnosticText());
                        ShowInlineToast("诊断报告已复制到剪贴板");
                    }
                    catch
                    {
                    }
                };

                Button openCfgBtn = new Button
                {
                    Content = "自定义协议目录",
                    FontSize = 11,
                    Foreground = _palette.TextSecondary,
                    Background = _palette.PillBackground,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(9, 4, 9, 4),
                    Margin = new Thickness(7, 0, 0, 0),
                    Cursor = Cursors.Hand,
                    Template = CreateFlatButtonTemplate(6)
                };
                openCfgBtn.Click += delegate { OpenConfigFolder(); };

                btnRow.Children.Add(copyBtn);
                btnRow.Children.Add(openCfgBtn);
                sp.Children.Add(btnRow);
            }

            box.Child = sp;
            return box;
        }

        private UIElement BuildSettingsView()
        {
            ScrollViewer scroller = CreateModernScrollViewer(new Thickness(16, 10, 14, 14));

            StackPanel stack = new StackPanel();

            // Section 1: Startup & Display
            stack.Children.Add(CreateSectionHeader("常规与窗口"));
            Border g1 = CreateSettingsGroup();
            StackPanel g1s = new StackPanel();
            bool realAutoStart = AutoStartService.IsAutoStartEnabled();
            _settings.AutoStart = realAutoStart;

            g1s.Children.Add(CreateToggleRow("开机自启动", "随 Windows 启动并静默驻留托盘", realAutoStart, delegate(bool v)
            {
                bool ok = AutoStartService.SetAutoStart(v);
                _settings.AutoStart = AutoStartService.IsAutoStartEnabled();
                _settings.Save();
                if (_onSettingsChanged != null) _onSettingsChanged();
                ShowInlineToast(ok ? (v ? "已开启开机自启动" : "已关闭开机自启动") : "写入启动项失败");
            }, true));

            g1s.Children.Add(CreateToggleRow("桌面悬浮小组件", "在桌面角落常驻精简电量卡片", _settings.ShowFloatingWidget, delegate(bool v)
            {
                _settings.ShowFloatingWidget = v;
                _settings.Save();
                if (_onSettingsChanged != null) _onSettingsChanged();
            }, true));

            g1s.Children.Add(CreateToggleRow("悬浮小组件始终置顶", "保持在普通窗口上方方便随时瞄一眼", _settings.WidgetTopMost, delegate(bool v)
            {
                _settings.WidgetTopMost = v;
                _settings.Save();
                if (_onSettingsChanged != null) _onSettingsChanged();
            }, false));
            g1.Child = g1s;
            stack.Children.Add(g1);

            // Section 2: Monitoring Sources
            stack.Children.Add(CreateSectionHeader("监控来源（纯本地驱动读取）"));
            Border g2 = CreateSettingsGroup();
            StackPanel g2s = new StackPanel();

            g2s.Children.Add(CreateToggleRow("USB 2.0 / 2.4G 外设", "标准 HID、Logitech、Razer、手柄及自定义协议", _settings.EnableUsb, delegate(bool v)
            {
                _settings.EnableUsb = v;
                _settings.Save();
                if (_onRequestRefresh != null) _onRequestRefresh();
            }, true));

            g2s.Children.Add(CreateToggleRow("蓝牙外设 (PnP)", "读取 Windows 蓝牙电量（耳机/鼠标/键盘）", _settings.EnableBluetooth, delegate(bool v)
            {
                _settings.EnableBluetooth = v;
                _settings.Save();
                if (_onRequestRefresh != null) _onRequestRefresh();
            }, true));

            g2s.Children.Add(CreateToggleRow("低功耗蓝牙主动读取 (BLE GATT)", "直读蓝牙 0x180F 标准电量服务（支持分体/多电池）", _settings.EnableBleGatt, delegate(bool v)
            {
                _settings.EnableBleGatt = v;
                _settings.Save();
                if (_onRequestRefresh != null) _onRequestRefresh();
            }, true));

            g2s.Children.Add(CreateToggleRow("显示本机电池（笔记本）", "在列表中一并显示电脑自身电量", _settings.ShowSystemBattery, delegate(bool v)
            {
                _settings.ShowSystemBattery = v;
                _settings.Save();
                if (_onRequestRefresh != null) _onRequestRefresh();
            }, false));
            g2.Child = g2s;
            stack.Children.Add(g2);

            // Section 3: Alerts & Polling
            stack.Children.Add(CreateSectionHeader("提醒与刷新"));
            Border g3 = CreateSettingsGroup();
            StackPanel g3s = new StackPanel();

            g3s.Children.Add(CreateToggleRow("低电量系统提醒", "外设低于阈值时弹出一次桌面提醒", _settings.NotifyLowBattery, delegate(bool v)
            {
                _settings.NotifyLowBattery = v;
                _settings.Save();
            }, true));

            g3s.Children.Add(CreateSegmentedRow("低电量阈值",
                new string[] { "10%", "15%", "20%", "25%", "30%" },
                new string[] { "10", "15", "20", "25", "30" },
                _settings.LowBatteryThreshold.ToString(),
                delegate(string val)
                {
                    _settings.LowBatteryThreshold = int.Parse(val);
                    _settings.Save();
                }, true));

            g3s.Children.Add(CreateSegmentedRow("后台刷新频率",
                new string[] { "10秒", "30秒", "1分", "2分", "5分" },
                new string[] { "10", "30", "60", "120", "300" },
                _settings.RefreshIntervalSeconds.ToString(),
                delegate(string val)
                {
                    _settings.RefreshIntervalSeconds = int.Parse(val);
                    _settings.Save();
                    if (_onSettingsChanged != null) _onSettingsChanged();
                }, false));
            g3.Child = g3s;
            stack.Children.Add(g3);

            // Section 4: Appearance & Tray Icon
            stack.Children.Add(CreateSectionHeader("外观与托盘图标"));
            Border g4 = CreateSettingsGroup();
            StackPanel g4s = new StackPanel();

            g4s.Children.Add(CreateSegmentedRow("托盘图标模式",
                new string[] { "最低数字", "固定设备", "极简图标" },
                new string[] { "Lowest", "Pinned", "IconOnly" },
                _settings.TrayIconMode,
                delegate(string val)
                {
                    _settings.TrayIconMode = val;
                    _settings.Save();
                    if (_onSettingsChanged != null) _onSettingsChanged();
                }, true));

            g4s.Children.Add(CreateSegmentedRow("界面主题",
                new string[] { "跟随系统", "深色", "浅色" },
                new string[] { "Auto", "Dark", "Light" },
                _settings.ThemeMode,
                delegate(string val)
                {
                    _settings.ThemeMode = val;
                    _settings.Save();
                    if (_onSettingsChanged != null) _onSettingsChanged();
                }, false));
            g4.Child = g4s;
            stack.Children.Add(g4);

            // Section 5: Tools
            StackPanel toolRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 4) };
            Button openDirBtn = new Button
            {
                Content = "打开配置与自定义协议目录",
                FontSize = 11.5,
                Foreground = _palette.TextPrimary,
                Background = _palette.PillBackground,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(11, 6, 11, 6),
                Cursor = Cursors.Hand,
                Template = CreateFlatButtonTemplate(8)
            };
            openDirBtn.Click += delegate { OpenConfigFolder(); };
            toolRow.Children.Add(openDirBtn);

            if (_settings.HiddenDeviceIds != null && _settings.HiddenDeviceIds.Count > 0)
            {
                Button restoreBtn = new Button
                {
                    Content = string.Format("恢复已隐藏 ({0})", _settings.HiddenDeviceIds.Count),
                    FontSize = 11.5,
                    Foreground = _palette.AccentPrimary,
                    Background = _palette.PillBackground,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(11, 6, 11, 6),
                    Margin = new Thickness(8, 0, 0, 0),
                    Cursor = Cursors.Hand,
                    Template = CreateFlatButtonTemplate(8)
                };
                restoreBtn.Click += delegate
                {
                    _settings.HiddenDeviceIds.Clear();
                    _settings.Save();
                    if (_onRequestRefresh != null) _onRequestRefresh();
                    RenderBody();
                    ShowInlineToast("已恢复所有隐藏设备");
                };
                toolRow.Children.Add(restoreBtn);
            }
            stack.Children.Add(toolRow);

            scroller.Content = stack;
            return scroller;
        }

        private TextBlock CreateSectionHeader(string title)
        {
            return new TextBlock
            {
                Text = title,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = _palette.TextSecondary,
                Margin = new Thickness(2, 8, 0, 6)
            };
        }

        private Border CreateSettingsGroup()
        {
            return new Border
            {
                Background = _palette.CardBackground,
                BorderBrush = _palette.CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(12, 2, 12, 2),
                Margin = new Thickness(0, 0, 0, 6)
            };
        }

        private UIElement CreateToggleRow(string title, string subtitle, bool initialValue, Action<bool> onChanged, bool hasBottomDivider)
        {
            StackPanel wrap = new StackPanel();
            DockPanel row = new DockPanel { Margin = new Thickness(0, 9, 0, 9) };

            bool state = initialValue;
            Border track = new Border
            {
                Width = 38,
                Height = 20,
                CornerRadius = new CornerRadius(10),
                Background = state ? _palette.AccentPrimary : _palette.ProgressTrack,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0)
            };
            Border thumb = new Border
            {
                Width = 14,
                Height = 14,
                CornerRadius = new CornerRadius(7),
                Background = Brushes.White,
                HorizontalAlignment = state ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(3, 0, 3, 0)
            };
            track.Child = thumb;
            track.MouseLeftButtonUp += delegate
            {
                state = !state;
                track.Background = state ? _palette.AccentPrimary : _palette.ProgressTrack;
                thumb.HorizontalAlignment = state ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                onChanged(state);
            };
            DockPanel.SetDock(track, Dock.Right);
            row.Children.Add(track);

            StackPanel textCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            textCol.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                Foreground = _palette.TextPrimary
            });
            if (!string.IsNullOrEmpty(subtitle))
            {
                textCol.Children.Add(new TextBlock
                {
                    Text = subtitle,
                    FontSize = 10.5,
                    Foreground = _palette.TextMuted,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 0)
                });
            }
            row.Children.Add(textCol);
            wrap.Children.Add(row);

            if (hasBottomDivider)
            {
                wrap.Children.Add(new Border { Height = 1, Background = _palette.Divider });
            }
            return wrap;
        }

        private UIElement CreateSegmentedRow(
            string title,
            string[] labels,
            string[] values,
            string currentValue,
            Action<string> onSelect,
            bool hasBottomDivider)
        {
            StackPanel wrap = new StackPanel();
            StackPanel inner = new StackPanel { Margin = new Thickness(0, 9, 0, 9) };

            inner.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                Foreground = _palette.TextPrimary,
                Margin = new Thickness(0, 0, 0, 7)
            });

            UniformGridLikePanel btnRow = new UniformGridLikePanel();
            for (int i = 0; i < labels.Length; i++)
            {
                string val = values[i];
                bool active = string.Equals(val, currentValue, StringComparison.OrdinalIgnoreCase);
                Button b = new Button
                {
                    Content = labels[i],
                    FontSize = 11,
                    FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = active ? _palette.PillActiveForeground : _palette.TextSecondary,
                    Background = active ? _palette.PillActiveBackground : _palette.PillBackground,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(9, 4, 9, 4),
                    Margin = new Thickness(0, 0, 6, 0),
                    Cursor = Cursors.Hand,
                    Template = CreateFlatButtonTemplate(7)
                };
                b.Click += delegate
                {
                    onSelect(val);
                    RenderBody();
                };
                btnRow.Children.Add(b);
            }
            inner.Children.Add(btnRow);
            wrap.Children.Add(inner);

            if (hasBottomDivider)
            {
                wrap.Children.Add(new Border { Height = 1, Background = _palette.Divider });
            }
            return wrap;
        }

        private void OpenConfigFolder()
        {
            try
            {
                Process.Start("explorer.exe", AppSettings.GetConfigDirectory());
            }
            catch
            {
            }
        }

        private ScrollViewer CreateModernScrollViewer(Thickness padding)
        {
            ScrollViewer scroller = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = padding
            };

            string thumbHex = _palette.IsDark ? "#4A5268" : "#C4CDDE";
            string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type ScrollBar}'>" +
                "<Setter Property='Width' Value='6'/>" +
                "<Setter Property='MinWidth' Value='6'/>" +
                "<Setter Property='Background' Value='Transparent'/>" +
                "<Setter Property='Template'><Setter.Value>" +
                "<ControlTemplate TargetType='{x:Type ScrollBar}'>" +
                "<Grid Background='Transparent' Margin='0,2,2,2'>" +
                "<Track x:Name='PART_Track' IsDirectionReversed='True'>" +
                "<Track.Thumb><Thumb>" +
                "<Thumb.Template><ControlTemplate TargetType='{x:Type Thumb}'>" +
                "<Border CornerRadius='3' Background='" + thumbHex + "'/>" +
                "</ControlTemplate></Thumb.Template>" +
                "</Thumb></Track.Thumb>" +
                "</Track>" +
                "</Grid></ControlTemplate></Setter.Value></Setter></Style>";

            try
            {
                Style sbStyle = (Style)System.Windows.Markup.XamlReader.Parse(xaml);
                scroller.Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), sbStyle);
            }
            catch
            {
            }
            return scroller;
        }

        private class UniformGridLikePanel : WrapPanel
        {
            public UniformGridLikePanel()
            {
                Orientation = Orientation.Horizontal;
            }
        }
    }
}
