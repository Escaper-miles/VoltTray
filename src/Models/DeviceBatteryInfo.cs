using System;

namespace VoltTray.Models
{
    public enum DeviceCategory
    {
        Other = 0,
        Mouse = 1,
        Keyboard = 2,
        Headset = 3,
        Gamepad = 4,
        Speaker = 5,
        Stylus = 6,
        Wearable = 7,
        Laptop = 8
    }

    public enum ConnectionTransport
    {
        Unknown = 0,
        BluetoothClassic = 1,
        BluetoothLE = 2,
        UsbHid = 3,
        UsbWireless24G = 4,
        GamepadWireless = 5,
        SystemPower = 6
    }

    public class DeviceBatteryInfo
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string DisplayName { get; set; }
        public DeviceCategory Category { get; set; }
        public ConnectionTransport Transport { get; set; }
        public int? BatteryPercent { get; set; }
        public bool? IsCharging { get; set; }
        public int? VoltageMv { get; set; }
        public bool IsConnected { get; set; }
        public DateTime LastUpdated { get; set; }
        public string ProtocolName { get; set; }
        public int VendorId { get; set; }
        public int ProductId { get; set; }
        public string ContainerId { get; set; }
        public string HardwareSummary { get; set; }
        public string RawDiagnostic { get; set; }
        public int Confidence { get; set; }

        public DeviceBatteryInfo()
        {
            Id = string.Empty;
            Name = "未知外设";
            DisplayName = string.Empty;
            Category = DeviceCategory.Other;
            Transport = ConnectionTransport.Unknown;
            IsConnected = true;
            LastUpdated = DateTime.Now;
            ProtocolName = string.Empty;
            ContainerId = string.Empty;
            HardwareSummary = string.Empty;
            RawDiagnostic = string.Empty;
            Confidence = 50;
        }

        public bool HasBatteryData
        {
            get { return BatteryPercent.HasValue; }
        }

        public string EffectiveName
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(DisplayName))
                {
                    return DisplayName.Trim();
                }
                if (!string.IsNullOrWhiteSpace(Name))
                {
                    return Name.Trim();
                }
                return "未知外设";
            }
        }

        public bool IsUsbFamily
        {
            get
            {
                return Transport == ConnectionTransport.UsbHid ||
                       Transport == ConnectionTransport.UsbWireless24G ||
                       Transport == ConnectionTransport.GamepadWireless;
            }
        }

        public bool IsBluetoothFamily
        {
            get
            {
                return Transport == ConnectionTransport.BluetoothClassic ||
                       Transport == ConnectionTransport.BluetoothLE;
            }
        }

        public string TransportLabel
        {
            get
            {
                switch (Transport)
                {
                    case ConnectionTransport.BluetoothClassic: return "蓝牙";
                    case ConnectionTransport.BluetoothLE: return "低功耗蓝牙";
                    case ConnectionTransport.UsbHid: return "USB 2.0";
                    case ConnectionTransport.UsbWireless24G: return "USB 2.4G";
                    case ConnectionTransport.GamepadWireless: return "无线手柄";
                    case ConnectionTransport.SystemPower: return "本机电源";
                    default: return "外设";
                }
            }
        }

        public string BatteryStatusText
        {
            get
            {
                if (!BatteryPercent.HasValue)
                {
                    return "未上报电量";
                }
                if (IsCharging.HasValue && IsCharging.Value)
                {
                    if (BatteryPercent.Value >= 100) return "已充满";
                    return "充电中";
                }
                int pct = BatteryPercent.Value;
                if (pct <= 10) return "电量极低";
                if (pct <= 20) return "电量偏低";
                if (pct <= 50) return "电量中等";
                if (pct <= 85) return "电量良好";
                return "电量充足";
            }
        }

        public static DeviceCategory InferCategoryFromName(string name, DeviceCategory fallback)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return fallback;
            }
            string n = name.ToLowerInvariant();

            if (n.Contains("mouse") || n.Contains("鼠标") || n.Contains("viper") || n.Contains("deathadder") ||
                n.Contains("basilisk") || n.Contains("orochi") || n.Contains("superlight") || n.Contains("g304") ||
                n.Contains("g305") || n.Contains("g502") || n.Contains("g pro") || n.Contains("mx master") ||
                n.Contains("mx anywhere") || n.Contains("mx vertical") || n.Contains("aerox") || n.Contains("rival") ||
                n.Contains("haste") || n.Contains("trackball") || n.Contains("trackpad") || n.Contains("magic mouse") ||
                n.Contains("dragonfly") || n.Contains("lamzu") || n.Contains("pulsar") || n.Contains("rapoo mt"))
            {
                return DeviceCategory.Mouse;
            }

            if (n.Contains("keyboard") || n.Contains("键盘") || n.Contains("keychron") || n.Contains("mx keys") ||
                n.Contains("blackwidow") || n.Contains("huntsman") || n.Contains("apex ") || n.Contains("k380") ||
                n.Contains("k780") || n.Contains("g915") || n.Contains("g715") || n.Contains("nuphy") ||
                n.Contains("hhkb") || n.Contains("filco") || n.Contains("leopold") || n.Contains("aula") ||
                n.Contains("rk61") || n.Contains("rk84") || n.Contains("magic keyboard") || n.Contains("numpad"))
            {
                return DeviceCategory.Keyboard;
            }

            if (n.Contains("headset") || n.Contains("headphone") || n.Contains("earbud") || n.Contains("earphone") ||
                n.Contains("耳机") || n.Contains("耳麦") || n.Contains("airpods") || n.Contains("wh-1000") ||
                n.Contains("wf-1000") || n.Contains("bose") || n.Contains("qc35") || n.Contains("qc45") ||
                n.Contains("arctis") || n.Contains("cloud ") || n.Contains("barracuda") || n.Contains("blackshark") ||
                n.Contains("kraken") || n.Contains("g733") || n.Contains("g435") || n.Contains("g pro x") ||
                n.Contains("freebuds") || n.Contains("buds") || n.Contains("beats") || n.Contains("sennheiser") ||
                n.Contains("edifier") || n.Contains("marshall") || n.Contains("hands-free") || n.Contains("audio"))
            {
                return DeviceCategory.Headset;
            }

            if (n.Contains("xbox") || n.Contains("dualsense") || n.Contains("dualshock") || n.Contains("wireless controller") ||
                n.Contains("gamepad") || n.Contains("joystick") || n.Contains("手柄") || n.Contains("pro controller") ||
                n.Contains("8bitdo") || n.Contains("flydigi") || n.Contains("beitong") || n.Contains("gamesir"))
            {
                return DeviceCategory.Gamepad;
            }

            if (n.Contains("speaker") || n.Contains("音箱") || n.Contains("音响") || n.Contains("soundbar") ||
                n.Contains("jbl") || n.Contains("homepod") || n.Contains("sonos"))
            {
                return DeviceCategory.Speaker;
            }

            if (n.Contains("pen") || n.Contains("stylus") || n.Contains("wacom") || n.Contains("intuos") ||
                n.Contains("huion") || n.Contains("xp-pen") || n.Contains("手写笔") || n.Contains("数位板"))
            {
                return DeviceCategory.Stylus;
            }

            if (n.Contains("watch") || n.Contains("band") || n.Contains("手表") || n.Contains("手环"))
            {
                return DeviceCategory.Wearable;
            }

            return fallback;
        }
    }

    public class DiscoveredPeripheralInfo
    {
        public string Key { get; set; }
        public string Name { get; set; }
        public string Transport { get; set; }
        public int VendorId { get; set; }
        public int ProductId { get; set; }
        public string UsageSummary { get; set; }
        public string Note { get; set; }

        public DiscoveredPeripheralInfo()
        {
            Key = string.Empty;
            Name = string.Empty;
            Transport = string.Empty;
            UsageSummary = string.Empty;
            Note = string.Empty;
        }
    }
}
