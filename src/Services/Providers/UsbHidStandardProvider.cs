using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using VoltTray.Models;
using VoltTray.Services.Native;

namespace VoltTray.Services.Providers
{
    public class UsbHidStandardProvider : IBatteryProvider
    {
        public string ProviderName { get { return "USB HID Standard Battery"; } }

        public bool IsEnabled(AppSettings settings)
        {
            return settings != null && settings.EnableUsb;
        }

        public Task<ProviderScanResult> ScanAsync()
        {
            return Task.Run(new Func<ProviderScanResult>(ScanSync));
        }

        private ProviderScanResult ScanSync()
        {
            ProviderScanResult result = new ProviderScanResult();
            List<string> paths = HidNative.EnumerateHidDevicePaths();

            Dictionary<string, DiscoveredPeripheralInfo> discoveredMap =
                new Dictionary<string, DiscoveredPeripheralInfo>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> batteryReportedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < paths.Count; i++)
            {
                string path = paths[i];
                try
                {
                    InspectHidPath(path, result, discoveredMap, batteryReportedKeys);
                }
                catch
                {
                    // Skip inaccessible system HID collections
                }
            }

            foreach (KeyValuePair<string, DiscoveredPeripheralInfo> kv in discoveredMap)
            {
                if (!batteryReportedKeys.Contains(kv.Key))
                {
                    result.DiscoveredPeripherals.Add(kv.Value);
                }
            }

            return result;
        }

        private void InspectHidPath(
            string path,
            ProviderScanResult result,
            Dictionary<string, DiscoveredPeripheralInfo> discoveredMap,
            HashSet<string> batteryReportedKeys)
        {
            string upperPath = path.ToUpperInvariant();
            bool isBtHid = upperPath.Contains("00001812") || upperPath.Contains("BTHENUM") || upperPath.Contains("BTHLE");

            // Open with 0 access first for safe attribute/feature inspection
            using (SafeFileHandle handle = HidNative.CreateFileW(
                path,
                0,
                HidNative.FILE_SHARE_READ | HidNative.FILE_SHARE_WRITE,
                IntPtr.Zero,
                HidNative.OPEN_EXISTING,
                0,
                IntPtr.Zero))
            {
                if (handle.IsInvalid) return;

                HidNative.HIDD_ATTRIBUTES attrs = new HidNative.HIDD_ATTRIBUTES();
                attrs.Size = Marshal.SizeOf(typeof(HidNative.HIDD_ATTRIBUTES));
                if (!HidNative.HidD_GetAttributes(handle, ref attrs))
                {
                    return;
                }

                // Skip purely internal/virtual ACPI/Intel/AMD/Microsoft root HID nodes with VID 0
                if (attrs.VendorID == 0 || attrs.VendorID == 0xFFFF)
                {
                    return;
                }

                string product = HidNative.ReadHidString(handle, HidNative.HidD_GetProductString);
                string manufacturer = HidNative.ReadHidString(handle, HidNative.HidD_GetManufacturerString);

                IntPtr ppd = IntPtr.Zero;
                if (!HidNative.HidD_GetPreparsedData(handle, out ppd))
                {
                    return;
                }

                try
                {
                    HidNative.HIDP_CAPS caps;
                    if (HidNative.HidP_GetCaps(ppd, out caps) != HidNative.HIDP_STATUS_SUCCESS)
                    {
                        return;
                    }

                    string vidPidKey = string.Format("{0:X4}:{1:X4}", attrs.VendorID, attrs.ProductID);
                    string displayName = BuildHidName(product, manufacturer, attrs.VendorID, attrs.ProductID, caps.UsagePage, caps.Usage);

                    // Track discovered USB HID peripherals for diagnostics
                    if (!isBtHid && IsUserPeripheralVid(attrs.VendorID, caps.UsagePage, caps.Usage))
                    {
                        DiscoveredPeripheralInfo disc;
                        string usageTag = FormatUsageTag(caps.UsagePage, caps.Usage);
                        if (!discoveredMap.TryGetValue(vidPidKey, out disc))
                        {
                            disc = new DiscoveredPeripheralInfo();
                            disc.Key = "usb:" + vidPidKey;
                            disc.Name = displayName;
                            disc.Transport = "USB 2.0 / HID";
                            disc.VendorId = attrs.VendorID;
                            disc.ProductId = attrs.ProductID;
                            disc.UsageSummary = usageTag;
                            disc.Note = "已连接，未发现标准 HID 电量接口（如为 2.4G 无线外设，可能使用厂商私有协议）";
                            discoveredMap[vidPidKey] = disc;
                        }
                        else
                        {
                            if (!disc.UsageSummary.Contains(usageTag))
                            {
                                disc.UsageSummary = disc.UsageSummary + ", " + usageTag;
                            }
                            if (disc.Name.StartsWith("USB 外设") && !displayName.StartsWith("USB 外设"))
                            {
                                disc.Name = displayName;
                            }
                        }
                    }

                    // Try reading standard HID Battery via Feature reports first, then Input reports
                    int? percent = null;
                    bool? charging = null;
                    string protoDetail = string.Empty;

                    if (caps.FeatureReportByteLength > 0 && caps.NumberFeatureValueCaps > 0)
                    {
                        TryReadStandardHidBattery(handle, path, ppd, caps, HidNative.HIDP_REPORT_TYPE.HidP_Feature,
                            out percent, out charging, out protoDetail);
                    }

                    if (!percent.HasValue && caps.InputReportByteLength > 0 && caps.NumberInputValueCaps > 0)
                    {
                        TryReadStandardHidBattery(handle, path, ppd, caps, HidNative.HIDP_REPORT_TYPE.HidP_Input,
                            out percent, out charging, out protoDetail);
                    }

                    if (percent.HasValue)
                    {
                        batteryReportedKeys.Add(vidPidKey);

                        DeviceBatteryInfo info = new DeviceBatteryInfo();
                        info.Id = string.Format("hid:{0:X4}:{1:X4}", attrs.VendorID, attrs.ProductID);
                        info.Name = displayName;
                        info.Category = InferCategoryFromHid(caps.UsagePage, caps.Usage, displayName);
                        info.Transport = isBtHid ? ConnectionTransport.BluetoothLE : ConnectionTransport.UsbHid;
                        info.BatteryPercent = percent.Value;
                        info.IsCharging = charging;
                        info.IsConnected = true;
                        info.LastUpdated = DateTime.Now;
                        info.ProtocolName = string.IsNullOrEmpty(protoDetail) ? "USB HID 标准电量" : protoDetail;
                        info.VendorId = attrs.VendorID;
                        info.ProductId = attrs.ProductID;
                        info.Confidence = 80;
                        info.HardwareSummary = string.Format("VID_{0:X4} PID_{1:X4}", attrs.VendorID, attrs.ProductID);
                        info.RawDiagnostic = string.Format("UsagePage=0x{0:X4}, Usage=0x{1:X4}, Path={2}", caps.UsagePage, caps.Usage, path);
                        result.Devices.Add(info);
                    }
                }
                finally
                {
                    HidNative.HidD_FreePreparsedData(ppd);
                }
            }
        }

        private static bool TryReadStandardHidBattery(
            SafeFileHandle handle,
            string devicePath,
            IntPtr ppd,
            HidNative.HIDP_CAPS caps,
            HidNative.HIDP_REPORT_TYPE reportType,
            out int? percent,
            out bool? charging,
            out string protocolDetail)
        {
            percent = null;
            charging = null;
            protocolDetail = string.Empty;

            ushort valLen = reportType == HidNative.HIDP_REPORT_TYPE.HidP_Feature
                ? caps.NumberFeatureValueCaps
                : caps.NumberInputValueCaps;
            int reportLen = reportType == HidNative.HIDP_REPORT_TYPE.HidP_Feature
                ? caps.FeatureReportByteLength
                : caps.InputReportByteLength;

            if (valLen == 0 || reportLen <= 1) return false;

            HidNative.HIDP_VALUE_CAPS[] valCaps = new HidNative.HIDP_VALUE_CAPS[valLen];
            if (HidNative.HidP_GetValueCaps(reportType, valCaps, ref valLen, ppd) != HidNative.HIDP_STATUS_SUCCESS)
            {
                return false;
            }

            HidNative.HIDP_VALUE_CAPS? batteryCap = null;
            HidNative.HIDP_VALUE_CAPS? fullCap = null;

            for (int i = 0; i < valLen; i++)
            {
                HidNative.HIDP_VALUE_CAPS vc = valCaps[i];
                ushort uMin = vc.IsRange != 0 ? vc.UsageMin : vc.Usage;
                ushort uMax = vc.IsRange != 0 ? vc.UsageMax : vc.Usage;

                if (vc.UsagePage == 0x06 && uMin <= 0x20 && uMax >= 0x20)
                {
                    batteryCap = vc;
                    protocolDetail = "HID Battery Strength (0x06:0x20)";
                }
                else if ((vc.UsagePage == 0x85 || vc.UsagePage == 0x84) && uMin <= 0x66 && uMax >= 0x66)
                {
                    batteryCap = vc;
                    protocolDetail = "USB HID Power/Battery (0x85:0x66)";
                }
                else if (vc.UsagePage == 0x85 && uMin <= 0x67 && uMax >= 0x67)
                {
                    fullCap = vc;
                }
            }

            if (!batteryCap.HasValue) return false;

            byte[] report = new byte[reportLen];
            report[0] = batteryCap.Value.ReportID;

            SafeFileHandle activeHandle = handle;
            SafeFileHandle readFallbackHandle = null;
            try
            {
                bool gotReport = reportType == HidNative.HIDP_REPORT_TYPE.HidP_Feature
                    ? HidNative.HidD_GetFeature(activeHandle, report, report.Length)
                    : HidNative.HidD_GetInputReport(activeHandle, report, report.Length);

                if (!gotReport)
                {
                    readFallbackHandle = HidNative.CreateFileW(
                        devicePath,
                        HidNative.GENERIC_READ,
                        HidNative.FILE_SHARE_READ | HidNative.FILE_SHARE_WRITE,
                        IntPtr.Zero,
                        HidNative.OPEN_EXISTING,
                        0,
                        IntPtr.Zero);
                    if (!readFallbackHandle.IsInvalid)
                    {
                        activeHandle = readFallbackHandle;
                        report[0] = batteryCap.Value.ReportID;
                        gotReport = reportType == HidNative.HIDP_REPORT_TYPE.HidP_Feature
                            ? HidNative.HidD_GetFeature(activeHandle, report, report.Length)
                            : HidNative.HidD_GetInputReport(activeHandle, report, report.Length);
                    }
                }

                if (!gotReport) return false;

                ushort targetUsage = batteryCap.Value.UsagePage == 0x06 ? (ushort)0x20 : (ushort)0x66;
                uint rawVal;
                if (HidNative.HidP_GetUsageValue(
                    reportType,
                    batteryCap.Value.UsagePage,
                    batteryCap.Value.LinkCollection,
                    targetUsage,
                    out rawVal,
                    ppd,
                    report,
                    (uint)report.Length) != HidNative.HIDP_STATUS_SUCCESS)
                {
                    return false;
                }

                int pct;
                if (fullCap.HasValue)
                {
                    byte[] fullReport = new byte[reportLen];
                    fullReport[0] = fullCap.Value.ReportID;
                    bool okFull = reportType == HidNative.HIDP_REPORT_TYPE.HidP_Feature
                        ? HidNative.HidD_GetFeature(activeHandle, fullReport, fullReport.Length)
                        : HidNative.HidD_GetInputReport(activeHandle, fullReport, fullReport.Length);
                    uint fullVal = 100;
                    if (okFull && HidNative.HidP_GetUsageValue(
                        reportType,
                        0x85,
                        fullCap.Value.LinkCollection,
                        0x67,
                        out fullVal,
                        ppd,
                        fullReport,
                        (uint)fullReport.Length) == HidNative.HIDP_STATUS_SUCCESS && fullVal > 0)
                    {
                        pct = (int)Math.Round(rawVal * 100.0 / fullVal);
                    }
                    else
                    {
                        pct = ScaleLogicalValue((int)rawVal, batteryCap.Value.LogicalMin, batteryCap.Value.LogicalMax);
                    }
                }
                else
                {
                    pct = ScaleLogicalValue((int)rawVal, batteryCap.Value.LogicalMin, batteryCap.Value.LogicalMax);
                }

                if (pct < 0) pct = 0;
                if (pct > 100) pct = 100;
                percent = pct;

                // Check optional Charging button (0x85:0x44)
                ushort btnLen = reportType == HidNative.HIDP_REPORT_TYPE.HidP_Feature
                    ? caps.NumberFeatureButtonCaps
                    : caps.NumberInputButtonCaps;
                if (btnLen > 0)
                {
                    HidNative.HIDP_BUTTON_CAPS[] btnCaps = new HidNative.HIDP_BUTTON_CAPS[btnLen];
                    if (HidNative.HidP_GetButtonCaps(reportType, btnCaps, ref btnLen, ppd) == HidNative.HIDP_STATUS_SUCCESS)
                    {
                        for (int i = 0; i < btnLen; i++)
                        {
                            HidNative.HIDP_BUTTON_CAPS bc = btnCaps[i];
                            ushort bMin = bc.IsRange != 0 ? bc.UsageMin : bc.Usage;
                            ushort bMax = bc.IsRange != 0 ? bc.UsageMax : bc.Usage;
                            if (bc.UsagePage == 0x85 && bMin <= 0x44 && bMax >= 0x44)
                            {
                                byte[] chgReport = new byte[reportLen];
                                chgReport[0] = bc.ReportID;
                                bool okChg = reportType == HidNative.HIDP_REPORT_TYPE.HidP_Feature
                                    ? HidNative.HidD_GetFeature(activeHandle, chgReport, chgReport.Length)
                                    : HidNative.HidD_GetInputReport(activeHandle, chgReport, chgReport.Length);
                                if (okChg)
                                {
                                    ushort[] usages = new ushort[16];
                                    uint uCount = (uint)usages.Length;
                                    if (HidNative.HidP_GetUsages(reportType, 0x85, bc.LinkCollection, usages, ref uCount, ppd, chgReport, (uint)chgReport.Length) == HidNative.HIDP_STATUS_SUCCESS)
                                    {
                                        bool isChg = false;
                                        for (int k = 0; k < uCount; k++)
                                        {
                                            if (usages[k] == 0x44) isChg = true;
                                        }
                                        charging = isChg;
                                    }
                                }
                                break;
                            }
                        }
                    }
                }

                return true;
            }
            finally
            {
                if (readFallbackHandle != null)
                {
                    readFallbackHandle.Dispose();
                }
            }
        }

        private static int ScaleLogicalValue(int val, int min, int max)
        {
            if (max > min && !(min == 0 && max == 100))
            {
                return (int)Math.Round((val - min) * 100.0 / (max - min));
            }
            return val;
        }

        private static bool IsUserPeripheralVid(int vid, ushort usagePage, ushort usage)
        {
            // Exclude laptop internal HID sensors/touchscreens/system buttons unless clearly peripheral
            if (vid == 0x04F3 || vid == 0x06CB || vid == 0x27C6) return false; // Elan/Synaptics/Goodix touchpad/fingerprint
            if (usagePage == 0x01 && (usage == 0x02 || usage == 0x04 || usage == 0x05 || usage == 0x06)) return true; // Mouse/Joystick/Gamepad/Keyboard
            if (usagePage == 0x0C || usagePage == 0x0B || usagePage == 0x0D) return true; // Consumer/Telephony/Digitizer
            if (usagePage >= 0xFF00) return true; // Vendor wireless dongles
            return false;
        }

        private static string FormatUsageTag(ushort usagePage, ushort usage)
        {
            if (usagePage == 0x01)
            {
                if (usage == 0x02) return "鼠标";
                if (usage == 0x06) return "键盘";
                if (usage == 0x04 || usage == 0x05) return "手柄";
            }
            if (usagePage == 0x0C) return "媒体控制";
            if (usagePage == 0x0B) return "耳麦/通话";
            if (usagePage == 0x0D) return "触控/手写板";
            if (usagePage >= 0xFF00) return string.Format("厂商通道(0x{0:X4})", usagePage);
            return string.Format("HID(0x{0:X2}:0x{1:X2})", usagePage, usage);
        }

        private static string BuildHidName(string product, string manufacturer, int vid, int pid, ushort usagePage, ushort usage)
        {
            if (!string.IsNullOrWhiteSpace(product))
            {
                if (!string.IsNullOrWhiteSpace(manufacturer) &&
                    !product.StartsWith(manufacturer, StringComparison.OrdinalIgnoreCase) &&
                    manufacturer.Length <= 16)
                {
                    return manufacturer + " " + product;
                }
                return product;
            }
            if (!string.IsNullOrWhiteSpace(manufacturer))
            {
                return string.Format("{0} USB外设 ({1:X4})", manufacturer, pid);
            }
            return string.Format("USB 外设 ({0:X4}:{1:X4})", vid, pid);
        }

        private static DeviceCategory InferCategoryFromHid(ushort usagePage, ushort usage, string name)
        {
            DeviceCategory fallback = DeviceCategory.Other;
            if (usagePage == 0x01)
            {
                if (usage == 0x02) fallback = DeviceCategory.Mouse;
                else if (usage == 0x06) fallback = DeviceCategory.Keyboard;
                else if (usage == 0x04 || usage == 0x05) fallback = DeviceCategory.Gamepad;
            }
            else if (usagePage == 0x0B)
            {
                fallback = DeviceCategory.Headset;
            }
            else if (usagePage == 0x0D)
            {
                fallback = DeviceCategory.Stylus;
            }
            return DeviceBatteryInfo.InferCategoryFromName(name, fallback);
        }
    }
}
