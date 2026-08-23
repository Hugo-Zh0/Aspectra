using System;

namespace Aspectra.Services
{
    public enum Compatibility
    {
        DirectlySupported,     // driver already accepts it - apply now
        NotCurrentlySupported, // driver rejects it now, but it's within a plausible envelope
        ExceedsPanelLimits,    // asks more bandwidth than the display plausibly handles - refuse
        Invalid                // nonsense input
    }

    public readonly record struct ValidationResult(Compatibility Result, string Message);

    /// <summary>
    /// Decides whether a requested resolution is safe to apply.
    ///
    /// Primary check: ask the driver directly via CDS_TEST (DisplayService.CanApply).
    /// If it says yes, just apply it.
    ///
    /// Secondary check (for modes the driver doesn't currently accept): a rough pixel-clock
    /// estimate compared against what the display already drives at native. This is a
    /// deliberately conservative guard, not a precise timing - the real safety backstop
    /// is still the 15-second auto-revert once a mode is actually applied.
    /// </summary>
    public sealed class ResolutionValidator
    {
        private readonly DisplayService _display;

        public ResolutionValidator(DisplayService display) => _display = display;

        public ValidationResult Validate(int width, int height, int refreshHz)
        {
            if (width < 320 || height < 240 || refreshHz < 20 ||
                width > 15360 || height > 8640 || refreshHz > 500)
            {
                return new(Compatibility.Invalid,
                    "That width, height or refresh rate is outside a sensible range.");
            }

            double est = EstimatePixelClockMHz(width, height, refreshHz);

            // 1) Does the driver already accept this mode (natively or via scaling)?
            if (_display.CanApply(width, height, refreshHz))
            {
                return new(Compatibility.DirectlySupported,
                    $"{width}×{height} @ {refreshHz}Hz is accepted by your driver - applying now.");
            }

            // 2) Bandwidth sanity: compare against what the panel already drives at native.
            var native = _display.Native;
            double nativeClock = EstimatePixelClockMHz(native.Width, native.Height,
                native.RefreshHz > 0 ? native.RefreshHz : 60);
            double ceiling = nativeClock * 1.10; // small headroom

            if (nativeClock > 0 && est > ceiling)
            {
                return new(Compatibility.ExceedsPanelLimits,
                    $"it needs roughly {est:F0}MHz of pixel bandwidth, but your display normally tops out near {nativeClock:F0}MHz. Too likely to produce no signal, so it won't be applied.");
            }

            // 3) Driver rejects it now, but it's within a plausible bandwidth envelope.
            return new(Compatibility.NotCurrentlySupported,
                $"{width}×{height} @ {refreshHz}Hz isn't accepted by your driver right now (estimated {est:F1}MHz, within range).");
        }

        /// <summary>
        /// Rough CVT reduced-blanking pixel-clock estimate in MHz, snapped to 0.25MHz.
        /// Uses the RB fixed horizontal blanking (160px) and an approximate vertical
        /// blanking of ~46 lines. Good enough for a conservative bandwidth guard.
        /// </summary>
        private static double EstimatePixelClockMHz(int w, int h, int refresh)
        {
            const int rbHBlank = 160;
            const int rbVBlankApprox = 46;
            double hz = (w + rbHBlank) * (double)(h + rbVBlankApprox) * refresh / 1_000_000.0;
            return Math.Round(hz / 0.25) * 0.25;
        }
    }
}