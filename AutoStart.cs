using System;
using System.IO;
using Microsoft.Win32;

namespace OrbitDesktop
{
    public static class AutoStart
    {
        // Current-user logon only. Never register until the user enables the setting.
        internal const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        internal const string ValueName = "OrbitDesktopPortable";

        internal static string CommandFor(string exePath)
        {
            return "\"" + Path.GetFullPath(exePath) + "\"";
        }

        public static bool IsEnabled(string exePath)
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, false))
            {
                string command = key == null ? null : key.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                return String.Equals(command, CommandFor(exePath), StringComparison.OrdinalIgnoreCase);
            }
        }

        public static void SetEnabled(string exePath, bool enabled)
        {
            if (enabled)
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
                    key.SetValue(ValueName, CommandFor(exePath), RegistryValueKind.String);
            }
            else
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                    if (key != null) key.DeleteValue(ValueName, false);
            }
        }
    }
}
