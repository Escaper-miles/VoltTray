using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using VoltTray.Models;
using VoltTray.Services.Native;

namespace VoltTray.Services.Providers
{
    /// <summary>
    /// Monitors Xbox (XInput USB/2.4G/Bluetooth) and Sony DualSense / DualShock 4 (USB 2.0) gamepads.
    /// </summary>
    public class GamepadBatteryProvider : IBatteryProvider
    {
        private const int SonyVid = 0x054C;
        private const byte BATTERY_DEVTYPE_GAMEPAD = 0x00;
        private const byte BATTERY_TYPE_DISCONNECTED = 0x00;
        private const byte BATTERY_TYPE_WIRED = 0x01;
        private const byte BATTERY_TYPE_ALKALINE = 0x02;
        private const byte BATTERY_TYPE_NIMH = 0x03;

        public string ProviderName { get { return "Gamepad (XInput & PlayStation USB)"; } }

        public bool IsEnabled(AppSettings settings)
        {
            return settings != null && (settings.EnableUsb || settings.EnableBluetooth);
        }

        public Task<ProviderScanResult> ScanAsync()
        {
            return Task.Run(new Func<ProviderScanResult>(ScanSync));
        }

        private ProviderScanResult ScanSync()
        {
            ProviderScanResult result = new ProviderScanResult();
            ScanXInput(result);
            ScanSonyUsbControllers(result);
            return result;
        }

        private static void ScanXInput(ProviderScanResult result)
        {
            for (uint idx = 0; idx < 4; idx++)
            {
                try
                {
                    HidNative.XINPUT_BATTERY_INFORMATION batt;
                    uint rc = HidNative.XInputGetBatteryInformation(idx, BATTERY_DEVTYPE_GAMEPAD, out batt);
                    if (rc != 0) continue;
                    if (batt.BatteryType == BATTERY_TYPE_DISCONNECTED) continue;

                    // Skip purely wired controllers without battery unless charging
                    bool isWired = (batt.BatteryType == BATTERY_TYPE_WIRED);
                    int percent;
                    switch (batt.BatteryLevel)
                    {
                        case 0: percent = 5; break;   // EMPTY
                        case 1: percent = 25; break;  // LOW
                        case 2: percent = 65; break;  // MEDIUM
                        case 3: percent = 100; break; // FULL
                        default: percent = 50; break;
                    }

                    string battKind = "无线";
                    if (isWired) battKind = "有线/充电";
                    else if (batt.BatteryType == BATTERY_TYPE_ALKALINE) battKind = "碱性电池";
                    else if (batt.BatteryType == BATTERY_TYPE_NIMH) battKind = "充电电池";

                    DeviceBatteryInfo info = new DeviceBatteryInfo();
                    info.Id = "xinput:pad" + idx;
                    info.Name = string.Format("Xbox 手柄 #{0}", idx + 1);
                    info.Category = DeviceCategory.Gamepad;
                    info.Transport = isWired ? ConnectionTransport.UsbHid : ConnectionTransport.GamepadWireless;
                    info.BatteryPercent = isWired ? 100 : percent;
                    info.IsCharging = isWired;
                    info.IsConnected = true;
                    info.LastUpdated = DateTime.Now;
                    info.ProtocolName = "XInput (" + battKind + ")";
                    info.Confidence = 88;
                    info.HardwareSummary = "XInput Slot #" + (idx + 1);
                    result.Devices.Add(info);
                }
                catch
                {
                    // xinput1_4 unavailable on some minimal environments
                    break;
                }
            }
        }

        private static void ScanSonyUsbControllers(ProviderScanResult result)
        {
            List<string> paths = HidNative.EnumerateHidDevicePaths();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < paths.Count; i++)
            {
                HidInterfaceInfo info = HidNative.InspectHidInterface(paths[i]);
                if (info == null || info.VendorId != SonyVid) continue;

                bool isDualSense = (info.ProductId == 0x0CE6 || info.ProductId == 0x0DF2);
                bool isDualShock4 = (info.ProductId == 0x05C4 || info.ProductId == 0x09CC || info.ProductId == 0x0BA0);
                if (!isDualSense && !isDualShock4) continue;
                if (info.InputReportLength < 64) continue;

                // Only parse USB HID report 0x01 (64 bytes) here; Bluetooth uses different report offsets & PnP
                if (info.DevicePath.IndexOf("BTH", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                string key = string.Format("sony:{0:X4}:{1}", info.ProductId, info.SerialNumber);
                if (seen.Contains(key)) continue;

                try
                {
                    using (SafeFileHandle handle = HidNative.CreateFileW(
                        info.DevicePath,
                        HidNative.GENERIC_READ,
                        HidNative.FILE_SHARE_READ | HidNative.FILE_SHARE_WRITE,
                        IntPtr.Zero,
                        HidNative.OPEN_EXISTING,
                        HidNative.FILE_FLAG_OVERLAPPED,
                        IntPtr.Zero))
                    {
                        if (handle.IsInvalid) continue;

                        byte[] buf = new byte[info.InputReportLength];
                        int read = HidNative.ReadOverlapped(handle, buf, 140);
                        if (read < 55 || buf[0] != 0x01) continue;

                        int percent;
                        bool charging;

                        if (isDualSense)
                        {
                            byte status = buf[53];
                            int level = status & 0x0F;
                            int state = (status >> 4) & 0x0F;
                            charging = (state == 0x01 || state == 0x02);
                            percent = state == 0x02 ? 100 : Math.Min(100, level * 10 + 5);
                        }
                        else
                        {
                            byte status = buf[30];
                            int level = status & 0x0F;
                            bool cable = (status & 0x10) != 0;
                            charging = cable && level <= 10;
                            percent = cable ? Math.Min(100, level * 10) : Math.Min(100, level * 10 + 5);
                        }

                        seen.Add(key);
                        DeviceBatteryInfo dev = new DeviceBatteryInfo();
                        dev.Id = key;
                        dev.Name = !string.IsNullOrWhiteSpace(info.ProductName)
                            ? info.ProductName
                            : (isDualSense ? "DualSense 手柄" : "DualShock 4 手柄");
                        dev.Category = DeviceCategory.Gamepad;
                        dev.Transport = ConnectionTransport.UsbHid;
                        dev.BatteryPercent = percent;
                        dev.IsCharging = charging;
                        dev.IsConnected = true;
                        dev.LastUpdated = DateTime.Now;
                        dev.ProtocolName = isDualSense ? "DualSense USB" : "DualShock 4 USB";
                        dev.VendorId = info.VendorId;
                        dev.ProductId = info.ProductId;
                        dev.Confidence = 94;
                        dev.HardwareSummary = string.Format("Sony VID_054C PID_{0:X4}", info.ProductId);
                        result.Devices.Add(dev);
                    }
                }
                catch
                {
                }
            }
        }
    }
}
