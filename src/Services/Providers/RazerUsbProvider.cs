using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using VoltTray.Models;
using VoltTray.Services.Native;

namespace VoltTray.Services.Providers
{
    /// <summary>
    /// Native Razer USB 2.0 / 2.4GHz wireless battery reader (VID 0x1532).
    /// Sends standard read-only 90-byte Razer Feature Report (class 0x07, cmd 0x80 / 0x84).
    /// </summary>
    public class RazerUsbProvider : IBatteryProvider
    {
        private const int RazerVid = 0x1532;

        // Transaction IDs used by different Razer generations (wired, Hyperspeed dongle, newer V2/V3 dongles)
        private static readonly byte[] CandidateTxIds = new byte[] { 0x1F, 0x3F, 0xFF };

        public string ProviderName { get { return "Razer USB/2.4G Wireless"; } }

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
            HashSet<string> probedDevices = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < paths.Count; i++)
            {
                HidInterfaceInfo info = HidNative.InspectHidInterface(paths[i]);
                if (info == null || info.VendorId != RazerVid) continue;

                // Razer control feature reports are 91 bytes (Report ID 0 + 90 byte packet)
                if (info.FeatureReportLength != 91) continue;

                string devKey = string.Format("{0:X4}:{1}", info.ProductId, info.SerialNumber);
                if (probedDevices.Contains(devKey)) continue;

                try
                {
                    DeviceBatteryInfo dev = ProbeRazerDevice(info);
                    if (dev != null)
                    {
                        probedDevices.Add(devKey);
                        result.Devices.Add(dev);
                    }
                }
                catch
                {
                    // Ignore busy/non-wireless Razer interfaces
                }
            }

            return result;
        }

        private DeviceBatteryInfo ProbeRazerDevice(HidInterfaceInfo info)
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

                byte matchedTx = 0;
                byte[] battResp = null;

                for (int t = 0; t < CandidateTxIds.Length; t++)
                {
                    byte tx = CandidateTxIds[t];
                    byte[] resp = SendRazerFeatureQuery(handle, tx, 0x07, 0x80, 0x02);
                    if (resp != null)
                    {
                        matchedTx = tx;
                        battResp = resp;
                        break;
                    }
                }

                if (battResp == null) return null;

                // Payload byte index 9 (packet index 8 + 1 for report ID) = battery 0..255
                // Some wireless dongles return 0 when mouse is asleep/off; verify valid range
                int rawLevel = battResp[10]; // report[0]=0, packet[0..7]=header, packet[8]=arg0, packet[9]=arg1(battery)
                if (rawLevel == 0 && battResp[9] > 0)
                {
                    rawLevel = battResp[9];
                }

                int percent = (int)Math.Round(rawLevel * 100.0 / 255.0);
                if (percent < 0) percent = 0;
                if (percent > 100) percent = 100;

                bool? charging = null;
                byte[] chgResp = SendRazerFeatureQuery(handle, matchedTx, 0x07, 0x84, 0x02);
                if (chgResp != null)
                {
                    charging = (chgResp[10] != 0 || chgResp[9] != 0);
                }

                // If battery reports 0% and not charging on a sleeping wireless dongle, ignore false 0%
                if (rawLevel == 0 && (!charging.HasValue || !charging.Value))
                {
                    return null;
                }

                string name = !string.IsNullOrWhiteSpace(info.ProductName)
                    ? info.ProductName
                    : string.Format("Razer 无线外设 ({0:X4})", info.ProductId);

                DeviceBatteryInfo dev = new DeviceBatteryInfo();
                dev.Id = string.Format("razer:{0:X4}:{1}", info.ProductId, string.IsNullOrEmpty(info.SerialNumber) ? "0" : info.SerialNumber);
                dev.Name = name;
                dev.Category = DeviceBatteryInfo.InferCategoryFromName(name, DeviceCategory.Mouse);
                dev.Transport = ConnectionTransport.UsbWireless24G;
                dev.BatteryPercent = percent;
                dev.IsCharging = charging;
                dev.IsConnected = true;
                dev.LastUpdated = DateTime.Now;
                dev.ProtocolName = "Razer USB/2.4G";
                dev.VendorId = info.VendorId;
                dev.ProductId = info.ProductId;
                dev.Confidence = 92;
                dev.HardwareSummary = string.Format("Razer VID_1532 PID_{0:X4}", info.ProductId);
                dev.RawDiagnostic = string.Format("Tx=0x{0:X2}, Raw={1}/255", matchedTx, rawLevel);
                return dev;
            }
        }

        private static byte[] SendRazerFeatureQuery(SafeFileHandle handle, byte txId, byte cmdClass, byte cmdId, byte dataSize)
        {
            byte[] report = new byte[91];
            report[0] = 0x00; // Report ID
            report[1] = 0x00; // Status: New command
            report[2] = txId; // Transaction ID
            report[3] = 0x00; // Remaining packets hi
            report[4] = 0x00; // Remaining packets lo
            report[5] = 0x00; // Protocol type
            report[6] = dataSize; // Data size
            report[7] = cmdClass; // Command class
            report[8] = cmdId;    // Command ID
            // Bytes 9..88 are arguments (zeros)

            // CRC = XOR of packet bytes 2..87 (report bytes 3..88)
            byte crc = 0;
            for (int i = 3; i <= 88; i++)
            {
                crc ^= report[i];
            }
            report[89] = crc;
            report[90] = 0x00;

            if (!HidNative.HidD_SetFeature(handle, report, report.Length))
            {
                return null;
            }

            Thread.Sleep(35);

            byte[] resp = new byte[91];
            resp[0] = 0x00;
            if (!HidNative.HidD_GetFeature(handle, resp, resp.Length))
            {
                return null;
            }

            // Status 0x02 = Successful response, matching command class & ID
            if (resp[1] == 0x02 && resp[7] == cmdClass && resp[8] == cmdId)
            {
                return resp;
            }

            return null;
        }
    }
}
