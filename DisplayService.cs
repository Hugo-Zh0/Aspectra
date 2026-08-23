using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace Aspectra.Services
{
    /// <summary>A distinct display mode. RefreshHz of 0 means "unspecified".</summary>
    public readonly record struct DisplayMode(int Width, int Height, int RefreshHz)
    {
        public override string ToString() =>
            RefreshHz > 0 ? $"{Width} x {Height} @ {RefreshHz}Hz" : $"{Width} x {Height}";
    }

    /// <summary>Outcome of an attempt to change resolution.</summary>
    public readonly record struct DisplayChangeResult(bool Success, string Message)
    {
        public static DisplayChangeResult Ok(DisplayMode m) => new(true, $"Applied {m}.");
        public static DisplayChangeResult BadMode(DisplayMode m) =>
            new(false, $"{m} isn't a mode your driver knows - disable monitors first, or create it in your GPU software.");
        public static DisplayChangeResult Fail(string msg) => new(false, msg);
    }

    /// <summary>
    /// Resolution engine. Pure Win32 (ChangeDisplaySettingsEx) - no admin, no
    /// NVIDIA/AMD SDK, and it never touches any game. Changes are applied
    /// dynamically for the session (dwFlags = 0): they take effect immediately,
    /// survive this process exiting, and are NOT written to the registry, so a
    /// reboot always returns you to your real native mode. RestoreNative() puts it
    /// back on demand.
    /// </summary>
    public sealed class DisplayService
    {
        private DEVMODE _native;

        public DisplayService()
        {
            // Capture the mode we started in so we can always get back to it.
            _native = QueryMode(ENUM_CURRENT_SETTINGS)
                      ?? throw new InvalidOperationException("Could not read the current display mode.");
        }

        /// <summary>The resolution Aspectra started in - your "default".</summary>
        public DisplayMode Native => ToMode(_native);

        /// <summary>The resolution currently active right now.</summary>
        public DisplayMode Current =>
            QueryMode(ENUM_CURRENT_SETTINGS) is { } dm ? ToMode(dm) : Native;

        /// <summary>
        /// All supported resolutions, de-duplicated to one entry per width×height
        /// (keeping the highest refresh rate), sorted largest-first.
        /// </summary>
        public IReadOnlyList<DisplayMode> ListResolutions()
        {
            return EnumerateRaw()
                .GroupBy(m => (m.Width, m.Height))
                .Select(g => g.OrderByDescending(m => m.RefreshHz).First())
                .OrderByDescending(m => m.Width).ThenByDescending(m => m.Height)
                .ToList();
        }

        /// <summary>Highest refresh rate the driver reports for a given width×height, or 0 if none.</summary>
        public int HighestRefreshFor(int width, int height) =>
            EnumerateRaw().Where(m => m.Width == width && m.Height == height)
                          .Select(m => m.RefreshHz).DefaultIfEmpty(0).Max();

        /// <summary>True if the driver already knows this width×height (any refresh).</summary>
        public bool ResolutionExists(int width, int height) =>
            EnumerateRaw().Any(m => m.Width == width && m.Height == height);

        /// <summary>
        /// Apply a resolution. If refreshHz is 0, the highest available refresh for
        /// that size is chosen automatically. If the driver doesn't know the mode,
        /// the result reports it isn't available (disable monitors, or create it in
        /// the GPU control panel first).
        /// </summary>
        public DisplayChangeResult Apply(int width, int height, int refreshHz = 0)
        {
            // Prefer an exact enumerated DEVMODE (most reliable); highest refresh by default.
            var candidates = EnumerateRawDevmodes()
                .Where(d => d.dmPelsWidth == (uint)width && d.dmPelsHeight == (uint)height)
                .OrderByDescending(d => d.dmDisplayFrequency)
                .ToList();

            DEVMODE dm;
            if (candidates.Count == 0)
            {
                // Not enumerated: hand-build and let the driver accept or reject it.
                dm = BuildMode(width, height, refreshHz > 0 ? refreshHz : (int)_native.dmDisplayFrequency);
            }
            else
            {
                dm = candidates.FirstOrDefault(d => refreshHz > 0 && d.dmDisplayFrequency == (uint)refreshHz);
                if (dm.dmSize == 0) dm = candidates[0]; // no exact refresh match -> highest
            }

            int code = ChangeDisplaySettingsEx(null, ref dm, IntPtr.Zero, CDS_DYNAMIC, IntPtr.Zero);
            var target = new DisplayMode(width, height, (int)dm.dmDisplayFrequency);

            return code switch
            {
                DISP_CHANGE_SUCCESSFUL => DisplayChangeResult.Ok(target),
                DISP_CHANGE_BADMODE    => DisplayChangeResult.BadMode(target),
                DISP_CHANGE_RESTART    => DisplayChangeResult.Fail("Windows wants a restart to apply this mode."),
                _                      => DisplayChangeResult.Fail($"Change failed (code {code})."),
            };
        }

        /// <summary>Validate a mode without applying it (CDS_TEST). True = driver would accept it.</summary>
        public bool CanApply(int width, int height, int refreshHz = 0)
        {
            var dm = BuildMode(width, height, refreshHz > 0 ? refreshHz : (int)_native.dmDisplayFrequency);
            return ChangeDisplaySettingsEx(null, ref dm, IntPtr.Zero, CDS_TEST, IntPtr.Zero) == DISP_CHANGE_SUCCESSFUL;
        }

        /// <summary>Return to the resolution Aspectra started in.</summary>
        public DisplayChangeResult RestoreNative()
        {
            var dm = _native;
            int code = ChangeDisplaySettingsEx(null, ref dm, IntPtr.Zero, CDS_DYNAMIC, IntPtr.Zero);
            return code == DISP_CHANGE_SUCCESSFUL
                ? DisplayChangeResult.Ok(Native)
                : DisplayChangeResult.Fail($"Restore failed (code {code}).");
        }

        // ------------------------------------------------------------------ //
        //  Enumeration helpers                                                //
        // ------------------------------------------------------------------ //

        private static IEnumerable<DisplayMode> EnumerateRaw() =>
            EnumerateRawDevmodes().Select(ToMode);

        private static IEnumerable<DEVMODE> EnumerateRawDevmodes()
        {
            int i = 0;
            while (QueryMode(i) is { } dm)
            {
                yield return dm;
                i++;
            }
        }

        private static DEVMODE? QueryMode(int modeIndex)
        {
            var dm = new DEVMODE { dmSize = (ushort)Marshal.SizeOf<DEVMODE>() };
            return EnumDisplaySettings(null, modeIndex, ref dm) ? dm : (DEVMODE?)null;
        }

        private static DEVMODE BuildMode(int width, int height, int refreshHz)
        {
            return new DEVMODE
            {
                dmSize = (ushort)Marshal.SizeOf<DEVMODE>(),
                dmPelsWidth = (uint)width,
                dmPelsHeight = (uint)height,
                dmBitsPerPel = 32,
                dmDisplayFrequency = (uint)refreshHz,
                dmFields = DM_PELSWIDTH | DM_PELSHEIGHT | DM_BITSPERPEL | DM_DISPLAYFREQUENCY,
            };
        }

        private static DisplayMode ToMode(DEVMODE dm) =>
            new((int)dm.dmPelsWidth, (int)dm.dmPelsHeight, (int)dm.dmDisplayFrequency);

        // ------------------------------------------------------------------ //
        //  Win32                                                              //
        // ------------------------------------------------------------------ //

        private const int ENUM_CURRENT_SETTINGS = -1;

        private const uint DM_BITSPERPEL        = 0x00040000;
        private const uint DM_PELSWIDTH         = 0x00080000;
        private const uint DM_PELSHEIGHT        = 0x00100000;
        private const uint DM_DISPLAYFREQUENCY  = 0x00400000;

        private const uint CDS_DYNAMIC = 0x00000000; // apply now, session-only, no registry write
        private const uint CDS_TEST    = 0x00000002;

        private const int DISP_CHANGE_SUCCESSFUL = 0;
        private const int DISP_CHANGE_RESTART    = 1;
        private const int DISP_CHANGE_BADMODE    = -2;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplaySettings(string? deviceName, int modeNum, ref DEVMODE devMode);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int ChangeDisplaySettingsEx(
            string? deviceName, ref DEVMODE devMode, IntPtr hwnd, uint flags, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmDeviceName;
            public ushort dmSpecVersion;
            public ushort dmDriverVersion;
            public ushort dmSize;
            public ushort dmDriverExtra;
            public uint dmFields;
            public int dmPositionX;
            public int dmPositionY;
            public uint dmDisplayOrientation;
            public uint dmDisplayFixedOutput;
            public short dmColor;
            public short dmDuplex;
            public short dmYResolution;
            public short dmTTOption;
            public short dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmFormName;
            public ushort dmLogPixels;
            public uint dmBitsPerPel;
            public uint dmPelsWidth;
            public uint dmPelsHeight;
            public uint dmDisplayFlags;
            public uint dmDisplayFrequency;
            public uint dmICMMethod;
            public uint dmICMIntent;
            public uint dmMediaType;
            public uint dmDitherType;
            public uint dmReserved1;
            public uint dmReserved2;
            public uint dmPanningWidth;
            public uint dmPanningHeight;
        }
    }
}