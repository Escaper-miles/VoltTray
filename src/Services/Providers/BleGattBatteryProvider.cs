using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using VoltTray.Models;

#if HAS_WINRT
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Foundation;
using Windows.Storage.Streams;
#endif

namespace VoltTray.Services.Providers
{
    public class BleGattBatteryProvider : IBatteryProvider
    {
        private static readonly Guid BatteryServiceUuid = new Guid("0000180f-0000-1000-8000-00805f9b34fb");
        private static readonly Guid BatteryLevelCharUuid = new Guid("00002a19-0000-1000-8000-00805f9b34fb");
        private static readonly Guid UserDescriptionUuid = new Guid("00002901-0000-1000-8000-00805f9b34fb");

        public string ProviderName { get { return "BLE GATT Battery Service"; } }

        public bool IsEnabled(AppSettings settings)
        {
            return settings != null && settings.EnableBluetooth && settings.EnableBleGatt;
        }

#if HAS_WINRT
        private static Task<T> AwaitOp<T>(IAsyncOperation<T> op)
        {
            TaskCompletionSource<T> tcs = new TaskCompletionSource<T>();
            if (op == null)
            {
                tcs.TrySetResult(default(T));
                return tcs.Task;
            }
            op.Completed = delegate(IAsyncOperation<T> info, AsyncStatus status)
            {
                try
                {
                    if (status == AsyncStatus.Completed)
                    {
                        tcs.TrySetResult(info.GetResults());
                    }
                    else if (status == AsyncStatus.Canceled)
                    {
                        tcs.TrySetCanceled();
                    }
                    else
                    {
                        tcs.TrySetException(info.ErrorCode ?? new Exception("WinRT AsyncOperation failed"));
                    }
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
            };
            return tcs.Task;
        }
#endif

        public async Task<ProviderScanResult> ScanAsync()
        {
            ProviderScanResult result = new ProviderScanResult();
#if HAS_WINRT
            try
            {
                string selector = BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected);
                string[] props = new string[] { "System.Devices.ContainerId" };

                Task<DeviceInformationCollection> findTask = AwaitOp(DeviceInformation.FindAllAsync(selector, props));
                if (await Task.WhenAny(findTask, Task.Delay(3500)) != findTask)
                {
                    return result;
                }

                DeviceInformationCollection devices = await findTask;
                if (devices == null || devices.Count == 0)
                {
                    return result;
                }

                for (int i = 0; i < devices.Count; i++)
                {
                    DeviceInformation devInfo = devices[i];
                    try
                    {
                        Task readOne = ReadSingleBleDeviceAsync(devInfo, result);
                        await Task.WhenAny(readOne, Task.Delay(3000));
                    }
                    catch
                    {
                        // Continue scanning other BLE devices
                    }
                }
            }
            catch
            {
                // Bluetooth radio off or WinRT unavailable
            }
#else
            await Task.FromResult(0);
#endif
            return result;
        }

#if HAS_WINRT
        private async Task ReadSingleBleDeviceAsync(DeviceInformation devInfo, ProviderScanResult result)
        {
            BluetoothLEDevice bleDev = null;
            try
            {
                bleDev = await AwaitOp(BluetoothLEDevice.FromIdAsync(devInfo.Id));
                if (bleDev == null) return;
                if (bleDev.ConnectionStatus != BluetoothConnectionStatus.Connected) return;

                string containerId = string.Empty;
                object cidObj;
                if (devInfo.Properties != null && devInfo.Properties.TryGetValue("System.Devices.ContainerId", out cidObj) && cidObj != null)
                {
                    containerId = cidObj.ToString().Trim('{', '}');
                }

                GattDeviceServicesResult svcResult = await AwaitOp(bleDev.GetGattServicesForUuidAsync(
                    BatteryServiceUuid, BluetoothCacheMode.Cached));
                if (svcResult == null || svcResult.Status != GattCommunicationStatus.Success || svcResult.Services == null || svcResult.Services.Count == 0)
                {
                    return;
                }

                int totalServices = svcResult.Services.Count;
                for (int s = 0; s < totalServices; s++)
                {
                    GattDeviceService service = svcResult.Services[s];
                    try
                    {
                        GattCharacteristicsResult charResult = await AwaitOp(service.GetCharacteristicsForUuidAsync(
                            BatteryLevelCharUuid, BluetoothCacheMode.Cached));
                        if (charResult == null || charResult.Status != GattCommunicationStatus.Success || charResult.Characteristics == null)
                        {
                            continue;
                        }

                        for (int c = 0; c < charResult.Characteristics.Count; c++)
                        {
                            GattCharacteristic ch = charResult.Characteristics[c];
                            int? level = await ReadBatteryCharacteristicAsync(ch);
                            if (!level.HasValue) continue;

                            string suffix = string.Empty;
                            if (totalServices > 1 || charResult.Characteristics.Count > 1)
                            {
                                string desc = await TryReadUserDescriptionAsync(ch);
                                if (!string.IsNullOrEmpty(desc))
                                {
                                    suffix = " (" + desc + ")";
                                }
                                else
                                {
                                    suffix = string.Format(" (#{0})", s + c + 1);
                                }
                            }

                            string baseName = !string.IsNullOrWhiteSpace(bleDev.Name) ? bleDev.Name.Trim() : devInfo.Name;
                            if (string.IsNullOrWhiteSpace(baseName)) baseName = "BLE 外设";

                            DeviceBatteryInfo info = new DeviceBatteryInfo();
                            string addrHex = bleDev.BluetoothAddress.ToString("X12");
                            info.Id = (totalServices > 1 || charResult.Characteristics.Count > 1)
                                ? string.Format("ble:{0}:{1}:{2}", addrHex, s, c)
                                : string.Format("ble:{0}", addrHex);
                            info.Name = baseName + suffix;
                            info.Category = DeviceBatteryInfo.InferCategoryFromName(baseName, DeviceCategory.Other);
                            info.Transport = ConnectionTransport.BluetoothLE;
                            info.BatteryPercent = level.Value;
                            info.IsConnected = true;
                            info.LastUpdated = DateTime.Now;
                            info.ProtocolName = "BLE GATT (0x180F)";
                            info.ContainerId = containerId;
                            info.Confidence = 92;
                            info.HardwareSummary = "BLE " + FormatMac(addrHex);
                            info.RawDiagnostic = string.Format("BleId={0}, SvcCount={1}", devInfo.Id, totalServices);

                            lock (result.Devices)
                            {
                                result.Devices.Add(info);
                            }
                        }
                    }
                    finally
                    {
                        service.Dispose();
                    }
                }
            }
            finally
            {
                if (bleDev != null)
                {
                    bleDev.Dispose();
                }
            }
        }

        private static async Task<int?> ReadBatteryCharacteristicAsync(GattCharacteristic ch)
        {
            GattReadResult readRes = null;
            try
            {
                readRes = await AwaitOp(ch.ReadValueAsync(BluetoothCacheMode.Uncached));
            }
            catch
            {
            }

            if (readRes == null || readRes.Status != GattCommunicationStatus.Success || readRes.Value == null || readRes.Value.Length == 0)
            {
                try
                {
                    readRes = await AwaitOp(ch.ReadValueAsync(BluetoothCacheMode.Cached));
                }
                catch
                {
                }
            }

            if (readRes == null || readRes.Status != GattCommunicationStatus.Success || readRes.Value == null || readRes.Value.Length == 0)
            {
                return null;
            }

            using (DataReader reader = DataReader.FromBuffer(readRes.Value))
            {
                byte raw = reader.ReadByte();
                if (raw > 100) return 100;
                return (int)raw;
            }
        }

        private static async Task<string> TryReadUserDescriptionAsync(GattCharacteristic ch)
        {
            try
            {
                GattDescriptorsResult descRes = await AwaitOp(ch.GetDescriptorsForUuidAsync(UserDescriptionUuid, BluetoothCacheMode.Cached));
                if (descRes != null && descRes.Status == GattCommunicationStatus.Success && descRes.Descriptors != null && descRes.Descriptors.Count > 0)
                {
                    GattReadResult r = await AwaitOp(descRes.Descriptors[0].ReadValueAsync(BluetoothCacheMode.Cached));
                    if (r != null && r.Status == GattCommunicationStatus.Success && r.Value != null && r.Value.Length > 0)
                    {
                        using (DataReader dr = DataReader.FromBuffer(r.Value))
                        {
                            string s = dr.ReadString(r.Value.Length).Trim();
                            if (!string.IsNullOrEmpty(s)) return s;
                        }
                    }
                }
            }
            catch
            {
            }
            return string.Empty;
        }

        private static string FormatMac(string hex12)
        {
            if (string.IsNullOrEmpty(hex12) || hex12.Length != 12) return hex12;
            return string.Format("{0}:{1}:{2}:{3}:{4}:{5}",
                hex12.Substring(0, 2), hex12.Substring(2, 2), hex12.Substring(4, 2),
                hex12.Substring(6, 2), hex12.Substring(8, 2), hex12.Substring(10, 2));
        }
#endif
    }
}
