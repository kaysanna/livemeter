using System;
using System.Drawing;

/// <summary>
/// The app's layout is designed for a 1440×980 window at 100% scaling. On a screen too small for that
/// at its Windows scaling (a 1080p laptop at 125% or 150%), everything in the app is drawn smaller so
/// the whole window fits instead of running off the screen.
/// </summary>
static class GuiScale
{
    /// <summary>1 when the design fits the screen; smaller when it has to shrink.</summary>
    public static float Fit { get; private set; } = 1f;
    /// <summary>A forced fit for screenshots and tests (--gui-fit 0.7).</summary>
    public static float? Override;

    public static int Dpi(int deviceDpi) => Math.Max(48, (int)Math.Round(deviceDpi * Fit));

    /// <summary>Recomputes the fit for a window of <paramref name="design"/> logical pixels; true when it changed.</summary>
    public static bool Update(int deviceDpi, Rectangle workingArea, Size design)
    {
        float k = deviceDpi / 96f;
        float fit = Override ?? Math.Min(1f, Math.Min(workingArea.Width / (design.Width * k), workingArea.Height / (design.Height * k)));
        fit = Math.Clamp(fit, 0.5f, 1f);
        if (Math.Abs(fit - Fit) < 0.001f) return false;
        Fit = fit;
        return true;
    }
}
