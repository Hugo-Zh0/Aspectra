using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Aspectra.Services
{
    /// <summary>Valorant display mode, stored in the FullscreenMode key.</summary>
    public enum FullscreenMode
    {
        Windowed = 0,
        WindowedFullscreen = 1,   // the mode the stretched setup uses
        TrueFullscreen = 2
    }

    /// <summary>
    /// Locates and safely edits the correct Valorant GameUserSettings.ini.
    ///
    /// Safety model (do not weaken):
    ///   • Only ever writes while Valorant is fully CLOSED. Touching Riot's files
    ///     while the game (and Vanguard) runs is the pattern that carries ban risk.
    ///   • Backs up the file before every write.
    ///   • Edits surgically, preserving all other lines, the encoding (UTF-8 ± BOM)
    ///     and the existing line endings.
    ///   • After writing, marks the file read-only so Valorant can't revert the
    ///     values on the next launch. Re-applying transparently clears it first.
    /// </summary>
    public sealed class ValorantConfigService
    {
        // Confirmed from a real GameUserSettings.ini.
        // Valorant keeps THREE display-mode keys and reconciles them on launch, so
        // all three must be set or the change gets overwritten from Preferred/LastConfirmed.
        private const string ValorantSection = "/Script/ShooterGame.ShooterGameUserSettings";

        private static readonly string[] FullscreenModeKeys =
            { "FullscreenMode", "PreferredFullscreenMode", "LastConfirmedFullscreenMode" };

        // Fill vs letterbox is a separate setting: False = Fill, True = black bars.
        private static readonly string[] LetterboxKeys =
            { "bShouldLetterbox", "bLastConfirmedShouldLetterbox" };

        private static readonly string[] ValorantProcessNames =
            { "VALORANT", "VALORANT-Win64-Shipping" };

        /// <summary>Base config dir, e.g. %LOCALAPPDATA%\VALORANT\Saved\Config.</summary>
        public string ConfigRoot { get; }

        public ValorantConfigService(string? configRootOverride = null)
        {
            ConfigRoot = configRootOverride ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "VALORANT", "Saved", "Config");
        }

        public static bool IsValorantRunning() =>
            ValorantProcessNames.Any(name => Process.GetProcessesByName(name).Length > 0);

        // ---- Locate the right account's GameUserSettings.ini --------------- //

        /// <summary>
        /// Resolves the GameUserSettings.ini of the last-used account:
        ///   1. Read the PUUID from RiotLocalMachine.ini and match it to an account folder.
        ///   2. Fallback: the account folder whose config was modified most recently.
        /// Returns null if none can be found.
        /// </summary>
        public string? LocateGameUserSettings()
        {
            if (!Directory.Exists(ConfigRoot))
                return null;

            var accountDirs = Directory.GetDirectories(ConfigRoot)
                .Where(d => !string.Equals(Path.GetFileName(d), "WindowsClient", StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (accountDirs.Count == 0)
                return null;

            string? puuid = TryReadLastAccountId();
            if (!string.IsNullOrEmpty(puuid))
            {
                var match = accountDirs.FirstOrDefault(d =>
                    string.Equals(Path.GetFileName(d), puuid, StringComparison.OrdinalIgnoreCase));
                if (match != null)
                {
                    var p = Path.Combine(match, "WindowsClient", "GameUserSettings.ini");
                    if (File.Exists(p)) return p;
                }
            }

            return accountDirs
                .Select(d => Path.Combine(d, "WindowsClient", "GameUserSettings.ini"))
                .Where(File.Exists)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
        }

        /// <summary>
        /// Extracts the last-used PUUID from RiotLocalMachine.ini. Scans for the first
        /// GUID-shaped token rather than a fixed key name, so it survives key renames.
        /// </summary>
        private string? TryReadLastAccountId()
        {
            var localMachine = Path.Combine(ConfigRoot, "WindowsClient", "RiotLocalMachine.ini");
            if (!File.Exists(localMachine))
                return null;

            string text;
            try { text = File.ReadAllText(localMachine); }
            catch { return null; }

            var guid = Regex.Match(text,
                @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
            if (guid.Success) return guid.Value;

            var hex32 = Regex.Match(text, @"\b[0-9a-fA-F]{32}\b");
            return hex32.Success ? hex32.Value : null;
        }

        // ---- Public actions ----------------------------------------------- //

        /// <summary>
        /// Prepare-for-stretched, one click: Windowed Fullscreen on all three mode
        /// keys + Fill (letterbox off) on both letterbox keys, then lock the file.
        /// </summary>
        public ConfigWriteResult SetFill()
        {
            var edits = new Dictionary<string, string>();
            foreach (var key in FullscreenModeKeys)
                edits[key] = ((int)FullscreenMode.WindowedFullscreen).ToString();
            foreach (var key in LetterboxKeys)
                edits[key] = "False";

            return ApplyKeys(edits, "Set Valorant to Windowed Fullscreen + Fill and locked the file so it can't revert.");
        }

        /// <summary>Clears the read-only lock so Valorant can change video settings again.</summary>
        public ConfigWriteResult UnlockConfig()
        {
            var path = LocateGameUserSettings();
            if (path == null)
                return ConfigWriteResult.Blocked("Could not find GameUserSettings.ini.");

            try
            {
                SetReadOnly(path, false);
                return ConfigWriteResult.Ok(path, null, true, "Unlocked GameUserSettings.ini - Valorant can change video settings again.");
            }
            catch (Exception ex)
            {
                return ConfigWriteResult.Blocked($"Couldn't unlock: {ex.Message}");
            }
        }

        /// <summary>Reads the current video settings for display/verification (no changes).</summary>
        public ValorantVideoSettings ReadCurrentSettings()
        {
            var path = LocateGameUserSettings();
            if (path == null)
                return new ValorantVideoSettings(-1, true, 0, 0, false);

            string text;
            try { text = File.ReadAllText(path); }
            catch { return new ValorantVideoSettings(-1, true, 0, 0, false); }

            return new ValorantVideoSettings(
                ReadInt(text, "FullscreenMode", -1),
                ReadBool(text, "bShouldLetterbox", true),
                ReadInt(text, "ResolutionSizeX", 0),
                ReadInt(text, "ResolutionSizeY", 0),
                true);
        }

        // ---- Internals ---------------------------------------------------- //

        private ConfigWriteResult ApplyKeys(IDictionary<string, string> edits, string successMessage)
        {
            if (IsValorantRunning())
                return ConfigWriteResult.Blocked("Valorant is running. Close the game before changing this setting.");

            var path = LocateGameUserSettings();
            if (path == null)
                return ConfigWriteResult.Blocked("Could not find GameUserSettings.ini. Launch and quit Valorant once so it's created.");

            try
            {
                string backup = BackupFile(path);
                bool changed = false;
                foreach (var (key, value) in edits)
                    changed |= SetIniValue(path, ValorantSection, key, value, matchAnySection: true);

                SetReadOnly(path, true); // stop Valorant reverting the values on next launch
                return ConfigWriteResult.Ok(path, backup, changed, successMessage);
            }
            catch (Exception ex)
            {
                return ConfigWriteResult.Blocked($"Write failed: {ex.Message}");
            }
        }

        /// <summary>Creates a timestamped .bak next to the file and returns its path.</summary>
        public string BackupFile(string path)
        {
            string backup = $"{path}.aspectra-{DateTime.Now:yyyyMMdd-HHmmss}.bak";
            File.Copy(path, backup, overwrite: true);
            return backup;
        }

        /// <summary>
        /// Surgical INI edit that preserves other lines, encoding and line endings.
        /// With matchAnySection, an existing key is updated wherever it appears;
        /// section is only used to create the key if it's missing. Returns true if changed.
        /// </summary>
        public bool SetIniValue(string path, string section, string key, string value, bool matchAnySection = false)
        {
            SetReadOnly(path, false);

            byte[] raw = File.ReadAllBytes(path);
            bool hasBom = raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF;
            var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: hasBom);

            string content = File.ReadAllText(path, encoding);
            string newline = content.Contains("\r\n") ? "\r\n" : "\n";
            var lines = content.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None).ToList();
            string desiredLine = $"{key}={value}";
            string keyPrefix = key + "=";

            if (matchAnySection)
            {
                for (int i = 0; i < lines.Count; i++)
                {
                    if (!lines[i].TrimStart().StartsWith(keyPrefix, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (lines[i] == desiredLine) return false;
                    lines[i] = desiredLine;
                    File.WriteAllText(path, string.Join(newline, lines), encoding);
                    return true;
                }
            }

            (int start, int end) = FindSection(lines, section);

            if (start < 0)
            {
                if (lines.Count > 0 && lines[^1].Length != 0) lines.Add("");
                lines.Add($"[{section}]");
                lines.Add(desiredLine);
            }
            else
            {
                int keyLine = -1;
                for (int i = start + 1; i < end; i++)
                {
                    if (lines[i].TrimStart().StartsWith(keyPrefix, StringComparison.OrdinalIgnoreCase))
                    {
                        keyLine = i;
                        break;
                    }
                }

                if (keyLine >= 0)
                {
                    if (lines[keyLine] == desiredLine) return false;
                    lines[keyLine] = desiredLine;
                }
                else
                {
                    lines.Insert(end, desiredLine);
                }
            }

            File.WriteAllText(path, string.Join(newline, lines), encoding);
            return true;
        }

        private static (int start, int end) FindSection(List<string> lines, string section)
        {
            int start = -1, end = lines.Count;
            for (int i = 0; i < lines.Count; i++)
            {
                var t = lines[i].Trim();
                if (!t.StartsWith("[") || !t.EndsWith("]")) continue;

                if (start >= 0) return (start, i); // next header closes our section
                if (string.Equals(t[1..^1], section, StringComparison.OrdinalIgnoreCase))
                    start = i;
            }
            return (start, end);
        }

        private static int ReadInt(string text, string key, int fallback)
        {
            var m = Regex.Match(text, $@"(?m)^\s*{Regex.Escape(key)}=(-?\d+)");
            return m.Success && int.TryParse(m.Groups[1].Value, out int v) ? v : fallback;
        }

        private static bool ReadBool(string text, string key, bool fallback)
        {
            var m = Regex.Match(text, $@"(?m)^\s*{Regex.Escape(key)}=(\w+)");
            return m.Success ? m.Groups[1].Value.Equals("True", StringComparison.OrdinalIgnoreCase) : fallback;
        }

        private static void SetReadOnly(string path, bool readOnly)
        {
            var attrs = File.GetAttributes(path);
            File.SetAttributes(path, readOnly ? attrs | FileAttributes.ReadOnly
                                              : attrs & ~FileAttributes.ReadOnly);
        }
    }

    public readonly record struct ConfigWriteResult(
        bool Success, bool Changed, string? Path, string? BackupPath, string? Message)
    {
        public static ConfigWriteResult Ok(string path, string? backup, bool changed, string message) =>
            new(true, changed, path, backup, changed ? message : $"{message} (already set)");

        public static ConfigWriteResult Blocked(string message) =>
            new(false, false, null, null, message);
    }

    /// <summary>Snapshot of the video settings Aspectra cares about.</summary>
    public readonly record struct ValorantVideoSettings(
        int FullscreenMode, bool Letterbox, int Width, int Height, bool Found)
    {
        public string DisplayModeName => FullscreenMode switch
        {
            0 => "Windowed",
            1 => "Windowed Fullscreen",
            2 => "True Fullscreen",
            _ => "unknown"
        };

        public string Describe() => Found
            ? $"{Width}×{Height}, {DisplayModeName}, {(Letterbox ? "Letterbox (black bars)" : "Fill")}"
            : "GameUserSettings.ini not found.";
    }
}