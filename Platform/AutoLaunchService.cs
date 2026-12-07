using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using Nova.Utilities;

namespace Nova.Platform
{
    /// <summary>
    /// Manages the "launch Nova automatically when Windows starts"
    /// preference. The setting lives in
    /// <c>HKCU\Software\Microsoft\Windows\CurrentVersion\Run\Nova</c>
    /// (per-user — no admin required, no UAC prompt). The value
    /// is a quoted path to the current Nova executable, so the
    /// user's own profile, not the all-users one, gets the
    /// auto-launch behaviour.
    ///
    /// Opt-in only. We never enable this on first install: the
    /// user has to call <see cref="Enable"/> from a Settings card
    /// or an explicit agent command.
    /// </summary>
    public static class AutoLaunchService
    {
        private const string RegistryValueName = "Nova";
        private const string RegistryKeyPath =
            @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static bool IsEnabled
        {
            get
            {
                try
                {
                    using var key = Registry.CurrentUser.OpenSubKey(RegistryKeyPath, writable: false);
                    return key?.GetValue(RegistryValueName) is string s && !string.IsNullOrWhiteSpace(s);
                }
                catch (Exception ex)
                {
                    Logger.LogWarning($"AutoLaunchService: failed to read registry state — {ex.Message}");
                    return false;
                }
            }
        }

        /// <summary>
        /// Adds Nova to the current user's Run key, pointing at
        /// the running executable. If the entry already exists with
        /// a different path, it gets replaced (e.g. the user moved
        /// the install folder).
        /// </summary>
        public static bool Enable()
        {
            try
            {
                var exePath = ResolveExecutablePath();
                if (string.IsNullOrEmpty(exePath))
                {
                    Logger.LogWarning("AutoLaunchService.Enable: could not resolve Nova.exe path.");
                    return false;
                }

                using var key = Registry.CurrentUser.CreateSubKey(RegistryKeyPath, writable: true);
                if (key == null)
                {
                    Logger.LogWarning("AutoLaunchService.Enable: could not open Run key for writing.");
                    return false;
                }

                // Wrap the path in quotes so a path that contains
                // spaces (e.g. "C:\Program Files\Nova\") still
                // launches correctly.
                key.SetValue(RegistryValueName, $"\"{exePath}\"", RegistryValueKind.String);
                Logger.LogInfo($"AutoLaunchService: enabled — {exePath}");
                return true;
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "AutoLaunchService.Enable");
                return false;
            }
        }

        /// <summary>
        /// Removes the auto-launch entry if present. Safe to call
        /// when the entry doesn't exist.
        /// </summary>
        public static bool Disable()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RegistryKeyPath, writable: true);
                if (key == null) return true;
                if (key.GetValue(RegistryValueName) == null) return true;
                key.DeleteValue(RegistryValueName, throwOnMissingValue: false);
                Logger.LogInfo("AutoLaunchService: disabled.");
                return true;
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "AutoLaunchService.Disable");
                return false;
            }
        }

        private static string? ResolveExecutablePath()
        {
            // Process.MainModule.FileName is the most reliable
            // source — it points at the actual binary on disk
            // (which may differ from the launch directory if
            // Nova was started via a shortcut or a `dotnet run`).
            try
            {
                var p = Process.GetCurrentProcess().MainModule?.FileName;
                if (!string.IsNullOrEmpty(p) && File.Exists(p)) return p;
            }
            catch
            {
                // Some hosts (e.g. unit-test runners) restrict
                // MainModule access; fall through to the
                // Environment.ProcessPath fallback.
            }

            var envPath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(envPath) && File.Exists(envPath)) return envPath;

            return null;
        }
    }
}
