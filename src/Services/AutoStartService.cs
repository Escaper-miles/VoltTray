using System;
using System.Diagnostics;
using Microsoft.Win32;

namespace VoltTray.Services
{
    public static class AutoStartService
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppValueName = "VoltTray";

        public static string GetExecutablePath()
        {
            try
            {
                return Process.GetCurrentProcess().MainModule.FileName;
            }
            catch
            {
                return System.Reflection.Assembly.GetExecutingAssembly().Location;
            }
        }

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(AppValueName);
                    if (val == null) return false;
                    string s = val.ToString().Trim();
                    return !string.IsNullOrEmpty(s);
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool SetAutoStart(bool enable)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null) return false;
                    if (enable)
                    {
                        string exePath = GetExecutablePath();
                        string command = string.Format("\"{0}\" --minimized", exePath);
                        key.SetValue(AppValueName, command, RegistryValueKind.String);
                    }
                    else
                    {
                        if (key.GetValue(AppValueName) != null)
                        {
                            key.DeleteValue(AppValueName, false);
                        }
                    }
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
