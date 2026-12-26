using System;
using System.Collections.Generic;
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
    public class FloatingWidgetWindow : Window
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        private readonly AppSettings _settings;
        private readonly Action _onRequestOpenMain;
        private readonly Action _onRequestRefresh;
        private readonly Action _onRequestHideWidget;

        private ThemePalette _palette;
        private ScanSnapshot _lastSnapshot;

        private Border _rootBorder;
        private StackPanel _deviceListPanel;
        private StackPanel _actionBar;
        private TextBlock _titleText;

        public FloatingWidgetWindow(
            AppSettings settings,
            Action onRequestOpenMain,
            Action onRequestRefresh,
            Action onRequestHideWidget)
        {
            _settings = settings;
            _onRequestOpenMain = onRequestOpenMain;
            _onRequestRefresh = onRequestRefresh;
            _onRequestHideWidget = onRequestHideWidget;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            SizeToContent = SizeToContent.Height;
            Width = 242;
            Topmost = _settings.WidgetTopMost;
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");

            SourceInitialized += OnSourceInitialized;
            MouseEnter += OnMouseEnterWindow;
            MouseLeave += OnMouseLeaveWindow;

            BuildUi();
            ApplyTheme(ThemeManager.Resolve(_settings.ThemeMode));
            RestorePosition();
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_TOOLWINDOW);
        }

        private void BuildUi()
        {
            Grid outer = new Grid();
            outer.Margin = new Thickness(8);

            _rootBorder = new Border();
            _rootBorder.CornerRadius = new CornerRadius(12);
            _rootBorder.BorderThickness = new Thickness(1);
            _rootBorder.Padding = new Thickness(12, 9, 12, 10);
            _rootBorder.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 16,
                ShadowDepth = 3,
                Opacity = 0.28
            };
            _rootBorder.MouseLeftButtonDown += OnRootMouseDown;

            StackPanel mainStack = new StackPanel();

            // Compact header bar
            DockPanel header = new DockPanel();
            header.LastChildFill = true;
            header.Margin = new Thickness(0, 0, 0, 6);

            _actionBar = new StackPanel();
            _actionBar.Orientation = Orientation.Horizontal;
            _actionBar.Opacity = 0.25;
            DockPanel.SetDock(_actionBar, Dock.Right);

            Button btnRefresh = CreateMiniButton(IconPaths.Refresh, "立即刷新", delegate { if (_onRequestRefresh != null) _onRequestRefresh(); });
            Button btnClose = CreateMiniButton(IconPaths.Close, "隐藏悬浮小组件", delegate { if (_onRequestHideWidget != null) _onRequestHideWidget(); });
            _actionBar.Children.Add(btnRefresh);
            _actionBar.Children.Add(btnClose);
            header.Children.Add(_actionBar);

            StackPanel titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _titleText = new TextBlock
            {
                Text = "外设电量",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            titleRow.Children.Add(_titleText);
            header.Children.Add(titleRow);

            mainStack.Children.Add(header);

            _deviceListPanel = new StackPanel();
            mainStack.Children.Add(_deviceListPanel);

            _rootBorder.Child = mainStack;
            outer.Children.Add(_rootBorder);
            Content = outer;
        }

        private Button CreateMiniButton(string pathData, string tooltip, Action onClick)
        {
            Button btn = new Button
            {
                Width = 20,
                Height = 20,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                ToolTip = tooltip,
                Margin = new Thickness(2, 0, 0, 0),
                Tag = pathData
            };
            btn.Click += delegate { onClick(); };
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory borderFactory = new FrameworkElementFactory(typeof(Border));
            borderFactory.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            borderFactory.AppendChild(cp);
            tpl.VisualTree = borderFactory;
            btn.Template = tpl;
            return btn;
        }

        private void OnMouseEnterWindow(object sender, MouseEventArgs e)
        {
            _actionBar.Opacity = 1.0;
        }

        private void OnMouseLeaveWindow(object sender, MouseEventArgs e)
        {
            _actionBar.Opacity = 0.25;
        }

        private void OnRootMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                if (_onRequestOpenMain != null) _onRequestOpenMain();
                return;
            }
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                try
                {
                    DragMove();
                    _settings.WidgetLeft = Left;
                    _settings.WidgetTop = Top;
                    _settings.Save();
                }
                catch
                {
                }
            }
        }

        public void RestorePosition()
        {
            Rect wa = SystemParameters.WorkArea;
            if (_settings.WidgetLeft >= 0 && _settings.WidgetTop >= 0 &&
                _settings.WidgetLeft < SystemParameters.VirtualScreenWidth - 60 &&
                _settings.WidgetTop < SystemParameters.VirtualScreenHeight - 40)
            {
                Left = _settings.WidgetLeft;
                Top = _settings.WidgetTop;
            }
            else
            {
                Left = wa.Right - Width - 18;
                Top = wa.Bottom - 160;
            }
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette;
            _rootBorder.Background = palette.WidgetBackground;
            _rootBorder.BorderBrush = palette.WindowBorder;
            _titleText.Foreground = palette.TextSecondary;

            for (int i = 0; i < _actionBar.Children.Count; i++)
            {
                Button b = _actionBar.Children[i] as Button;
                if (b != null && b.Tag is string)
                {
                    b.Content = IconPaths.CreateIcon((string)b.Tag, palette.TextSecondary, 11, 2.0);
                }
            }

            if (_lastSnapshot != null)
            {
                UpdateSnapshot(_lastSnapshot);
            }
        }

        public void SetTopMostState(bool topMost)
        {
            Topmost = topMost;
        }

        public void UpdateSnapshot(ScanSnapshot snapshot)
        {
            _lastSnapshot = snapshot;
            if (_palette == null) _palette = ThemeManager.Resolve(_settings.ThemeMode);

            _deviceListPanel.Children.Clear();
            List<DeviceBatteryInfo> devices = (snapshot != null && snapshot.Devices != null)
                ? snapshot.Devices
                : new List<DeviceBatteryInfo>();

            if (devices.Count == 0)
            {
                TextBlock empty = new TextBlock
                {
                    Text = "暂未检测到上报电量的外设",
                    FontSize = 11.5,
                    Foreground = _palette.TextMuted,
                    Margin = new Thickness(0, 2, 0, 2)
                };
                _deviceListPanel.Children.Add(empty);
                return;
            }

            int shown = Math.Min(devices.Count, 6);
            for (int i = 0; i < shown; i++)
            {
                DeviceBatteryInfo dev = devices[i];
                _deviceListPanel.Children.Add(BuildCompactRow(dev, i == shown - 1));
            }

            if (devices.Count > shown)
            {
                TextBlock more = new TextBlock
                {
                    Text = string.Format("还有 {0} 台外设，双击展开全部", devices.Count - shown),
                    FontSize = 10.5,
                    Foreground = _palette.TextMuted,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 5, 0, 0)
                };
                _deviceListPanel.Children.Add(more);
            }
        }

        private UIElement BuildCompactRow(DeviceBatteryInfo dev, bool isLast)
        {
            SolidColorBrush accent = ThemeManager.GetBatteryBrush(_palette, dev.BatteryPercent, dev.IsCharging);
            int pct = dev.BatteryPercent.HasValue ? dev.BatteryPercent.Value : 0;

            StackPanel row = new StackPanel();
            row.Margin = new Thickness(0, 0, 0, isLast ? 0 : 7);

            DockPanel top = new DockPanel();
            top.LastChildFill = true;

            string pctStr = string.Format("{0}%{1}", pct, (dev.IsCharging.HasValue && dev.IsCharging.Value) ? " ⚡" : "");
            TextBlock pctText = new TextBlock
            {
                Text = pctStr,
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Foreground = accent,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0)
            };
            DockPanel.SetDock(pctText, Dock.Right);
            top.Children.Add(pctText);

            StackPanel left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            UIElement icon = IconPaths.CreateIcon(IconPaths.GetCategoryPath(dev.Category), _palette.TextSecondary, 13, 1.8);
            left.Children.Add(icon);

            TextBlock nameText = new TextBlock
            {
                Text = dev.EffectiveName,
                FontSize = 12,
                Foreground = _palette.TextPrimary,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 138,
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            left.Children.Add(nameText);
            top.Children.Add(left);

            row.Children.Add(top);

            // Slim progress bar
            Grid barGrid = new Grid { Height = 4, Margin = new Thickness(0, 4, 0, 0) };
            Border track = new Border
            {
                Background = _palette.ProgressTrack,
                CornerRadius = new CornerRadius(2)
            };
            Border fill = new Border
            {
                Background = accent,
                CornerRadius = new CornerRadius(2),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            barGrid.SizeChanged += delegate
            {
                if (barGrid.ActualWidth > 0)
                {
                    fill.Width = Math.Max(pct > 0 ? 4 : 0, barGrid.ActualWidth * pct / 100.0);
                }
            };
            barGrid.Children.Add(track);
            barGrid.Children.Add(fill);
            row.Children.Add(barGrid);

            return row;
        }
    }
}
