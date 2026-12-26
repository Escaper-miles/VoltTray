using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using VoltTray.Models;
using VoltTray.Services.Providers;

namespace VoltTray.Services
{
    public class ScanSnapshot
    {
        public List<DeviceBatteryInfo> Devices { get; set; }
        public List<DiscoveredPeripheralInfo> DiscoveredPeripherals { get; set; }
        public DateTime Timestamp { get; set; }

        public ScanSnapshot()
        {
            Devices = new List<DeviceBatteryInfo>();
            DiscoveredPeripherals = new List<DiscoveredPeripheralInfo>();
            Timestamp = DateTime.Now;
        }
    }

    public class BatteryMonitorService
    {
        private readonly List<IBatteryProvider> _providers;
        private readonly object _stateLock = new object();
        private readonly HashSet<string> _notifiedLowDevices = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private AppSettings _settings;
        private ScanSnapshot _latestSnapshot = new ScanSnapshot();
        private int _isScanning = 0;
        private int _rescanRequested = 0;

        public event Action<ScanSnapshot> SnapshotUpdated;
        public event Action<DeviceBatteryInfo> LowBatteryAlert;

        public BatteryMonitorService(AppSettings settings)
        {
            _settings = settings ?? new AppSettings();
            _providers = new List<IBatteryProvider>
            {
                new BluetoothPnpProvider(),
                new BleGattBatteryProvider(),
                new LogitechHidppProvider(),
                new RazerUsbProvider(),
                new GamepadBatteryProvider(),
                new UsbHidStandardProvider(),
                new CustomUsbProtocolProvider(),
                new SystemBatteryProvider()
            };

            CustomUsbProtocolProvider.EnsureExampleFileExists();
        }

        public AppSettings Settings
        {
            get { return _settings; }
            set { _settings = value ?? new AppSettings(); }
        }

        public ScanSnapshot LatestSnapshot
        {
            get
            {
                lock (_stateLock)
                {
                    return _latestSnapshot;
                }
            }
        }

        public async Task<ScanSnapshot> RefreshAsync()
        {
            if (Interlocked.CompareExchange(ref _isScanning, 1, 0) != 0)
            {
                Interlocked.Exchange(ref _rescanRequested, 1);
                return LatestSnapshot;
            }

            try
            {
                ScanSnapshot snapshot = await ExecuteScanInternalAsync();
                lock (_stateLock)
                {
                    _latestSnapshot = snapshot;
                }

                CheckLowBatteryAlerts(snapshot);

                Action<ScanSnapshot> handler = SnapshotUpdated;
                if (handler != null)
                {
                    handler(snapshot);
                }

                return snapshot;
            }
            finally
            {
                Interlocked.Exchange(ref _isScanning, 0);
                if (Interlocked.Exchange(ref _rescanRequested, 0) == 1)
                {
                    // Trigger one follow-up scan if a hot-plug event arrived during the scan
                    Task ignored = RefreshAsync();
                }
            }
        }

        private async Task<ScanSnapshot> ExecuteScanInternalAsync()
        {
            AppSettings cfg = _settings;
            List<Task<ProviderScanResult>> tasks = new List<Task<ProviderScanResult>>();

            for (int i = 0; i < _providers.Count; i++)
            {
                IBatteryProvider provider = _providers[i];
                if (!provider.IsEnabled(cfg)) continue;
                tasks.Add(RunProviderSafeAsync(provider));
            }

            List<DeviceBatteryInfo> rawDevices = new List<DeviceBatteryInfo>();
            List<DiscoveredPeripheralInfo> rawDiscovered = new List<DiscoveredPeripheralInfo>();

            if (tasks.Count > 0)
            {
                Task allTask = Task.WhenAll(tasks.ToArray());
                await Task.WhenAny(allTask, Task.Delay(7000));

                for (int i = 0; i < tasks.Count; i++)
                {
                    if (tasks[i].IsCompleted && !tasks[i].IsFaulted && !tasks[i].IsCanceled && tasks[i].Result != null)
                    {
                        ProviderScanResult r = tasks[i].Result;
                        if (r.Devices != null) rawDevices.AddRange(r.Devices);
                        if (r.DiscoveredPeripherals != null) rawDiscovered.AddRange(r.DiscoveredPeripherals);
                    }
                }
            }

            List<DeviceBatteryInfo> merged = MergeAndDeduplicate(rawDevices, cfg);
            List<DiscoveredPeripheralInfo> filteredDiscovered = FilterDiscovered(rawDiscovered, merged);

            ScanSnapshot snapshot = new ScanSnapshot();
            snapshot.Devices = merged;
            snapshot.DiscoveredPeripherals = filteredDiscovered;
            snapshot.Timestamp = DateTime.Now;
            return snapshot;
        }

        private static async Task<ProviderScanResult> RunProviderSafeAsync(IBatteryProvider provider)
        {
            try
            {
                return await provider.ScanAsync();
            }
            catch
            {
                return new ProviderScanResult();
            }
        }

        private static List<DeviceBatteryInfo> MergeAndDeduplicate(List<DeviceBatteryInfo> raw, AppSettings cfg)
        {
            List<DeviceBatteryInfo> merged = new List<DeviceBatteryInfo>();

            for (int i = 0; i < raw.Count; i++)
            {
                DeviceBatteryInfo candidate = raw[i];
                if (candidate == null || !candidate.BatteryPercent.HasValue) continue;

                int existingIdx = FindMatchingDeviceIndex(merged, candidate);
                if (existingIdx < 0)
                {
                    merged.Add(candidate);
                }
                else
                {
                    DeviceBatteryInfo cur = merged[existingIdx];
                    // Keep the higher confidence reading, while enriching missing fields
                    if (candidate.Confidence > cur.Confidence)
                    {
                        if (candidate.Category == DeviceCategory.Other && cur.Category != DeviceCategory.Other)
                        {
                            candidate.Category = cur.Category;
                        }
                        if (!candidate.IsCharging.HasValue && cur.IsCharging.HasValue)
                        {
                            candidate.IsCharging = cur.IsCharging;
                        }
                        if (string.IsNullOrEmpty(candidate.ContainerId) && !string.IsNullOrEmpty(cur.ContainerId))
                        {
                            candidate.ContainerId = cur.ContainerId;
                        }
                        merged[existingIdx] = candidate;
                    }
                    else
                    {
                        if (cur.Category == DeviceCategory.Other && candidate.Category != DeviceCategory.Other)
                        {
                            cur.Category = candidate.Category;
                        }
                        if (!cur.IsCharging.HasValue && candidate.IsCharging.HasValue)
                        {
                            cur.IsCharging = candidate.IsCharging;
                        }
                    }
                }
            }

            // Apply hidden filter and custom names
            List<DeviceBatteryInfo> visible = new List<DeviceBatteryInfo>();
            for (int i = 0; i < merged.Count; i++)
            {
                DeviceBatteryInfo d = merged[i];
                if (cfg.IsDeviceHidden(d.Id)) continue;

                string custom = cfg.GetCustomName(d.Id);
                if (!string.IsNullOrWhiteSpace(custom))
                {
                    d.DisplayName = custom;
                }
                visible.Add(d);
            }

            // Sort: external peripherals before system laptop battery, then lowest battery first, then name
            visible.Sort(delegate(DeviceBatteryInfo a, DeviceBatteryInfo b)
            {
                int sysA = a.Transport == ConnectionTransport.SystemPower ? 1 : 0;
                int sysB = b.Transport == ConnectionTransport.SystemPower ? 1 : 0;
                if (sysA != sysB) return sysA.CompareTo(sysB);

                int pctA = a.BatteryPercent.HasValue ? a.BatteryPercent.Value : 999;
                int pctB = b.BatteryPercent.HasValue ? b.BatteryPercent.Value : 999;
                if (pctA != pctB) return pctA.CompareTo(pctB);

                return string.Compare(a.EffectiveName, b.EffectiveName, StringComparison.OrdinalIgnoreCase);
            });

            return visible;
        }

        private static int FindMatchingDeviceIndex(List<DeviceBatteryInfo> list, DeviceBatteryInfo candidate)
        {
            for (int i = 0; i < list.Count; i++)
            {
                DeviceBatteryInfo item = list[i];
                if (string.Equals(item.Id, candidate.Id, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }

                // Match Bluetooth PnP and BLE GATT by ContainerId (unless BLE device has multiple battery endpoints like (#1)/(#2))
                bool candidateMulti = candidate.Id.IndexOf(":", StringComparison.Ordinal) != candidate.Id.LastIndexOf(":", StringComparison.Ordinal);
                bool itemMulti = item.Id.IndexOf(":", StringComparison.Ordinal) != item.Id.LastIndexOf(":", StringComparison.Ordinal);
                if (!candidateMulti && !itemMulti &&
                    !string.IsNullOrEmpty(item.ContainerId) &&
                    !string.IsNullOrEmpty(candidate.ContainerId) &&
                    string.Equals(item.ContainerId, candidate.ContainerId, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }

                // Match same Bluetooth device by exact normalized name when one is PnP and the other is BLE GATT
                if (!candidateMulti && !itemMulti &&
                    item.IsBluetoothFamily && candidate.IsBluetoothFamily &&
                    string.Equals(item.Name, candidate.Name, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }

                // Match USB HID generic vs vendor protocol on identical VID:PID (excluding multi-slot Logitech receivers)
                if (item.VendorId > 0 && item.VendorId == candidate.VendorId &&
                    item.ProductId > 0 && item.ProductId == candidate.ProductId &&
                    !item.Id.Contains(":slot") && !candidate.Id.Contains(":slot"))
                {
                    return i;
                }
            }
            return -1;
        }

        private static List<DiscoveredPeripheralInfo> FilterDiscovered(
            List<DiscoveredPeripheralInfo> rawDiscovered,
            List<DeviceBatteryInfo> activeDevices)
        {
            List<DiscoveredPeripheralInfo> result = new List<DiscoveredPeripheralInfo>();
            HashSet<string> seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < rawDiscovered.Count; i++)
            {
                DiscoveredPeripheralInfo d = rawDiscovered[i];
                if (d == null || !seenKeys.Add(d.Key)) continue;

                bool alreadyReported = false;
                for (int j = 0; j < activeDevices.Count; j++)
                {
                    DeviceBatteryInfo act = activeDevices[j];
                    if (d.VendorId > 0 && act.VendorId == d.VendorId && act.ProductId == d.ProductId)
                    {
                        alreadyReported = true;
                        break;
                    }
                    if (!string.IsNullOrEmpty(act.ContainerId) &&
                        d.Key.IndexOf(act.ContainerId, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        alreadyReported = true;
                        break;
                    }
                    if (string.Equals(act.Name, d.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        alreadyReported = true;
                        break;
                    }
                }

                if (!alreadyReported)
                {
                    result.Add(d);
                }
            }

            return result;
        }

        private void CheckLowBatteryAlerts(ScanSnapshot snapshot)
        {
            AppSettings cfg = _settings;
            if (!cfg.NotifyLowBattery || snapshot == null || snapshot.Devices == null) return;

            for (int i = 0; i < snapshot.Devices.Count; i++)
            {
                DeviceBatteryInfo dev = snapshot.Devices[i];
                if (dev.Transport == ConnectionTransport.SystemPower) continue;
                if (!dev.BatteryPercent.HasValue) continue;

                int pct = dev.BatteryPercent.Value;
                bool charging = dev.IsCharging.HasValue && dev.IsCharging.Value;

                if (charging || pct > cfg.LowBatteryThreshold + 5)
                {
                    _notifiedLowDevices.Remove(dev.Id);
                    continue;
                }

                if (pct <= cfg.LowBatteryThreshold && !_notifiedLowDevices.Contains(dev.Id))
                {
                    _notifiedLowDevices.Add(dev.Id);
                    Action<DeviceBatteryInfo> handler = LowBatteryAlert;
                    if (handler != null)
                    {
                        handler(dev);
                    }
                }
            }
        }

        public DeviceBatteryInfo SelectTrayDisplayDevice(ScanSnapshot snapshot)
        {
            if (snapshot == null || snapshot.Devices == null || snapshot.Devices.Count == 0)
            {
                return null;
            }

            AppSettings cfg = _settings;
            if (cfg.TrayIconMode == "Pinned" && !string.IsNullOrEmpty(cfg.PinnedDeviceId))
            {
                for (int i = 0; i < snapshot.Devices.Count; i++)
                {
                    if (string.Equals(snapshot.Devices[i].Id, cfg.PinnedDeviceId, StringComparison.OrdinalIgnoreCase))
                    {
                        return snapshot.Devices[i];
                    }
                }
            }

            // Default: pick lowest-battery external peripheral; fall back to system battery if only that exists
            DeviceBatteryInfo bestExternal = null;
            for (int i = 0; i < snapshot.Devices.Count; i++)
            {
                DeviceBatteryInfo d = snapshot.Devices[i];
                if (!d.BatteryPercent.HasValue) continue;
                if (d.Transport == ConnectionTransport.SystemPower) continue;
                if (bestExternal == null || d.BatteryPercent.Value < bestExternal.BatteryPercent.Value)
                {
                    bestExternal = d;
                }
            }

            return bestExternal ?? snapshot.Devices[0];
        }

        public string BuildDiagnosticText()
        {
            ScanSnapshot snap = LatestSnapshot;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("=== VoltTray 外设电量诊断报告 ===");
            sb.AppendLine("时间: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("系统: " + Environment.OSVersion.VersionString);
            sb.AppendLine();

            sb.AppendLine(string.Format("[已读取电量的外设: {0}]", snap.Devices.Count));
            for (int i = 0; i < snap.Devices.Count; i++)
            {
                DeviceBatteryInfo d = snap.Devices[i];
                sb.AppendLine(string.Format("- {0} | {1}% | 充电:{2} | {3} | 协议:{4} | {5}",
                    d.EffectiveName,
                    d.BatteryPercent.HasValue ? d.BatteryPercent.Value.ToString() : "N/A",
                    d.IsCharging.HasValue ? (d.IsCharging.Value ? "是" : "否") : "未知",
                    d.TransportLabel,
                    d.ProtocolName,
                    d.HardwareSummary));
            }
            sb.AppendLine();

            sb.AppendLine(string.Format("[已发现但未上报电量的 USB/蓝牙外设: {0}]", snap.DiscoveredPeripherals.Count));
            for (int i = 0; i < snap.DiscoveredPeripherals.Count; i++)
            {
                DiscoveredPeripheralInfo p = snap.DiscoveredPeripherals[i];
                string vidPid = p.VendorId > 0 ? string.Format("VID_{0:X4} PID_{1:X4}", p.VendorId, p.ProductId) : "N/A";
                sb.AppendLine(string.Format("- {0} | {1} | {2} | {3}",
                    p.Name, p.Transport, vidPid, p.UsageSummary));
            }

            return sb.ToString();
        }
    }
}
