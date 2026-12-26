using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using VoltTray.Models;
using VoltTray.Services.Native;

namespace VoltTray.Services.Providers
{
    public class BluetoothPnpProvider : IBatteryProvider
    {
        private static readonly Guid RootComputerContainer = new Guid("00000000-0000-0000-FFFF-FFFFFFFFFFFF");

        public string ProviderName { get { return "Bluetooth PnP"; } }

        public bool IsEnabled(AppSettings settings)
        {
            return settings != null && settings.EnableBluetooth;
        }

        private class ContainerBucket
        {
            public string ContainerId;
            public string BestName;
            public int BestNameScore;
            public int? BatteryPercent;
            public bool AnyConnected;
            public bool HasExplicitConnectedFlag;
            public bool IsBle;
            public uint? ClassOfDevice;
            public string BluetoothAddress;
            public List<string> DeviceIds;

            public ContainerBucket()
            {
                DeviceIds = new List<string>();
                BestNameScore = -1;
            }
        }

        public Task<ProviderScanResult> ScanAsync()
        {
            return Task.Run(new Func<ProviderScanResult>(ScanSync));
        }

        private ProviderScanResult ScanSync()
        {
            ProviderScanResult result = new ProviderScanResult();
            Dictionary<string, ContainerBucket> buckets = new Dictionary<string, ContainerBucket>(StringComparer.OrdinalIgnoreCase);

            string[] enumerators = new string[] { "BTHENUM", "BTHLE", "BTHLEDEVICE" };
            HashSet<string> seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int e = 0; e < enumerators.Length; e++)
            {
                string enumerator = enumerators[e];
                List<string> ids = CfgMgr32Native.GetPresentDeviceIds(enumerator);
                for (int i = 0; i < ids.Count; i++)
                {
                    string devId = ids[i];
                    if (seenIds.Add(devId))
                    {
                        InspectNode(devId, enumerator != "BTHENUM", buckets);
                    }
                }
            }

            // Also inspect present HID nodes backed by Bluetooth (some BLE mice/keyboards attach battery on HID or sibling)
            List<string> hidIds = CfgMgr32Native.GetPresentDeviceIds("HID");
            for (int i = 0; i < hidIds.Count; i++)
            {
                string devId = hidIds[i];
                string upper = devId.ToUpperInvariant();
                if (upper.Contains("00001812") || upper.Contains("BTHENUM") || upper.Contains("BTHLE"))
                {
                    if (seenIds.Add(devId))
                    {
                        InspectNode(devId, upper.Contains("00001812") || upper.Contains("BTHLE"), buckets);
                    }
                }
            }

            foreach (KeyValuePair<string, ContainerBucket> kv in buckets)
            {
                ContainerBucket b = kv.Value;
                if (string.IsNullOrWhiteSpace(b.BestName)) continue;

                // Skip Bluetooth host adapters / local enumerators
                string lowerName = b.BestName.ToLowerInvariant();
                if (lowerName.Contains("bluetooth enumerator") ||
                    lowerName.Contains("microsoft bluetooth") ||
                    lowerName.Contains("generic bluetooth") ||
                    lowerName.Contains("wireless bluetooth") ||
                    lowerName == "bluetooth")
                {
                    continue;
                }

                bool connected = b.HasExplicitConnectedFlag ? b.AnyConnected : true;
                if (!connected)
                {
                    continue;
                }

                string cleanName = CleanBluetoothName(b.BestName);
                DeviceCategory cat = InferCategoryFromCoD(b.ClassOfDevice);
                cat = DeviceBatteryInfo.InferCategoryFromName(cleanName, cat);

                if (b.BatteryPercent.HasValue)
                {
                    DeviceBatteryInfo info = new DeviceBatteryInfo();
                    info.Id = "bt:" + b.ContainerId.ToLowerInvariant();
                    info.Name = cleanName;
                    info.Category = cat;
                    info.Transport = b.IsBle ? ConnectionTransport.BluetoothLE : ConnectionTransport.BluetoothClassic;
                    info.BatteryPercent = ClampPercent(b.BatteryPercent.Value);
                    info.IsConnected = true;
                    info.LastUpdated = DateTime.Now;
                    info.ProtocolName = b.IsBle ? "BLE PnP 电池" : "蓝牙 HFP/PnP";
                    info.ContainerId = b.ContainerId;
                    info.Confidence = 85;
                    info.HardwareSummary = string.IsNullOrEmpty(b.BluetoothAddress)
                        ? (b.IsBle ? "Bluetooth LE" : "Bluetooth Classic")
                        : ("BT " + FormatBtAddress(b.BluetoothAddress));
                    info.RawDiagnostic = string.Format("Container={0}, Nodes={1}, CoD={2}",
                        b.ContainerId, b.DeviceIds.Count, b.ClassOfDevice.HasValue ? b.ClassOfDevice.Value.ToString("X6") : "N/A");
                    result.Devices.Add(info);
                }
                else
                {
                    DiscoveredPeripheralInfo disc = new DiscoveredPeripheralInfo();
                    disc.Key = "bt:" + b.ContainerId.ToLowerInvariant();
                    disc.Name = cleanName;
                    disc.Transport = b.IsBle ? "低功耗蓝牙 (BLE)" : "经典蓝牙";
                    disc.UsageSummary = b.ClassOfDevice.HasValue ? ("CoD 0x" + b.ClassOfDevice.Value.ToString("X6")) : "Bluetooth";
                    disc.Note = "已连接，系统 PnP 未报告电量（可能设备不支持 HFP/BAS 电量广播）";
                    result.DiscoveredPeripherals.Add(disc);
                }
            }

            return result;
        }

        private void InspectNode(string devId, bool isBleHint, Dictionary<string, ContainerBucket> buckets)
        {
            uint devInst;
            if (CfgMgr32Native.CM_Locate_DevNodeW(out devInst, devId, CfgMgr32Native.CM_LOCATE_DEVNODE_NORMAL) != CfgMgr32Native.CR_SUCCESS)
            {
                return;
            }

            bool? isPresent = CfgMgr32Native.GetPropertyBool(devInst, CfgMgr32Native.DEVPKEY_Device_IsPresent);
            if (isPresent.HasValue && !isPresent.Value)
            {
                return;
            }

            Guid? containerGuid = CfgMgr32Native.GetPropertyGuid(devInst, CfgMgr32Native.DEVPKEY_Device_ContainerId);
            if (!containerGuid.HasValue || containerGuid.Value == Guid.Empty || containerGuid.Value == RootComputerContainer)
            {
                return;
            }

            string cid = containerGuid.Value.ToString("D");
            ContainerBucket bucket;
            if (!buckets.TryGetValue(cid, out bucket))
            {
                bucket = new ContainerBucket();
                bucket.ContainerId = cid;
                buckets[cid] = bucket;
            }

            bucket.DeviceIds.Add(devId);
            if (isBleHint) bucket.IsBle = true;

            bool? isConnected = CfgMgr32Native.GetPropertyBool(devInst, CfgMgr32Native.DEVPKEY_Device_IsConnected);
            if (isConnected.HasValue)
            {
                bucket.HasExplicitConnectedFlag = true;
                if (isConnected.Value) bucket.AnyConnected = true;
            }

            byte? battery = CfgMgr32Native.GetPropertyByte(devInst, CfgMgr32Native.DEVPKEY_Bluetooth_Battery);
            if (battery.HasValue && battery.Value <= 100)
            {
                bucket.BatteryPercent = battery.Value;
            }

            uint? cod = CfgMgr32Native.GetPropertyUInt32(devInst, CfgMgr32Native.DEVPKEY_Bluetooth_ClassOfDevice);
            if (cod.HasValue && cod.Value != 0 && !bucket.ClassOfDevice.HasValue)
            {
                bucket.ClassOfDevice = cod.Value;
            }

            if (string.IsNullOrEmpty(bucket.BluetoothAddress))
            {
                string addr = CfgMgr32Native.GetPropertyString(devInst, CfgMgr32Native.DEVPKEY_Bluetooth_DeviceAddress);
                if (!string.IsNullOrEmpty(addr))
                {
                    bucket.BluetoothAddress = addr;
                }
            }

            string friendly = CfgMgr32Native.GetPropertyString(devInst, CfgMgr32Native.DEVPKEY_Device_FriendlyName);
            string desc = CfgMgr32Native.GetPropertyString(devInst, CfgMgr32Native.DEVPKEY_Device_DeviceDesc);
            ConsiderName(bucket, friendly, true);
            ConsiderName(bucket, desc, false);
        }

        private void ConsiderName(ContainerBucket bucket, string candidate, bool isFriendly)
        {
            if (string.IsNullOrWhiteSpace(candidate)) return;
            string trimmed = candidate.Trim();
            string lower = trimmed.ToLowerInvariant();

            if (lower.StartsWith("hid-") || lower.StartsWith("hid ") ||
                lower.Contains("generic attribute") ||
                lower.Contains("gatt") ||
                lower.Contains("device information service") ||
                lower.Contains("battery service") ||
                lower.Contains("system-defined") ||
                lower.Contains("avrcp") ||
                lower.Contains("microsoft bluetooth") ||
                lower.Contains("bluetooth device") ||
                lower.Contains("usb input device") ||
                lower.Contains("符合 hid"))
            {
                return;
            }

            int score = isFriendly ? 20 : 10;
            if (!lower.Contains("hands-free") && !lower.Contains("stereo") && !lower.Contains("ag audio"))
            {
                score += 10;
            }
            if (trimmed.Length >= 3 && trimmed.Length <= 48)
            {
                score += 5;
            }

            if (score > bucket.BestNameScore)
            {
                bucket.BestNameScore = score;
                bucket.BestName = trimmed;
            }
        }

        private static string CleanBluetoothName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "蓝牙外设";
            string[] suffixes = new string[]
            {
                " Hands-Free AG Audio",
                " Hands-Free HF Audio",
                " Hands-Free",
                " Stereo",
                " Avrcp Transport",
                " LE"
            };
            string cleaned = name.Trim();
            for (int i = 0; i < suffixes.Length; i++)
            {
                if (cleaned.EndsWith(suffixes[i], StringComparison.OrdinalIgnoreCase) && cleaned.Length > suffixes[i].Length + 2)
                {
                    cleaned = cleaned.Substring(0, cleaned.Length - suffixes[i].Length).Trim();
                }
            }
            return cleaned;
        }

        private static DeviceCategory InferCategoryFromCoD(uint? cod)
        {
            if (!cod.HasValue) return DeviceCategory.Other;
            uint v = cod.Value;
            uint major = (v >> 8) & 0x1F;
            uint minor = (v >> 2) & 0x3F;

            if (major == 0x04) // Audio/Video
            {
                if (minor == 0x05) return DeviceCategory.Speaker;
                return DeviceCategory.Headset;
            }
            if (major == 0x05) // Peripheral
            {
                uint top = minor & 0x30;
                uint low = minor & 0x0F;
                if (low == 0x01 || low == 0x02) return DeviceCategory.Gamepad;
                if (top == 0x20) return DeviceCategory.Mouse;
                if (top == 0x10) return DeviceCategory.Keyboard;
                if (top == 0x30) return DeviceCategory.Keyboard; // Combo
                if (low == 0x05) return DeviceCategory.Stylus;
            }
            if (major == 0x07)
            {
                return DeviceCategory.Wearable;
            }
            return DeviceCategory.Other;
        }

        private static string FormatBtAddress(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            string clean = raw.Replace(":", "").Replace("-", "").Trim();
            if (clean.Length == 12)
            {
                return string.Format("{0}:{1}:{2}:{3}:{4}:{5}",
                    clean.Substring(0, 2), clean.Substring(2, 2), clean.Substring(4, 2),
                    clean.Substring(6, 2), clean.Substring(8, 2), clean.Substring(10, 2));
            }
            return raw;
        }

        private static int ClampPercent(int val)
        {
            if (val < 0) return 0;
            if (val > 100) return 100;
            return val;
        }
    }
}
