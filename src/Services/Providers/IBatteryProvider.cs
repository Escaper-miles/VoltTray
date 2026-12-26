using System.Collections.Generic;
using System.Threading.Tasks;
using VoltTray.Models;

namespace VoltTray.Services.Providers
{
    public class ProviderScanResult
    {
        public List<DeviceBatteryInfo> Devices { get; set; }
        public List<DiscoveredPeripheralInfo> DiscoveredPeripherals { get; set; }

        public ProviderScanResult()
        {
            Devices = new List<DeviceBatteryInfo>();
            DiscoveredPeripherals = new List<DiscoveredPeripheralInfo>();
        }
    }

    public interface IBatteryProvider
    {
        string ProviderName { get; }
        bool IsEnabled(AppSettings settings);
        Task<ProviderScanResult> ScanAsync();
    }
}
