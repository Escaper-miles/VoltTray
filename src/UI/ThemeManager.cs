using System;
using System.Windows.Media;
using Microsoft.Win32;

namespace VoltTray.UI
{
    public class ThemePalette
    {
        public bool IsDark { get; set; }
        public SolidColorBrush WindowBackground { get; set; }
        public SolidColorBrush WindowBorder { get; set; }
        public SolidColorBrush CardBackground { get; set; }
        public SolidColorBrush CardHoverBackground { get; set; }
        public SolidColorBrush CardBorder { get; set; }
        public SolidColorBrush SubtleSurface { get; set; }
        public SolidColorBrush TextPrimary { get; set; }
        public SolidColorBrush TextSecondary { get; set; }
        public SolidColorBrush TextMuted { get; set; }
        public SolidColorBrush PillBackground { get; set; }
        public SolidColorBrush PillActiveBackground { get; set; }
        public SolidColorBrush PillActiveForeground { get; set; }
        public SolidColorBrush ProgressTrack { get; set; }
        public SolidColorBrush AccentPrimary { get; set; }
        public SolidColorBrush Emerald { get; set; }
        public SolidColorBrush Amber { get; set; }
        public SolidColorBrush Rose { get; set; }
        public SolidColorBrush Sky { get; set; }
        public SolidColorBrush Divider { get; set; }
        public SolidColorBrush WidgetBackground { get; set; }
    }

    public static class ThemeManager
    {
        public static bool IsSystemLightTheme()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (key != null)
                    {
                        object v = key.GetValue("AppsUseLightTheme");
                        if (v is int)
                        {
                            return ((int)v) != 0;
                        }
                    }
                }
            }
            catch
            {
            }
            return false; // Default to sleek Dark mode
        }

        public static bool IsTaskbarDark()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (key != null)
                    {
                        object v = key.GetValue("SystemUsesLightTheme");
                        if (v is int)
                        {
                            return ((int)v) == 0;
                        }
                    }
                }
            }
            catch
            {
            }
            return true;
        }

        public static ThemePalette Resolve(string themeMode)
        {
            bool dark;
            if (string.Equals(themeMode, "Light", StringComparison.OrdinalIgnoreCase))
            {
                dark = false;
            }
            else if (string.Equals(themeMode, "Dark", StringComparison.OrdinalIgnoreCase))
            {
                dark = true;
            }
            else
            {
                dark = !IsSystemLightTheme();
            }
            return dark ? CreateDark() : CreateLight();
        }

        public static SolidColorBrush GetBatteryBrush(ThemePalette palette, int? percent, bool? charging)
        {
            if (!percent.HasValue) return palette.TextMuted;
            if (charging.HasValue && charging.Value) return palette.Sky;
            if (percent.Value <= 20) return palette.Rose;
            if (percent.Value <= 45) return palette.Amber;
            return palette.Emerald;
        }

        private static SolidColorBrush Freeze(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            brush.Freeze();
            return brush;
        }

        private static ThemePalette CreateDark()
        {
            return new ThemePalette
            {
                IsDark = true,
                WindowBackground = Freeze(246, 24, 27, 35),
                WindowBorder = Freeze(255, 52, 58, 74),
                CardBackground = Freeze(255, 33, 37, 48),
                CardHoverBackground = Freeze(255, 41, 46, 60),
                CardBorder = Freeze(255, 49, 55, 72),
                SubtleSurface = Freeze(255, 29, 32, 42),
                TextPrimary = Freeze(255, 243, 246, 252),
                TextSecondary = Freeze(255, 166, 176, 198),
                TextMuted = Freeze(255, 118, 128, 150),
                PillBackground = Freeze(255, 42, 47, 61),
                PillActiveBackground = Freeze(255, 56, 189, 248),
                PillActiveForeground = Freeze(255, 15, 23, 42),
                ProgressTrack = Freeze(255, 48, 54, 70),
                AccentPrimary = Freeze(255, 56, 189, 248),
                Emerald = Freeze(255, 16, 185, 129),
                Amber = Freeze(255, 245, 158, 11),
                Rose = Freeze(255, 244, 63, 94),
                Sky = Freeze(255, 56, 189, 248),
                Divider = Freeze(255, 46, 52, 68),
                WidgetBackground = Freeze(230, 22, 25, 34)
            };
        }

        private static ThemePalette CreateLight()
        {
            return new ThemePalette
            {
                IsDark = false,
                WindowBackground = Freeze(248, 245, 247, 251),
                WindowBorder = Freeze(255, 214, 221, 234),
                CardBackground = Freeze(255, 255, 255, 255),
                CardHoverBackground = Freeze(255, 248, 250, 254),
                CardBorder = Freeze(255, 226, 232, 242),
                SubtleSurface = Freeze(255, 237, 241, 248),
                TextPrimary = Freeze(255, 22, 28, 40),
                TextSecondary = Freeze(255, 92, 103, 125),
                TextMuted = Freeze(255, 136, 147, 168),
                PillBackground = Freeze(255, 231, 236, 245),
                PillActiveBackground = Freeze(255, 14, 165, 233),
                PillActiveForeground = Freeze(255, 255, 255, 255),
                ProgressTrack = Freeze(255, 226, 232, 242),
                AccentPrimary = Freeze(255, 14, 165, 233),
                Emerald = Freeze(255, 5, 150, 105),
                Amber = Freeze(255, 217, 119, 6),
                Rose = Freeze(255, 225, 29, 72),
                Sky = Freeze(255, 2, 132, 199),
                Divider = Freeze(255, 224, 230, 240),
                WidgetBackground = Freeze(236, 252, 253, 255)
            };
        }
    }
}
