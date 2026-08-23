using System.Runtime.InteropServices;

namespace Aspectra.Services
{
    public enum GpuVendor { Unknown, Nvidia, Amd, Intel }

    /// <summary>Detects the primary GPU vendor from the display adapter name (feature 2).</summary>
    public static class GpuService
    {
        public static (GpuVendor Vendor, string Name) Detect()
        {
            var d = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            if (!EnumDisplayDevices(null, 0, ref d, 0))
                return (GpuVendor.Unknown, "Unknown GPU");

            string name = d.DeviceString ?? "Unknown GPU";
            string u = name.ToUpperInvariant();

            GpuVendor vendor =
                u.Contains("NVIDIA") ? GpuVendor.Nvidia :
                (u.Contains("AMD") || u.Contains("RADEON") || u.Contains("ADVANCED MICRO")) ? GpuVendor.Amd :
                u.Contains("INTEL") ? GpuVendor.Intel :
                GpuVendor.Unknown;

            return (vendor, name);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]  public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplayDevices(
            string? lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);
    }
}