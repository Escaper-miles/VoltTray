using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using VoltTray.Models;
using VoltTray.Services.Native;

namespace VoltTray.Services.Providers
{
    [DataContract]
    public class CustomUsbProtocolRule
    {
        [DataMember] public string Name { get; set; }
        [DataMember] public string Category { get; set; }
        [DataMember] public string VendorIdHex { get; set; }
        [DataMember] public string ProductIdHex { get; set; }
        [DataMember] public string UsagePageHex { get; set; }
        [DataMember] public string Mode { get; set; } // "Feature" or "OutputInput"
        [DataMember] public int ReportLength { get; set; }
        [DataMember] public int[] RequestBytes { get; set; }
        [DataMember] public int ResponseBatteryIndex { get; set; }
        [DataMember] public int MaxRawValue { get; set; }
        [DataMember] public int ResponseChargingIndex { get; set; }
        [DataMember] public int ChargingMask { get; set; }
    }

    [DataContract]
    public class CustomUsbProtocolConfig
    {
        [DataMember]
        public List<CustomUsbProtocolRule> Rules { get; set; }

        public CustomUsbProtocolConfig()
        {
            Rules = new List<CustomUsbProtocolRule>();
        }
    }

    /// <summary>
    /// Built-in safe rules for select SteelSeries / HyperX USB 2.4G wireless dongles
    /// PLUS offline user-extensible JSON rules (%LOCALAPPDATA%\VoltTray\custom_usb_protocols.json).
    /// </summary>
    public class CustomUsbProtocolProvider : IBatteryProvider
    {
        public string ProviderName { get { return "USB 2.4G Vendor & Custom Rules"; } }

        public bool IsEnabled(AppSettings settings)
        {
            return settings != null && settings.EnableUsb;
        }

        public static void EnsureExampleFileExists()
        {
            try
            {
                string examplePath = Path.Combine(AppSettings.GetConfigDirectory(), "custom_usb_protocols.example.json");
                if (!File.Exists(examplePath))
                {
                    string sample =
                        "{\r\n" +
                        "  \"Rules\": [\r\n" +
                        "    {\r\n" +
                        "      \"Name\": \"示例：自定义 2.4G 鼠标（重命名本文件为 custom_usb_protocols.json 生效）\",\r\n" +
                        "      \"Category\": \"Mouse\",\r\n" +
                        "      \"VendorIdHex\": \"1234\",\r\n" +
                        "      \"ProductIdHex\": \"5678\",\r\n" +
                        "      \"UsagePageHex\": \"FF00\",\r\n" +
                        "      \"Mode\": \"OutputInput\",\r\n" +
                        "      \"ReportLength\": 65,\r\n" +
                        "      \"RequestBytes\": [0, 131, 0],\r\n" +
                        "      \"ResponseBatteryIndex\": 4,\r\n" +
                        "      \"MaxRawValue\": 100,\r\n" +
                        "      \"ResponseChargingIndex\": 5,\r\n" +
                        "      \"ChargingMask\": 1\r\n" +
                        "    }\r\n" +
                        "  ]\r\n" +
                        "}\r\n";
                    File.WriteAllText(examplePath, sample, new UTF8Encoding(false));
                }
            }
            catch
            {
            }
        }

        public Task<ProviderScanResult> ScanAsync()
        {
            return Task.Run(new Func<ProviderScanResult>(ScanSync));
        }

        private ProviderScanResult ScanSync()
        {
            ProviderScanResult result = new ProviderScanResult();
            List<CustomUsbProtocolRule> rules = LoadRules();
            if (rules.Count == 0) return result;

            List<string> paths = HidNative.EnumerateHidDevicePaths();
            if (paths.Count == 0) return result;

            List<HidInterfaceInfo> inspected = new List<HidInterfaceInfo>();
            HashSet<int> targetVids = new HashSet<int>();
            for (int r = 0; r < rules.Count; r++)
            {
                int vid = ParseHex(rules[r].VendorIdHex);
                if (vid > 0) targetVids.Add(vid);
            }

            for (int i = 0; i < paths.Count; i++)
            {
                HidInterfaceInfo info = HidNative.InspectHidInterface(paths[i]);
                if (info != null && targetVids.Contains(info.VendorId))
                {
                    inspected.Add(info);
                }
            }

            HashSet<string> matched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int r = 0; r < rules.Count; r++)
            {
                CustomUsbProtocolRule rule = rules[r];
                int vid = ParseHex(rule.VendorIdHex);
                int pid = ParseHex(rule.ProductIdHex);
                int usagePage = ParseHex(rule.UsagePageHex);
                if (vid <= 0 || pid <= 0) continue;

                for (int i = 0; i < inspected.Count; i++)
                {
                    HidInterfaceInfo info = inspected[i];
                    if (info.VendorId != vid || info.ProductId != pid) continue;
                    if (usagePage > 0 && info.UsagePage != usagePage) continue;

                    string key = string.Format("custom:{0:X4}:{1:X4}", vid, pid);
                    if (matched.Contains(key)) continue;

                    try
                    {
                        DeviceBatteryInfo dev = ExecuteRule(rule, info);
                        if (dev != null)
                        {
                            matched.Add(key);
                            result.Devices.Add(dev);
                        }
                    }
                    catch
                    {
                    }
                }
            }

            return result;
        }

        private static DeviceBatteryInfo ExecuteRule(CustomUsbProtocolRule rule, HidInterfaceInfo info)
        {
            if (rule.RequestBytes == null || rule.RequestBytes.Length == 0) return null;

            bool isFeature = string.Equals(rule.Mode, "Feature", StringComparison.OrdinalIgnoreCase);
            int reportLen = rule.ReportLength > 0
                ? rule.ReportLength
                : (isFeature ? info.FeatureReportLength : Math.Max(info.OutputReportLength, info.InputReportLength));

            if (reportLen <= rule.ResponseBatteryIndex || reportLen < 2) return null;

            byte[] req = new byte[reportLen];
            int copyLen = Math.Min(rule.RequestBytes.Length, reportLen);
            for (int i = 0; i < copyLen; i++)
            {
                req[i] = (byte)(rule.RequestBytes[i] & 0xFF);
            }

            byte[] resp = new byte[reportLen];

            if (isFeature)
            {
                using (SafeFileHandle handle = HidNative.CreateFileW(
                    info.DevicePath,
                    0,
                    HidNative.FILE_SHARE_READ | HidNative.FILE_SHARE_WRITE,
                    IntPtr.Zero,
                    HidNative.OPEN_EXISTING,
                    0,
                    IntPtr.Zero))
                {
                    if (handle.IsInvalid) return null;
                    if (!HidNative.HidD_SetFeature(handle, req, req.Length)) return null;
                    Thread.Sleep(30);
                    resp[0] = req[0];
                    if (!HidNative.HidD_GetFeature(handle, resp, resp.Length)) return null;
                }
            }
            else
            {
                using (SafeFileHandle handle = HidNative.CreateFileW(
                    info.DevicePath,
                    HidNative.GENERIC_READ | HidNative.GENERIC_WRITE,
                    HidNative.FILE_SHARE_READ | HidNative.FILE_SHARE_WRITE,
                    IntPtr.Zero,
                    HidNative.OPEN_EXISTING,
                    HidNative.FILE_FLAG_OVERLAPPED,
                    IntPtr.Zero))
                {
                    if (handle.IsInvalid) return null;
                    HidNative.HidD_FlushQueue(handle);
                    if (!HidNative.WriteOverlapped(handle, req, 150)) return null;
                    int read = HidNative.ReadOverlapped(handle, resp, 220);
                    if (read <= rule.ResponseBatteryIndex) return null;
                }
            }

            int raw = resp[rule.ResponseBatteryIndex];
            int maxRaw = rule.MaxRawValue > 0 ? rule.MaxRawValue : 100;
            if (raw > maxRaw && maxRaw == 100) return null;

            int pct = (int)Math.Round(raw * 100.0 / maxRaw);
            if (pct < 0) pct = 0;
            if (pct > 100) pct = 100;

            bool? charging = null;
            if (rule.ResponseChargingIndex > 0 && rule.ResponseChargingIndex < resp.Length)
            {
                int mask = rule.ChargingMask > 0 ? rule.ChargingMask : 1;
                charging = (resp[rule.ResponseChargingIndex] & mask) != 0;
            }

            string name = !string.IsNullOrWhiteSpace(rule.Name)
                ? rule.Name
                : (!string.IsNullOrWhiteSpace(info.ProductName) ? info.ProductName : string.Format("USB 外设 ({0:X4}:{1:X4})", info.VendorId, info.ProductId));

            DeviceBatteryInfo dev = new DeviceBatteryInfo();
            dev.Id = string.Format("custom:{0:X4}:{1:X4}", info.VendorId, info.ProductId);
            dev.Name = name;
            dev.Category = ParseCategory(rule.Category, name);
            dev.Transport = ConnectionTransport.UsbWireless24G;
            dev.BatteryPercent = pct;
            dev.IsCharging = charging;
            dev.IsConnected = true;
            dev.LastUpdated = DateTime.Now;
            dev.ProtocolName = "USB 2.4G 厂商协议";
            dev.VendorId = info.VendorId;
            dev.ProductId = info.ProductId;
            dev.Confidence = 90;
            dev.HardwareSummary = string.Format("VID_{0:X4} PID_{1:X4}", info.VendorId, info.ProductId);
            return dev;
        }

        private static List<CustomUsbProtocolRule> LoadRules()
        {
            List<CustomUsbProtocolRule> rules = new List<CustomUsbProtocolRule>();

            // Built-in safe read-only rules for popular SteelSeries Wireless headsets (VID 1038)
            // SteelSeries Arctis 7 (2019) / Arctis 9 / Arctis 1 Wireless / Arctis 7P / 7X
            rules.Add(new CustomUsbProtocolRule
            {
                Name = "SteelSeries Arctis 7 Wireless",
                Category = "Headset",
                VendorIdHex = "1038",
                ProductIdHex = "12AD",
                UsagePageHex = "FFC0",
                Mode = "OutputInput",
                ReportLength = 32,
                RequestBytes = new int[] { 0x06, 0x18 },
                ResponseBatteryIndex = 2,
                MaxRawValue = 100,
                ResponseChargingIndex = -1
            });
            rules.Add(new CustomUsbProtocolRule
            {
                Name = "SteelSeries Arctis 1 Wireless",
                Category = "Headset",
                VendorIdHex = "1038",
                ProductIdHex = "12B3",
                UsagePageHex = "FFC0",
                Mode = "OutputInput",
                ReportLength = 32,
                RequestBytes = new int[] { 0x06, 0x12 },
                ResponseBatteryIndex = 3,
                MaxRawValue = 100,
                ResponseChargingIndex = -1
            });
            rules.Add(new CustomUsbProtocolRule
            {
                Name = "SteelSeries Arctis Nova 7",
                Category = "Headset",
                VendorIdHex = "1038",
                ProductIdHex = "2202",
                UsagePageHex = "FFC0",
                Mode = "OutputInput",
                ReportLength = 65,
                RequestBytes = new int[] { 0x00, 0xB0 },
                ResponseBatteryIndex = 3,
                MaxRawValue = 4,
                ResponseChargingIndex = 4,
                ChargingMask = 0x01
            });

            // User-defined custom JSON rules
            try
            {
                string userPath = Path.Combine(AppSettings.GetConfigDirectory(), "custom_usb_protocols.json");
                if (File.Exists(userPath))
                {
                    byte[] bytes = File.ReadAllBytes(userPath);
                    using (MemoryStream ms = new MemoryStream(bytes))
                    {
                        DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(CustomUsbProtocolConfig));
                        CustomUsbProtocolConfig cfg = ser.ReadObject(ms) as CustomUsbProtocolConfig;
                        if (cfg != null && cfg.Rules != null)
                        {
                            for (int i = 0; i < cfg.Rules.Count; i++)
                            {
                                if (cfg.Rules[i] != null) rules.Add(cfg.Rules[i]);
                            }
                        }
                    }
                }
            }
            catch
            {
            }

            return rules;
        }

        private static int ParseHex(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return 0;
            string s = hex.Trim();
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s.Substring(2);
            int val;
            if (int.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out val))
            {
                return val;
            }
            return 0;
        }

        private static DeviceCategory ParseCategory(string cat, string name)
        {
            if (!string.IsNullOrWhiteSpace(cat))
            {
                DeviceCategory parsed;
                if (Enum.TryParse<DeviceCategory>(cat, true, out parsed))
                {
                    return parsed;
                }
            }
            return DeviceBatteryInfo.InferCategoryFromName(name, DeviceCategory.Other);
        }
    }
}
