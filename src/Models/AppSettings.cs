using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace VoltTray.Models
{
    [DataContract]
    public class KeyValueEntry
    {
        [DataMember]
        public string Key { get; set; }

        [DataMember]
        public string Value { get; set; }
    }

    [DataContract]
    public class AppSettings
    {
        [DataMember]
        public bool AutoStart { get; set; }

        [DataMember]
        public int RefreshIntervalSeconds { get; set; }

        [DataMember]
        public int LowBatteryThreshold { get; set; }

        [DataMember]
        public bool NotifyLowBattery { get; set; }

        [DataMember]
        public bool EnableBluetooth { get; set; }

        [DataMember]
        public bool EnableBleGatt { get; set; }

        [DataMember]
        public bool EnableUsb { get; set; }

        [DataMember]
        public bool ShowSystemBattery { get; set; }

        [DataMember]
        public bool ShowFloatingWidget { get; set; }

        [DataMember]
        public bool WidgetTopMost { get; set; }

        [DataMember]
        public double WidgetLeft { get; set; }

        [DataMember]
        public double WidgetTop { get; set; }

        [DataMember]
        public bool HasCustomPopupPosition { get; set; }

        [DataMember]
        public double PopupLeft { get; set; }

        [DataMember]
        public double PopupTop { get; set; }

        [DataMember]
        public string ThemeMode { get; set; } // "Auto", "Dark", "Light"

        [DataMember]
        public string TrayIconMode { get; set; } // "Lowest", "Pinned", "IconOnly"

        [DataMember]
        public string PinnedDeviceId { get; set; }

        [DataMember]
        public List<KeyValueEntry> CustomNames { get; set; }

        [DataMember]
        public List<string> HiddenDeviceIds { get; set; }

        public AppSettings()
        {
            AutoStart = false;
            RefreshIntervalSeconds = 30;
            LowBatteryThreshold = 20;
            NotifyLowBattery = true;
            EnableBluetooth = true;
            EnableBleGatt = true;
            EnableUsb = true;
            ShowSystemBattery = false;
            ShowFloatingWidget = false;
            WidgetTopMost = true;
            WidgetLeft = -1;
            WidgetTop = -1;
            HasCustomPopupPosition = false;
            PopupLeft = -1;
            PopupTop = -1;
            ThemeMode = "Auto";
            TrayIconMode = "Lowest";
            PinnedDeviceId = string.Empty;
            CustomNames = new List<KeyValueEntry>();
            HiddenDeviceIds = new List<string>();
        }

        public string GetCustomName(string deviceId)
        {
            if (CustomNames == null || string.IsNullOrEmpty(deviceId)) return null;
            for (int i = 0; i < CustomNames.Count; i++)
            {
                if (string.Equals(CustomNames[i].Key, deviceId, StringComparison.OrdinalIgnoreCase))
                {
                    return CustomNames[i].Value;
                }
            }
            return null;
        }

        public void SetCustomName(string deviceId, string customName)
        {
            if (CustomNames == null) CustomNames = new List<KeyValueEntry>();
            if (string.IsNullOrEmpty(deviceId)) return;

            for (int i = CustomNames.Count - 1; i >= 0; i--)
            {
                if (string.Equals(CustomNames[i].Key, deviceId, StringComparison.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrWhiteSpace(customName))
                    {
                        CustomNames.RemoveAt(i);
                    }
                    else
                    {
                        CustomNames[i].Value = customName.Trim();
                    }
                    return;
                }
            }

            if (!string.IsNullOrWhiteSpace(customName))
            {
                CustomNames.Add(new KeyValueEntry { Key = deviceId, Value = customName.Trim() });
            }
        }

        public bool IsDeviceHidden(string deviceId)
        {
            if (HiddenDeviceIds == null || string.IsNullOrEmpty(deviceId)) return false;
            for (int i = 0; i < HiddenDeviceIds.Count; i++)
            {
                if (string.Equals(HiddenDeviceIds[i], deviceId, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        public void HideDevice(string deviceId)
        {
            if (HiddenDeviceIds == null) HiddenDeviceIds = new List<string>();
            if (!IsDeviceHidden(deviceId) && !string.IsNullOrEmpty(deviceId))
            {
                HiddenDeviceIds.Add(deviceId);
            }
        }

        public static string GetConfigDirectory()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string dir = Path.Combine(localAppData, "VoltTray");
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            return dir;
        }

        public static string GetSettingsPath()
        {
            return Path.Combine(GetConfigDirectory(), "settings.json");
        }

        public static AppSettings Load()
        {
            try
            {
                string path = GetSettingsPath();
                if (!File.Exists(path))
                {
                    return new AppSettings();
                }
                byte[] data = File.ReadAllBytes(path);
                using (MemoryStream ms = new MemoryStream(data))
                {
                    DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(AppSettings));
                    AppSettings loaded = serializer.ReadObject(ms) as AppSettings;
                    if (loaded == null) return new AppSettings();
                    loaded.Sanitize();
                    return loaded;
                }
            }
            catch
            {
                return new AppSettings();
            }
        }

        public void Sanitize()
        {
            if (RefreshIntervalSeconds < 5 || RefreshIntervalSeconds > 3600) RefreshIntervalSeconds = 30;
            if (LowBatteryThreshold < 5 || LowBatteryThreshold > 50) LowBatteryThreshold = 20;
            if (ThemeMode != "Auto" && ThemeMode != "Dark" && ThemeMode != "Light") ThemeMode = "Auto";
            if (TrayIconMode != "Lowest" && TrayIconMode != "Pinned" && TrayIconMode != "IconOnly") TrayIconMode = "Lowest";
            if (CustomNames == null) CustomNames = new List<KeyValueEntry>();
            if (HiddenDeviceIds == null) HiddenDeviceIds = new List<string>();
            if (PinnedDeviceId == null) PinnedDeviceId = string.Empty;
        }

        public void Save()
        {
            try
            {
                Sanitize();
                string path = GetSettingsPath();
                using (MemoryStream ms = new MemoryStream())
                {
                    DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(AppSettings));
                    serializer.WriteObject(ms, this);
                    File.WriteAllBytes(path, ms.ToArray());
                }
            }
            catch
            {
                // Ignore IO failures on restricted profiles
            }
        }
    }
}
