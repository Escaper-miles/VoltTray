using System;
using System.Threading.Tasks;
using System.Windows.Forms;
using VoltTray.Models;

namespace VoltTray.Services.Providers
{
    public class SystemBatteryProvider : IBatteryProvider
    {
        public string ProviderName { get { return "System Power Status"; } }

        public bool IsEnabled(AppSettings settings)
        {
            return settings != null && settings.ShowSystemBattery;
        }

        public Task<ProviderScanResult> ScanAsync()
        {
            return Task.Run(new Func<ProviderScanResult>(ScanSync));
        }

        private ProviderScanResult ScanSync()
        {
            ProviderScanResult result = new ProviderScanResult();
            try
            {
                PowerStatus ps = SystemInformation.PowerStatus;
                if (ps.BatteryChargeStatus == BatteryChargeStatus.NoSystemBattery ||
                    ps.BatteryChargeStatus == BatteryChargeStatus.Unknown)
                {
                    return result;
                }

                int pct = (int)Math.Round(ps.BatteryLifePercent * 100.0f);
                if (pct < 0) pct = 0;
                if (pct > 100) pct = 100;

                bool charging = (ps.PowerLineStatus == PowerLineStatus.Online) &&
                                ((ps.BatteryChargeStatus & BatteryChargeStatus.Charging) != 0 || pct >= 100);

                DeviceBatteryInfo info = new DeviceBatteryInfo();
                info.Id = "sys:laptop_battery";
                info.Name = "本机电池";
                info.Category = DeviceCategory.Laptop;
                info.Transport = ConnectionTransport.SystemPower;
                info.BatteryPercent = pct;
                info.IsCharging = charging;
                info.IsConnected = true;
                info.LastUpdated = DateTime.Now;
                info.ProtocolName = ps.PowerLineStatus == PowerLineStatus.Online ? "AC 电源接入" : "电池供电";
                info.Confidence = 100;

                if (ps.BatteryLifeRemaining > 0 && !charging)
                {
                    TimeSpan rem = TimeSpan.FromSeconds(ps.BatteryLifeRemaining);
                    info.HardwareSummary = string.Format("预计剩余 {0}h {1}m", (int)rem.TotalHours, rem.Minutes);
                }
                else
                {
                    info.HardwareSummary = ps.PowerLineStatus == PowerLineStatus.Online ? "外接电源" : "电池模式";
                }

                result.Devices.Add(info);
            }
            catch
            {
            }
            return result;
        }
    }
}
