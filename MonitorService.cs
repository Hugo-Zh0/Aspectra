using System;
using System.Diagnostics;

namespace Aspectra.Services
{
    /// <summary>
    /// Enables/disables monitor devices in Device Manager (feature 6) using the
    /// built-in PnpDevice PowerShell cmdlets, run elevated via a UAC prompt.
    ///
    /// We self-elevate per action rather than running the whole app as admin, so
    /// that launching Valorant from Aspectra doesn't inherit elevation (an elevated
    /// game client can cause its own problems).
    ///
    /// "Disable all monitors" is the stretched-res trick from the readme: with the
    /// monitor devices disabled, the GPU stops enforcing the panel's native EDID,
    /// so a stretched mode fills the screen instead of letterboxing.
    /// ALWAYS pair it with "Enable all monitors" to undo.
    /// </summary>
    public static class MonitorService
    {
        public static bool DisableAll(out string message) => Run(
            "Get-PnpDevice -Class Monitor -Status OK -ErrorAction SilentlyContinue | Disable-PnpDevice -Confirm:$false",
            "Disable request sent - approve the admin prompt. Screens may flicker; that's expected.",
            out message);

        public static bool EnableAll(out string message) => Run(
            "Get-PnpDevice -Class Monitor -ErrorAction SilentlyContinue | Enable-PnpDevice -Confirm:$false",
            "Enable request sent - approve the admin prompt. Monitors should come back.",
            out message);

        private static bool Run(string psCommand, string okMessage, out string message)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = $"-NoProfile -ExecutionPolicy Bypass -Command \"{psCommand}\"",
                    UseShellExecute = true,   // required for the runas verb
                    Verb = "runas",           // triggers the UAC elevation prompt
                    WindowStyle = ProcessWindowStyle.Hidden,
                    CreateNoWindow = true,
                };
                Process.Start(psi);
                message = okMessage;
                return true;
            }
            catch (Exception ex)
            {
                // The most common case: user clicked "No" on the UAC prompt.
                message = $"Couldn't run (admin prompt declined?): {ex.Message}";
                return false;
            }
        }
    }
}