using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace Aspectra.Services
{
    /// <summary>
    /// Launches Valorant the normal way - by starting RiotClientServices.exe with
    /// the arguments the desktop shortcut uses. Just "open the game", so no
    /// anti-cheat exposure.
    ///
    /// Finding the client, in order of reliability:
    ///   1. A path the user picked manually (saved in settings).
    ///   2. Riot's own install manifest, C:\ProgramData\Riot Games\RiotClientInstalls.json
    ///      - this is authoritative no matter where Valorant was installed.
    ///   3. A few common install locations, as a last resort.
    /// </summary>
    public static class ValorantLauncher
    {
        private const string LaunchArgs = "--launch-product=valorant --launch-patchline=live";

        public static bool Launch(out string message, string? overridePath = null)
        {
            var client = FindRiotClient(overridePath);
            if (client == null)
            {
                message = "Couldn't find RiotClientServices.exe automatically - click Launch again to locate it manually.";
                return false;
            }

            try
            {
                bool isRiotClient = string.Equals(
                    Path.GetFileName(client), "RiotClientServices.exe", StringComparison.OrdinalIgnoreCase);

                Process.Start(new ProcessStartInfo
                {
                    FileName = client,
                    Arguments = isRiotClient ? LaunchArgs : "",
                    UseShellExecute = true,
                });
                message = "Launching Valorant…";
                return true;
            }
            catch (Exception ex)
            {
                message = $"Failed to launch: {ex.Message}";
                return false;
            }
        }

        public static string? FindRiotClient(string? overridePath = null)
        {
            if (!string.IsNullOrWhiteSpace(overridePath) && File.Exists(overridePath))
                return overridePath;

            var fromManifest = FromInstallsManifest();
            if (fromManifest != null) return fromManifest;

            foreach (var p in CandidatePaths())
                if (File.Exists(p)) return p;

            return null;
        }

        /// <summary>Reads the path straight from Riot's install manifest.</summary>
        private static string? FromInstallsManifest()
        {
            try
            {
                string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
                string manifest = Path.Combine(programData, "Riot Games", "RiotClientInstalls.json");
                if (!File.Exists(manifest)) return null;

                using var doc = JsonDocument.Parse(File.ReadAllText(manifest));
                var root = doc.RootElement;

                foreach (var key in new[] { "rc_live", "rc_default", "rc_beta" })
                {
                    if (root.TryGetProperty(key, out var v) &&
                        v.ValueKind == JsonValueKind.String)
                    {
                        var path = v.GetString();
                        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                            return path;
                    }
                }
            }
            catch { /* malformed / missing -> fall through */ }
            return null;
        }

        private static string[] CandidatePaths()
        {
            string pf    = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pfx86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            return new[]
            {
                @"C:\Riot Games\Riot Client\RiotClientServices.exe",
                Path.Combine(pf,    "Riot Games", "Riot Client", "RiotClientServices.exe"),
                Path.Combine(pfx86, "Riot Games", "Riot Client", "RiotClientServices.exe"),
            };
        }
    }
}