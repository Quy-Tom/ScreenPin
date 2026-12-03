
using System;
using Microsoft.Win32;

namespace ScreenPin.Services
{
    public sealed class StartupService
    {
        public static StartupService Instance { get; }
            = new StartupService();

        private const string RegistryPath =
            @"Software\Microsoft\Windows\CurrentVersion\Run";

        private const string ApplicationName =
            "ScreenPin";

        private StartupService()
        {
        }

        private string GetStartupCommand()
        {
            string executablePath =
                Environment.ProcessPath
                ?? throw new InvalidOperationException(
                    "Cannot determine executable path.");

            return $"\"{executablePath}\" --startup";
        }

        public bool IsEnabled()
        {
            using var key =
                Registry.CurrentUser.OpenSubKey(
                    RegistryPath,
                    writable: false);

            return key?.GetValue(ApplicationName)
                is string value
                && string.Equals(
                    value,
                    GetStartupCommand(),
                    StringComparison.OrdinalIgnoreCase);
        }

        public void SetEnabled(bool enabled)
        {
            using var key =
                Registry.CurrentUser.CreateSubKey(
                    RegistryPath,
                    writable: true)
                ?? throw new InvalidOperationException(
                    "Cannot access startup registry.");

            if (enabled)
            {
                key.SetValue(
                    ApplicationName,
                    GetStartupCommand(),
                    RegistryValueKind.String);
            }
            else
            {
                key.DeleteValue(
                    ApplicationName,
                    throwOnMissingValue: false);
            }

            System.Diagnostics.Debug.WriteLine(
                $"[Startup] Enabled: {enabled}");
        }
    }
}
