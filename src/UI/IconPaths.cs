using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using VoltTray.Models;

namespace VoltTray.UI
{
    public static class IconPaths
    {
        // All paths authored on a 24x24 viewbox (Feather/Lucide style stroked vector icons)
        public const string Mouse = "M12,2 C8.7,2 6,4.7 6,8 L6,16 C6,19.3 8.7,22 12,22 C15.3,22 18,19.3 18,16 L18,8 C18,4.7 15.3,2 12,2 Z M12,6 L12,10";
        public const string Keyboard = "M2,6 C2,4.9 2.9,4 4,4 L20,4 C21.1,4 22,4.9 22,6 L22,18 C22,19.1 21.1,20 20,20 L4,20 C2.9,20 2,19.1 2,18 Z M6,8 L6,8.01 M10,8 L10,8.01 M14,8 L14,8.01 M18,8 L18,8.01 M6,12 L6,12.01 M10,12 L10,12.01 M14,12 L14,12.01 M18,12 L18,12.01 M8,16 L16,16";
        public const string Headset = "M3,18 L3,12 C3,7.03 7.03,3 12,3 C16.97,3 21,7.03 21,12 L21,18 M3,15 L5,15 C6.1,15 7,15.9 7,17 L7,19 C7,20.1 6.1,21 5,21 L4,21 C3.45,21 3,20.55 3,20 Z M21,15 L19,15 C17.9,15 17,15.9 17,17 L17,19 C17,20.1 17.9,21 19,21 L20,21 C20.55,21 21,20.55 21,20 Z";
        public const string Gamepad = "M6,11 L10,11 M8,9 L8,13 M15,12 L15.01,12 M18,10 L18.01,10 M17.32,5 L6.68,5 C4.2,5 2.2,6.95 2.02,9.42 L1.48,16.58 C1.34,18.43 2.8,20 4.66,20 C5.69,20 6.66,19.51 7.26,18.67 L8.75,16.58 C9.13,16.05 9.74,15.74 10.39,15.74 L13.61,15.74 C14.26,15.74 14.87,16.05 15.25,16.58 L16.74,18.67 C17.34,19.51 18.31,20 19.34,20 C21.2,20 22.66,18.43 22.52,16.58 L21.98,9.42 C21.8,6.95 19.8,5 17.32,5 Z";
        public const string Speaker = "M5,2 L19,2 C20.1,2 21,2.9 21,4 L21,20 C21,21.1 20.1,22 19,22 L5,22 C3.9,22 3,21.1 3,20 L3,4 C3,2.9 3.9,2 5,2 Z M12,6 L12.01,6 M12,18 C14.21,18 16,16.21 16,14 C16,11.79 14.21,10 12,10 C9.79,10 8,11.79 8,14 C8,16.21 9.79,18 12,18 Z";
        public const string Stylus = "M17,3 C18.1,1.9 19.9,1.9 21,3 C22.1,4.1 22.1,5.9 21,7 L7.5,20.5 L2,22 L3.5,16.5 Z";
        public const string Wearable = "M9,6 L15,6 C16.66,6 18,7.34 18,9 L18,15 C18,16.66 16.66,18 15,18 L9,18 C7.34,18 6,16.66 6,15 L6,9 C6,7.34 7.34,6 9,6 Z M9,6 L9.6,2.5 L14.4,2.5 L15,6 M9,18 L9.6,21.5 L14.4,21.5 L15,18";
        public const string Laptop = "M4,6 C4,4.9 4.9,4 6,4 L18,4 C19.1,4 20,4.9 20,6 L20,16 L4,16 Z M2,18 L22,18";
        public const string GenericDevice = "M6,7 L18,7 C19.1,7 20,7.9 20,9 L20,15 C20,16.1 19.1,17 18,17 L6,17 C4.9,17 4,16.1 4,15 L4,9 C4,7.9 4.9,7 6,7 Z M22,10 L22,14 M8,11 L8,13 M11,11 L11,13";

        public const string Refresh = "M21,12 C21,16.97 16.97,21 12,21 C7.03,21 3,16.97 3,12 C3,7.03 7.03,3 12,3 C15.3,3 18.18,4.78 19.74,7.43 M21,3 L21,8 L16,8";
        public const string Settings = "M12,15 C13.66,15 15,13.66 15,12 C15,10.34 13.66,9 12,9 C10.34,9 9,10.34 9,12 C9,13.66 10.34,15 12,15 Z M19.4,15 A1.65,1.65 0 0,0 19.73,16.82 L19.79,16.88 A2,2 0 0,1 16.96,19.71 L16.9,19.65 A1.65,1.65 0 0,0 15.08,19.32 A1.65,1.65 0 0,0 14,20.83 L14,21 A2,2 0 0,1 10,21 L10,20.91 A1.65,1.65 0 0,0 8.92,19.4 A1.65,1.65 0 0,0 7.1,19.73 L7.04,19.79 A2,2 0 0,1 4.21,16.96 L4.27,16.9 A1.65,1.65 0 0,0 4.6,15.08 A1.65,1.65 0 0,0 3.09,14 L3,14 A2,2 0 0,1 3,10 L3.09,10 A1.65,1.65 0 0,0 4.6,8.92 A1.65,1.65 0 0,0 4.27,7.1 L4.21,7.04 A2,2 0 0,1 7.04,4.21 L7.1,4.27 A1.65,1.65 0 0,0 8.92,4.6 L9,4.6 A1.65,1.65 0 0,0 10,3.09 L10,3 A2,2 0 0,1 14,3 L14,3.09 A1.65,1.65 0 0,0 15.08,4.6 A1.65,1.65 0 0,0 16.9,4.27 L16.96,4.21 A2,2 0 0,1 19.79,7.04 L19.73,7.1 A1.65,1.65 0 0,0 19.4,8.92 L19.4,9 A1.65,1.65 0 0,0 20.91,10 L21,10 A2,2 0 0,1 21,14 L20.91,14 A1.65,1.65 0 0,0 19.4,15 Z";
        public const string Pin = "M12,17 L12,22 M5,17 L19,17 L17,11 L17,5 L18,3 L6,3 L7,5 L7,11 Z";
        public const string Widget = "M3,5 C3,3.9 3.9,3 5,3 L19,3 C20.1,3 21,3.9 21,5 L21,19 C21,20.1 20.1,21 19,21 L5,21 C3.9,21 3,20.1 3,19 Z M11,11 L18,11 L18,18 L11,18 Z";
        public const string Bolt = "M13,2 L4,14 L12,14 L11,22 L20,10 L12,10 Z";
        public const string Back = "M15,18 L9,12 L15,6";
        public const string Close = "M18,6 L6,18 M6,6 L18,18";

        public static string GetCategoryPath(DeviceCategory category)
        {
            switch (category)
            {
                case DeviceCategory.Mouse: return Mouse;
                case DeviceCategory.Keyboard: return Keyboard;
                case DeviceCategory.Headset: return Headset;
                case DeviceCategory.Gamepad: return Gamepad;
                case DeviceCategory.Speaker: return Speaker;
                case DeviceCategory.Stylus: return Stylus;
                case DeviceCategory.Wearable: return Wearable;
                case DeviceCategory.Laptop: return Laptop;
                default: return GenericDevice;
            }
        }

        public static UIElement CreateIcon(string pathData, Brush brush, double size, double strokeThickness)
        {
            Canvas canvas = new Canvas();
            canvas.Width = 24;
            canvas.Height = 24;

            Path p = new Path();
            p.Data = Geometry.Parse(pathData);
            p.Stroke = brush;
            p.StrokeThickness = strokeThickness;
            p.StrokeLineJoin = PenLineJoin.Round;
            p.StrokeStartLineCap = PenLineCap.Round;
            p.StrokeEndLineCap = PenLineCap.Round;
            canvas.Children.Add(p);

            Viewbox vb = new Viewbox();
            vb.Width = size;
            vb.Height = size;
            vb.Stretch = Stretch.Uniform;
            vb.Child = canvas;
            vb.SnapsToDevicePixels = true;
            return vb;
        }
    }
}
