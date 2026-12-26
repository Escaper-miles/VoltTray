using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using VoltTray.Models;

namespace VoltTray.Services
{
    public static class TrayIconRenderer
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public static Color GetLevelColor(int? percent, bool? charging)
        {
            if (!percent.HasValue)
            {
                return Color.FromArgb(255, 132, 146, 166); // Slate gray
            }
            if (charging.HasValue && charging.Value)
            {
                return Color.FromArgb(255, 56, 189, 248); // Sky blue
            }
            int p = percent.Value;
            if (p <= 20) return Color.FromArgb(255, 239, 68, 68);   // Rose red
            if (p <= 45) return Color.FromArgb(255, 245, 158, 11);  // Amber
            return Color.FromArgb(255, 16, 185, 129);               // Emerald
        }

        public static Icon RenderTrayIcon(DeviceBatteryInfo device, string trayIconMode, bool darkTaskbar)
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);

                int? pct = device != null ? device.BatteryPercent : null;
                bool? chg = device != null ? device.IsCharging : null;
                Color accent = GetLevelColor(pct, chg);

                if (string.Equals(trayIconMode, "IconOnly", StringComparison.OrdinalIgnoreCase) || !pct.HasValue)
                {
                    DrawBatterySilhouette(g, pct, chg, accent, darkTaskbar);
                }
                else
                {
                    DrawNumericBadge(g, pct.Value, chg.HasValue && chg.Value, accent);
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (Icon raw = Icon.FromHandle(hIcon))
                    {
                        return (Icon)raw.Clone();
                    }
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }

        private static void DrawNumericBadge(Graphics g, int percent, bool charging, Color accent)
        {
            // Vibrant rounded squircle badge that stays legible in both dark & light Windows taskbars / hidden tray
            using (GraphicsPath bgPath = CreateRoundedRect(new RectangleF(1.5f, 2.5f, 29f, 27f), 7f))
            using (SolidBrush bgBrush = new SolidBrush(Color.FromArgb(245, 24, 28, 38)))
            using (Pen borderPen = new Pen(accent, 2.4f))
            {
                g.FillPath(bgBrush, bgPath);
                g.DrawPath(borderPen, bgPath);
            }

            // Bottom thin progress bar strip inside badge
            float fillWidth = Math.Max(2f, 22f * Math.Min(100, Math.Max(0, percent)) / 100f);
            using (SolidBrush trackBrush = new SolidBrush(Color.FromArgb(70, 255, 255, 255)))
            using (SolidBrush fillBrush = new SolidBrush(accent))
            {
                g.FillRectangle(trackBrush, 5f, 24.5f, 22f, 2.5f);
                g.FillRectangle(fillBrush, 5f, 24.5f, fillWidth, 2.5f);
            }

            string text = percent >= 100 ? "99" : percent.ToString();
            float fontSize = percent >= 100 ? 12.5f : (percent >= 10 ? 13.5f : 14f);
            if (percent == 100) text = "FL";

            using (Font font = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush textBrush = new SolidBrush(Color.White))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(text, font, textBrush, new RectangleF(1.5f, 3.5f, 29f, 20.5f), sf);
            }

            // Tiny charging indicator dot on top-right
            if (charging)
            {
                using (SolidBrush dotBrush = new SolidBrush(Color.FromArgb(255, 56, 189, 248)))
                {
                    g.FillEllipse(dotBrush, 23f, 2f, 7f, 7f);
                }
            }
        }

        private static void DrawBatterySilhouette(Graphics g, int? percent, bool? charging, Color accent, bool darkTaskbar)
        {
            Color stroke = darkTaskbar ? Color.FromArgb(240, 242, 246, 252) : Color.FromArgb(240, 32, 38, 48);

            // Horizontal battery body
            using (GraphicsPath body = CreateRoundedRect(new RectangleF(2.5f, 7.5f, 23.5f, 17f), 3.5f))
            using (Pen pen = new Pen(stroke, 2.2f))
            {
                g.DrawPath(pen, body);
            }

            // Positive terminal cap
            using (SolidBrush capBrush = new SolidBrush(stroke))
            {
                g.FillRectangle(capBrush, 27.5f, 12.5f, 2.5f, 7f);
            }

            if (percent.HasValue)
            {
                float maxW = 18.5f;
                float w = Math.Max(2f, maxW * Math.Min(100, Math.Max(0, percent.Value)) / 100f);
                using (GraphicsPath fill = CreateRoundedRect(new RectangleF(5f, 10f, w, 12f), 1.5f))
                using (SolidBrush fillBrush = new SolidBrush(accent))
                {
                    g.FillPath(fillBrush, fill);
                }
            }
            else
            {
                // Draw subtle question/dash mark when no battery device detected yet
                using (Pen dashPen = new Pen(Color.FromArgb(180, stroke), 2f))
                {
                    g.DrawLine(dashPen, 10f, 16f, 18.5f, 16f);
                }
            }

            if (charging.HasValue && charging.Value)
            {
                PointF[] bolt = new PointF[]
                {
                    new PointF(16f, 9f),
                    new PointF(11.5f, 16.5f),
                    new PointF(14.8f, 16.5f),
                    new PointF(12.8f, 23f),
                    new PointF(17.8f, 15f),
                    new PointF(14.5f, 15f)
                };
                using (SolidBrush boltBrush = new SolidBrush(Color.White))
                {
                    g.FillPolygon(boltBrush, bolt);
                }
            }
        }

        public static string BuildTrayTooltip(ScanSnapshot snapshot)
        {
            // .NET Framework NotifyIcon.Text supports max 63 characters safely
            const int maxLen = 63;
            if (snapshot == null || snapshot.Devices == null || snapshot.Devices.Count == 0)
            {
                return "VoltTray 外设电量\n暂未检测到上报电量的外设";
            }

            List<string> lines = new List<string>();
            lines.Add(string.Format("外设电量 ({0})", snapshot.Devices.Count));

            for (int i = 0; i < snapshot.Devices.Count && i < 3; i++)
            {
                DeviceBatteryInfo d = snapshot.Devices[i];
                string shortName = d.EffectiveName;
                if (shortName.Length > 12) shortName = shortName.Substring(0, 11) + "…";
                string chg = (d.IsCharging.HasValue && d.IsCharging.Value) ? "⚡" : "";
                string line = string.Format("{0}: {1}%{2}", shortName, d.BatteryPercent.HasValue ? d.BatteryPercent.Value : 0, chg);

                string candidate = string.Join("\n", lines.ToArray()) + "\n" + line;
                if (candidate.Length <= maxLen)
                {
                    lines.Add(line);
                }
                else
                {
                    break;
                }
            }

            string text = string.Join("\n", lines.ToArray());
            if (text.Length > maxLen)
            {
                text = text.Substring(0, maxLen - 1) + "…";
            }
            return text;
        }

        private static GraphicsPath CreateRoundedRect(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = radius * 2f;
            if (d > rect.Width) d = rect.Width;
            if (d > rect.Height) d = rect.Height;
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
