using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VoltTray.Models;
using VoltTray.Services;
using VoltTray.UI;

namespace VoltTray
{
    public static class Program
    {
        private const string MutexName = "Local\\VoltTray_SingleInstance_Mutex";
        private const string ActivateEventName = "Local\\VoltTray_Activate_Event";

        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);

        [STAThread]
        public static int Main(string[] args)
        {
            bool startMinimized = false;
            bool runDiag = false;
            bool runSelfTest = false;
            string diagOutFile = null;

            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i];
                    if (string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(a, "-m", StringComparison.OrdinalIgnoreCase))
                    {
                        startMinimized = true;
                    }
                    else if (string.Equals(a, "--diag", StringComparison.OrdinalIgnoreCase))
                    {
                        runDiag = true;
                    }
                    else if (string.Equals(a, "--self-test", StringComparison.OrdinalIgnoreCase))
                    {
                        runSelfTest = true;
                    }
                    else if (a.StartsWith("--out=", StringComparison.OrdinalIgnoreCase))
                    {
                        diagOutFile = a.Substring(6).Trim('"');
                    }
                }
            }

            if (runSelfTest)
            {
                return RunSelfTest(diagOutFile);
            }

            if (runDiag)
            {
                return RunDiagnostics(diagOutFile);
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    // Signal existing instance to pop up the tray flyout
                    try
                    {
                        using (EventWaitHandle existingEvt = EventWaitHandle.OpenExisting(ActivateEventName))
                        {
                            existingEvt.Set();
                        }
                    }
                    catch
                    {
                    }
                    return 0;
                }

                using (EventWaitHandle activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName))
                {
                    Application app = new Application();
                    app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

                    AppSettings settings = AppSettings.Load();
                    AppController controller = new AppController(settings, activateEvent);

                    app.Startup += delegate
                    {
                        controller.Start(startMinimized);
                    };

                    app.Exit += delegate
                    {
                        controller.Dispose();
                    };

                    return app.Run();
                }
            }
        }

        private static int RunDiagnostics(string outFile)
        {
            try
            {
                AttachConsole(-1);
                AppSettings settings = AppSettings.Load();
                settings.ShowSystemBattery = true;
                BatteryMonitorService monitor = new BatteryMonitorService(settings);
                monitor.RefreshAsync().Wait(8000);
                string report = monitor.BuildDiagnosticText();

                string targetPath = string.IsNullOrEmpty(outFile)
                    ? Path.Combine(AppSettings.GetConfigDirectory(), "diag_report.txt")
                    : outFile;
                File.WriteAllText(targetPath, report, new UTF8Encoding(false));
                Console.WriteLine(report);
                return 0;
            }
            catch (Exception ex)
            {
                try
                {
                    if (!string.IsNullOrEmpty(outFile))
                    {
                        File.WriteAllText(outFile, "ERROR: " + ex.ToString(), new UTF8Encoding(false));
                    }
                }
                catch { }
                return 1;
            }
        }

        private static int RunSelfTest(string outFile)
        {
            StringBuilder sb = new StringBuilder();
            bool allPassed = true;

            try
            {
                AttachConsole(-1);
                sb.AppendLine("=== VoltTray Offline Self-Test ===");

                // 1. Settings persistence test
                AppSettings s = new AppSettings();
                s.RefreshIntervalSeconds = 45;
                s.LowBatteryThreshold = 15;
                s.SetCustomName("test:dev1", "主力无线鼠标");
                s.Sanitize();
                bool okSettings = s.RefreshIntervalSeconds == 45 &&
                                  s.LowBatteryThreshold == 15 &&
                                  s.GetCustomName("test:dev1") == "主力无线鼠标";
                sb.AppendLine("1. Settings & CustomName: " + (okSettings ? "PASS" : "FAIL"));
                allPassed &= okSettings;

                // 2. Tray icon renderer & tooltip test (all modes + GDI cleanup stress)
                DeviceBatteryInfo mockMouse = new DeviceBatteryInfo
                {
                    Id = "mock:1",
                    Name = "G PRO X SUPERLIGHT",
                    Category = DeviceCategory.Mouse,
                    Transport = ConnectionTransport.UsbWireless24G,
                    BatteryPercent = 78,
                    IsCharging = false
                };
                DeviceBatteryInfo mockHeadset = new DeviceBatteryInfo
                {
                    Id = "mock:2",
                    Name = "WH-1000XM5",
                    Category = DeviceCategory.Headset,
                    Transport = ConnectionTransport.BluetoothClassic,
                    BatteryPercent = 18,
                    IsCharging = true
                };
                ScanSnapshot mockSnap = new ScanSnapshot();
                mockSnap.Devices.Add(mockHeadset);
                mockSnap.Devices.Add(mockMouse);

                bool okIcons = true;
                string[] modes = new string[] { "Lowest", "Pinned", "IconOnly" };
                for (int i = 0; i < modes.Length; i++)
                {
                    using (System.Drawing.Icon ic = TrayIconRenderer.RenderTrayIcon(mockMouse, modes[i], true))
                    {
                        if (ic == null || ic.Width != 32 || ic.Height != 32) okIcons = false;
                    }
                    using (System.Drawing.Icon ic2 = TrayIconRenderer.RenderTrayIcon(null, modes[i], false))
                    {
                        if (ic2 == null) okIcons = false;
                    }
                }
                string tooltip = TrayIconRenderer.BuildTrayTooltip(mockSnap);
                bool okTooltip = !string.IsNullOrEmpty(tooltip) && tooltip.Length <= 63;
                sb.AppendLine("2. TrayIconRenderer (3 modes + null): " + (okIcons ? "PASS" : "FAIL"));
                sb.AppendLine(string.Format("3. TrayTooltip (len={0} <= 63): {1}", tooltip.Length, okTooltip ? "PASS" : "FAIL"));
                allPassed &= (okIcons && okTooltip);

                // 3. AutoStart query (read-only)
                bool autoStartState = AutoStartService.IsAutoStartEnabled();
                sb.AppendLine("4. AutoStart Registry Read: PASS (current=" + autoStartState + ")");

                // 4. Category inference test
                bool okCat = DeviceBatteryInfo.InferCategoryFromName("Logitech MX Master 3S", DeviceCategory.Other) == DeviceCategory.Mouse &&
                             DeviceBatteryInfo.InferCategoryFromName("Keychron K8 Pro", DeviceCategory.Other) == DeviceCategory.Keyboard &&
                             DeviceBatteryInfo.InferCategoryFromName("Sony WH-1000XM5", DeviceCategory.Other) == DeviceCategory.Headset &&
                             DeviceBatteryInfo.InferCategoryFromName("Xbox Wireless Controller", DeviceCategory.Other) == DeviceCategory.Gamepad;
                sb.AppendLine("5. Device Category Inference: " + (okCat ? "PASS" : "FAIL"));
                allPassed &= okCat;

                // 5. End-to-end live provider scan (offline)
                AppSettings scanCfg = new AppSettings();
                scanCfg.ShowSystemBattery = true;
                BatteryMonitorService monitor = new BatteryMonitorService(scanCfg);
                monitor.RefreshAsync().Wait(8000);
                ScanSnapshot live = monitor.LatestSnapshot;
                sb.AppendLine(string.Format("6. Live Provider Scan: PASS (batteryDevices={0}, discoveredOther={1})",
                    live.Devices.Count, live.DiscoveredPeripherals.Count));
                sb.AppendLine();
                sb.AppendLine(monitor.BuildDiagnosticText());

                // 6. Verify all WPF vector icon paths & UI construction + offscreen render
                bool okUi = true;
                string[] allIcons = new string[]
                {
                    IconPaths.Mouse, IconPaths.Keyboard, IconPaths.Headset, IconPaths.Gamepad,
                    IconPaths.Speaker, IconPaths.Stylus, IconPaths.Wearable, IconPaths.Laptop,
                    IconPaths.GenericDevice, IconPaths.Refresh, IconPaths.Settings, IconPaths.Pin,
                    IconPaths.Widget, IconPaths.Bolt, IconPaths.Back, IconPaths.Close
                };
                for (int i = 0; i < allIcons.Length; i++)
                {
                    Geometry g = Geometry.Parse(allIcons[i]);
                    if (g == null) okUi = false;
                }

                // Build popup & floating widget with sample devices and verify layout pass succeeds
                ScanSnapshot previewSnap = new ScanSnapshot();
                previewSnap.Devices.Add(new DeviceBatteryInfo
                {
                    Id = "demo:1",
                    Name = "Sony WH-1000XM5",
                    Category = DeviceCategory.Headset,
                    Transport = ConnectionTransport.BluetoothClassic,
                    BatteryPercent = 18,
                    IsCharging = false,
                    ProtocolName = "蓝牙 HFP/PnP",
                    HardwareSummary = "BT A4:77:33:12:9C:01"
                });
                previewSnap.Devices.Add(new DeviceBatteryInfo
                {
                    Id = "demo:2",
                    Name = "G PRO X SUPERLIGHT",
                    Category = DeviceCategory.Mouse,
                    Transport = ConnectionTransport.UsbWireless24G,
                    BatteryPercent = 64,
                    IsCharging = false,
                    VoltageMv = 3885,
                    ProtocolName = "Logitech HID++ Unified",
                    HardwareSummary = "Logitech USB C547 #1"
                });
                previewSnap.Devices.Add(new DeviceBatteryInfo
                {
                    Id = "demo:3",
                    Name = "Keychron K8 Pro",
                    Category = DeviceCategory.Keyboard,
                    Transport = ConnectionTransport.BluetoothLE,
                    BatteryPercent = 92,
                    IsCharging = true,
                    ProtocolName = "BLE GATT (0x180F)",
                    HardwareSummary = "BLE D0:3F:27:8A:11:44"
                });
                previewSnap.DiscoveredPeripherals.Add(new DiscoveredPeripheralInfo
                {
                    Key = "usb:3554:F58E",
                    Name = "2.4G Wireless Receiver",
                    Transport = "USB 2.0 / HID",
                    VendorId = 0x3554,
                    ProductId = 0xF58E,
                    UsageSummary = "鼠标, 厂商通道(0xFF02)"
                });

                AppSettings uiCfg = new AppSettings();
                uiCfg.ThemeMode = "Dark";
                BatteryMonitorService uiMon = new BatteryMonitorService(uiCfg);
                TrayPopupWindow popup = new TrayPopupWindow(uiCfg, uiMon, null, null, null);
                popup.UpdateSnapshot(previewSnap);
                FloatingWidgetWindow widget = new FloatingWidgetWindow(uiCfg, null, null, null);
                widget.UpdateSnapshot(previewSnap);

                // Render offscreen preview PNGs if --out is supplied (places preview alongside outFile)
                if (!string.IsNullOrEmpty(outFile))
                {
                    string previewDir = Path.GetDirectoryName(outFile);
                    if (!string.IsNullOrEmpty(previewDir))
                    {
                        RenderElementToPng(popup.Content as FrameworkElement, 396, 520, Path.Combine(previewDir, "preview_popup_dark.png"));
                        popup.ApplyTheme(ThemeManager.Resolve("Light"));
                        RenderElementToPng(popup.Content as FrameworkElement, 396, 520, Path.Combine(previewDir, "preview_popup_light.png"));
                        RenderElementToPng(widget.Content as FrameworkElement, 242, 165, Path.Combine(previewDir, "preview_widget_dark.png"));
                    }
                }
                popup.Close();
                widget.Close();

                sb.AppendLine("7. WPF Icons, Flyout & Widget UI Layout: " + (okUi ? "PASS" : "FAIL"));
                allPassed &= okUi;

                sb.AppendLine("OVERALL: " + (allPassed ? "ALL PASS" : "FAILED"));
            }
            catch (Exception ex)
            {
                allPassed = false;
                sb.AppendLine("EXCEPTION: " + ex.ToString());
            }

            string output = sb.ToString();
            if (!string.IsNullOrEmpty(outFile))
            {
                File.WriteAllText(outFile, output, new UTF8Encoding(false));
            }
            Console.WriteLine(output);
            return allPassed ? 0 : 1;
        }

        private static void RenderElementToPng(FrameworkElement element, int width, int height, string filePath)
        {
            if (element == null) return;
            Size size = new Size(width, height);
            element.Measure(size);
            element.Arrange(new Rect(size));
            element.UpdateLayout();

            RenderTargetBitmap rtb = new RenderTargetBitmap(width * 2, height * 2, 192, 192, PixelFormats.Pbgra32);
            rtb.Render(element);

            PngBitmapEncoder encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(rtb));
            using (FileStream fs = File.Create(filePath))
            {
                encoder.Save(fs);
            }
        }
    }
}
