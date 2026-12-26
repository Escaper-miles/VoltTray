using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using VoltTray.Models;
using VoltTray.Services.Native;

namespace VoltTray.Services.Providers
{
    /// <summary>
    /// Native Logitech HID++ 2.0 battery monitor for USB 2.0 Lightspeed / Unifying / Bolt receivers and wired USB devices.
    /// Strictly read-only queries using distinct software ID (0x0E).
    /// </summary>
    public class LogitechHidppProvider : IBatteryProvider
    {
        private const int LogitechVid = 0x046D;
        private const byte SwId = 0x0E;

        private const ushort FeatureRoot = 0x0000;
        private const ushort FeatureDeviceName = 0x0005;
        private const ushort FeatureBatteryStatus = 0x1000;
        private const ushort FeatureBatteryVoltage = 0x1001;
        private const ushort FeatureAdcMeasurement = 0x1002;
        private const ushort FeatureUnifiedBattery = 0x1004;

        private static readonly HashSet<int> ReceiverPids = new HashSet<int>
        {
            0xC517, 0xC52B, 0xC52E, 0xC52F, 0xC531, 0xC532, 0xC534, 0xC537,
            0xC539, 0xC53A, 0xC53D, 0xC53F, 0xC541, 0xC545, 0xC547, 0xC548,
            0xC54D, 0xC54E
        };

        // Calibrated Li-Ion discharge table for Logitech G wireless mice (mV -> %)
        private static readonly int[] LiIonVoltageTable = new int[]
        {
            4186, 4067, 3989, 3922, 3859, 3811, 3778, 3751, 3717, 3671, 3500
        };
        private static readonly int[] LiIonPercentTable = new int[]
        {
            100, 90, 80, 70, 60, 50, 40, 30, 20, 10, 0
        };

        public string ProviderName { get { return "Logitech HID++ 2.0 (USB 2.0)"; } }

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

            // Pick best HID++ channel per physical USB device (prefer Long 20-byte report 0x11 over Short 7-byte 0x10)
            Dictionary<string, HidInterfaceInfo> bestChannelByDevice =
                new Dictionary<string, HidInterfaceInfo>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < paths.Count; i++)
            {
                HidInterfaceInfo info = HidNative.InspectHidInterface(paths[i]);
                if (info == null || info.VendorId != LogitechVid) continue;

                // Skip Bluetooth HID++ if handled via BLE; focus on USB paths
                if (info.DevicePath.IndexOf("BTH", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    info.DevicePath.IndexOf("00001812", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }

                if (info.UsagePage != 0xFF00 && info.UsagePage != 0xFF43) continue;
                bool isLong = info.OutputReportLength == 20 && info.InputReportLength == 20;
                bool isShort = info.OutputReportLength == 7 && info.InputReportLength == 7;
                if (!isLong && !isShort) continue;

                string groupKey = ExtractUsbGroupKey(info.DevicePath, info.ProductId);
                HidInterfaceInfo existing;
                if (!bestChannelByDevice.TryGetValue(groupKey, out existing))
                {
                    bestChannelByDevice[groupKey] = info;
                }
                else if (isLong && existing.OutputReportLength < 20)
                {
                    bestChannelByDevice[groupKey] = info;
                }
            }

            foreach (KeyValuePair<string, HidInterfaceInfo> kv in bestChannelByDevice)
            {
                try
                {
                    ProbeHidppChannel(kv.Value, result);
                }
                catch
                {
                    // Never fail whole scan if one receiver is busy
                }
            }

            return result;
        }

        private void ProbeHidppChannel(HidInterfaceInfo channel, ProviderScanResult result)
        {
            using (SafeFileHandle handle = HidNative.CreateFileW(
                channel.DevicePath,
                HidNative.GENERIC_READ | HidNative.GENERIC_WRITE,
                HidNative.FILE_SHARE_READ | HidNative.FILE_SHARE_WRITE,
                IntPtr.Zero,
                HidNative.OPEN_EXISTING,
                HidNative.FILE_FLAG_OVERLAPPED,
                IntPtr.Zero))
            {
                if (handle.IsInvalid) return;

                HidNative.HidD_FlushQueue(handle);

                bool useLong = channel.OutputReportLength >= 20;
                bool isReceiver = ReceiverPids.Contains(channel.ProductId);

                List<byte> indicesToProbe = new List<byte>();
                if (isReceiver)
                {
                    // Receivers map paired devices on slots 1..6
                    for (byte slot = 1; slot <= 6; slot++)
                    {
                        indicesToProbe.Add(slot);
                    }
                }
                else
                {
                    // Direct wired / wireless dongle acting as single device
                    indicesToProbe.Add(0xFF);
                    indicesToProbe.Add(0x01);
                }

                for (int i = 0; i < indicesToProbe.Count; i++)
                {
                    byte devIdx = indicesToProbe[i];
                    DeviceBatteryInfo dev = ProbeSingleDeviceIndex(handle, channel, devIdx, useLong, isReceiver);
                    if (dev != null)
                    {
                        result.Devices.Add(dev);
                        if (!isReceiver && devIdx == 0xFF)
                        {
                            break;
                        }
                    }
                }
            }
        }

        private DeviceBatteryInfo ProbeSingleDeviceIndex(
            SafeFileHandle handle,
            HidInterfaceInfo channel,
            byte devIdx,
            bool useLong,
            bool isReceiver)
        {
            // Step 1: Ping Root feature (0x0000), function 1 (getProtocolVersion) with ping payload 0x5A
            byte[] pingResp = SendHidppRequest(handle, useLong, devIdx, 0x00, 0x01, new byte[] { 0x00, 0x00, 0x5A });
            if (pingResp == null || pingResp.Length < 7)
            {
                return null;
            }
            // If protocol version < 2, or ping echo failed
            if (pingResp[4] < 2)
            {
                return null;
            }

            // Step 2: Query device name & device type via feature 0x0005 if available
            string deviceName = !string.IsNullOrWhiteSpace(channel.ProductName)
                ? channel.ProductName
                : string.Format("Logitech 外设 ({0:X4})", channel.ProductId);
            DeviceCategory category = DeviceCategory.Other;

            byte nameFeatureIdx = GetFeatureIndex(handle, useLong, devIdx, FeatureDeviceName);
            if (nameFeatureIdx != 0)
            {
                string queriedName = QueryDeviceName(handle, useLong, devIdx, nameFeatureIdx);
                if (!string.IsNullOrWhiteSpace(queriedName))
                {
                    deviceName = queriedName;
                }
                category = QueryDeviceType(handle, useLong, devIdx, nameFeatureIdx);
            }
            category = DeviceBatteryInfo.InferCategoryFromName(deviceName, category);

            // Step 3: Try UnifiedBattery (0x1004), BatteryStatus (0x1000), BatteryVoltage (0x1001), ADC (0x1002)
            int? percent = null;
            bool? charging = null;
            int? voltageMv = null;
            string protoTag = "Logitech HID++ 2.0";

            byte unifiedIdx = GetFeatureIndex(handle, useLong, devIdx, FeatureUnifiedBattery);
            if (unifiedIdx != 0)
            {
                byte[] r = SendHidppRequest(handle, useLong, devIdx, unifiedIdx, 0x01, null);
                if (r != null && r.Length >= 7)
                {
                    int soc = r[4];
                    byte levelBits = r[5];
                    byte chgState = r[6];

                    if (soc > 0 && soc <= 100)
                    {
                        percent = soc;
                    }
                    else
                    {
                        if ((levelBits & 0x08) != 0) percent = 95;
                        else if ((levelBits & 0x04) != 0) percent = 60;
                        else if ((levelBits & 0x02) != 0) percent = 20;
                        else if ((levelBits & 0x01) != 0) percent = 5;
                    }
                    charging = (chgState == 1 || chgState == 2 || chgState == 3 || chgState == 4);
                    protoTag = "Logitech HID++ Unified";
                }
            }

            if (!percent.HasValue)
            {
                byte battIdx = GetFeatureIndex(handle, useLong, devIdx, FeatureBatteryStatus);
                if (battIdx != 0)
                {
                    byte[] r = SendHidppRequest(handle, useLong, devIdx, battIdx, 0x00, null);
                    if (r != null && r.Length >= 7)
                    {
                        int soc = r[4];
                        byte status = r[6];
                        if (soc >= 0 && soc <= 100)
                        {
                            percent = soc;
                            charging = (status == 1 || status == 2 || status == 3 || status == 4);
                            protoTag = "Logitech HID++ Battery";
                        }
                    }
                }
            }

            if (!percent.HasValue)
            {
                byte voltIdx = GetFeatureIndex(handle, useLong, devIdx, FeatureBatteryVoltage);
                if (voltIdx == 0)
                {
                    voltIdx = GetFeatureIndex(handle, useLong, devIdx, FeatureAdcMeasurement);
                }
                if (voltIdx != 0)
                {
                    byte[] r = SendHidppRequest(handle, useLong, devIdx, voltIdx, 0x00, null);
                    if (r != null && r.Length >= 7)
                    {
                        int mv = (r[4] << 8) | r[5];
                        byte flags = r[6];
                        if (mv > 500 && mv < 6000)
                        {
                            voltageMv = mv;
                            percent = EstimatePercentFromVoltage(mv);
                            charging = (flags & 0x80) != 0;
                            protoTag = "Logitech HID++ Voltage";
                        }
                    }
                }
            }

            if (!percent.HasValue)
            {
                return null;
            }

            DeviceBatteryInfo info = new DeviceBatteryInfo();
            info.Id = string.Format("logi:{0:X4}:slot{1}", channel.ProductId, devIdx);
            info.Name = deviceName;
            info.Category = category;
            info.Transport = isReceiver ? ConnectionTransport.UsbWireless24G : ConnectionTransport.UsbHid;
            info.BatteryPercent = percent.Value;
            info.IsCharging = charging;
            info.VoltageMv = voltageMv;
            info.IsConnected = true;
            info.LastUpdated = DateTime.Now;
            info.ProtocolName = protoTag;
            info.VendorId = channel.VendorId;
            info.ProductId = channel.ProductId;
            info.Confidence = 95;
            info.HardwareSummary = string.Format("Logitech USB {0:X4} #{1}", channel.ProductId, devIdx);
            info.RawDiagnostic = string.Format("PID=0x{0:X4}, Slot={1}, Voltage={2}mV",
                channel.ProductId, devIdx, voltageMv.HasValue ? voltageMv.Value.ToString() : "N/A");
            return info;
        }

        private byte GetFeatureIndex(SafeFileHandle handle, bool useLong, byte devIdx, ushort featureId)
        {
            byte hi = (byte)((featureId >> 8) & 0xFF);
            byte lo = (byte)(featureId & 0xFF);
            byte[] resp = SendHidppRequest(handle, useLong, devIdx, 0x00, 0x00, new byte[] { hi, lo, 0x00 });
            if (resp != null && resp.Length >= 5)
            {
                return resp[4];
            }
            return 0;
        }

        private string QueryDeviceName(SafeFileHandle handle, bool useLong, byte devIdx, byte nameFeatureIdx)
        {
            byte[] lenResp = SendHidppRequest(handle, useLong, devIdx, nameFeatureIdx, 0x00, null);
            if (lenResp == null || lenResp.Length < 5) return string.Empty;
            int totalLen = lenResp[4];
            if (totalLen <= 0 || totalLen > 64) return string.Empty;

            StringBuilder sb = new StringBuilder(totalLen);
            int chunkMax = useLong ? 16 : 3;
            int offset = 0;

            while (offset < totalLen)
            {
                byte[] chunkResp = SendHidppRequest(handle, useLong, devIdx, nameFeatureIdx, 0x01, new byte[] { (byte)offset });
                if (chunkResp == null || chunkResp.Length < 5) break;

                int available = Math.Min(chunkMax, chunkResp.Length - 4);
                int toTake = Math.Min(available, totalLen - offset);
                for (int i = 0; i < toTake; i++)
                {
                    byte b = chunkResp[4 + i];
                    if (b == 0) break;
                    sb.Append((char)b);
                }
                offset += toTake;
                if (toTake == 0) break;
            }

            return sb.ToString().Trim();
        }

        private DeviceCategory QueryDeviceType(SafeFileHandle handle, bool useLong, byte devIdx, byte nameFeatureIdx)
        {
            byte[] resp = SendHidppRequest(handle, useLong, devIdx, nameFeatureIdx, 0x02, null);
            if (resp == null || resp.Length < 5) return DeviceCategory.Other;
            switch (resp[4])
            {
                case 0:
                case 2:
                    return DeviceCategory.Keyboard;
                case 3:
                case 4:
                case 5:
                    return DeviceCategory.Mouse;
                case 8:
                    return DeviceCategory.Headset;
                default:
                    return DeviceCategory.Other;
            }
        }

        private byte[] SendHidppRequest(SafeFileHandle handle, bool useLong, byte devIdx, byte featureIdx, byte funcIdx, byte[] args)
        {
            int len = useLong ? 20 : 7;
            byte[] req = new byte[len];
            req[0] = useLong ? (byte)0x11 : (byte)0x10;
            req[1] = devIdx;
            req[2] = featureIdx;
            req[3] = (byte)(((funcIdx & 0x0F) << 4) | (SwId & 0x0F));
            if (args != null)
            {
                int copy = Math.Min(args.Length, len - 4);
                Array.Copy(args, 0, req, 4, copy);
            }

            if (!HidNative.WriteOverlapped(handle, req, 150))
            {
                return null;
            }

            // Read up to 6 packets to skip unrelated notifications or other SW_ID responses
            byte[] resp = new byte[len];
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(260);
            for (int attempt = 0; attempt < 6; attempt++)
            {
                int remaining = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
                if (remaining <= 10) break;

                int read = HidNative.ReadOverlapped(handle, resp, Math.Min(remaining, 140));
                if (read < 7) break;

                // Match device index (accept 0xFF or exact slot)
                if (resp[1] != devIdx && !(devIdx == 0xFF && resp[1] == 0x00))
                {
                    continue;
                }

                // HID++ 1.0 or 2.0 error reply
                if (resp[2] == 0x8F || resp[2] == 0xFF)
                {
                    return null;
                }

                if (resp[2] == featureIdx && resp[3] == req[3])
                {
                    return resp;
                }
            }

            return null;
        }

        private static int EstimatePercentFromVoltage(int mv)
        {
            // Single AA battery (Alkaline / NiMH) range
            if (mv <= 2000)
            {
                if (mv >= 1550) return 100;
                if (mv <= 1050) return 0;
                return (int)Math.Round((mv - 1050) * 100.0 / 500.0);
            }

            // Standard 3.7V Li-Ion / Li-Po curve
            if (mv >= LiIonVoltageTable[0]) return 100;
            int last = LiIonVoltageTable.Length - 1;
            if (mv <= LiIonVoltageTable[last]) return 0;

            for (int i = 0; i < last; i++)
            {
                if (mv <= LiIonVoltageTable[i] && mv >= LiIonVoltageTable[i + 1])
                {
                    double frac = (double)(mv - LiIonVoltageTable[i + 1]) / (LiIonVoltageTable[i] - LiIonVoltageTable[i + 1]);
                    return (int)Math.Round(LiIonPercentTable[i + 1] + frac * (LiIonPercentTable[i] - LiIonPercentTable[i + 1]));
                }
            }
            return 50;
        }

        private static string ExtractUsbGroupKey(string devicePath, int pid)
        {
            // Group multiple collections belonging to the same USB dongle
            int hashIdx = devicePath.IndexOf('#');
            if (hashIdx >= 0)
            {
                string[] parts = devicePath.Split('#');
                if (parts.Length >= 3)
                {
                    return string.Format("{0:X4}:{1}", pid, parts[2]);
                }
            }
            return pid.ToString("X4");
        }
    }
}
