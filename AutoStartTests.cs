using System;
using System.Security;
using Microsoft.Win32;

namespace OrbitDesktop
{
    internal static class AutoStartTests
    {
        private static int assertions;
        private static void Check(bool condition, string message)
        {
            assertions++;
            if (!condition) throw new Exception(message);
        }

        public static int Main()
        {
            // Compile with a copy of AutoStart.cs whose RunKey is replaced by a unique test-only key.
            // Refuse to run against the production startup key even if compiled incorrectly.
            if (!AutoStart.RunKey.StartsWith(@"Software\OrbitDesktopPortableTests\", StringComparison.Ordinal))
            {
                Console.Error.WriteLine("REFUSED: AutoStartTests requires an isolated test registry key.");
                return 3;
            }
            try
            {
                string originalPath = @"D:\Desktop\Desktop Pet\OrbitDesktop.exe";
                string movedPath = @"D:\Another Folder\OrbitDesktop.exe";
                Check(!AutoStart.IsEnabled(originalPath), "Missing registration is off");
                AutoStart.SetEnabled(originalPath, false);
                using (RegistryKey absent = Registry.CurrentUser.OpenSubKey(AutoStart.RunKey))
                    Check(absent == null, "Disabling an absent registration does not create a key");

                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(AutoStart.RunKey))
                    key.SetValue("UnrelatedEntry", "preserve-me");
                AutoStart.SetEnabled(originalPath, true);
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(AutoStart.RunKey))
                {
                    Check((string)key.GetValue(AutoStart.ValueName) == "\"" + originalPath + "\"", "Paths with spaces are quoted as a single executable");
                    Check(key.GetValueKind(AutoStart.ValueName) == RegistryValueKind.String, "Registration is REG_SZ");
                    Check((string)key.GetValue("UnrelatedEntry") == "preserve-me", "Enabling preserves other values");
                }
                Check(AutoStart.IsEnabled(originalPath), "Enabled path is recognized");
                Check(AutoStart.IsEnabled(originalPath.ToLowerInvariant()), "Windows path comparison is case-insensitive");
                Check(!AutoStart.IsEnabled(movedPath), "Registration for another location is not reported as current");
                AutoStart.SetEnabled(movedPath, true);
                Check(AutoStart.IsEnabled(movedPath) && !AutoStart.IsEnabled(originalPath), "Enabling after moving updates the executable path");
                AutoStart.SetEnabled(movedPath, false);
                AutoStart.SetEnabled(movedPath, false);
                Check(!AutoStart.IsEnabled(movedPath), "Disable is idempotent");
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(AutoStart.RunKey, true))
                {
                    Check((string)key.GetValue("UnrelatedEntry") == "preserve-me", "Disabling preserves other values");
                    key.SetValue(AutoStart.ValueName, 1, RegistryValueKind.DWord);
                }
                Check(!AutoStart.IsEnabled(movedPath), "Unexpected value types are not treated as enabled");
                Console.WriteLine("PASS: " + assertions + " isolated autostart assertions");
                return 0;
            }
            catch (SecurityException error)
            {
                Console.Error.WriteLine("BLOCKED: isolated registry test permission: " + error.Message);
                return 2;
            }
            catch (UnauthorizedAccessException error)
            {
                Console.Error.WriteLine("BLOCKED: isolated registry test permission: " + error.Message);
                return 2;
            }
            finally
            {
                try { Registry.CurrentUser.DeleteSubKeyTree(AutoStart.RunKey, false); }
                catch (SecurityException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
