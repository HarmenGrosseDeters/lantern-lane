namespace LanternLane.Vigil.Core.Villa;

/// <summary>
/// The storm over the villa, one for every place under the same night: when lightning strikes, how bright it is and when its thunder
/// is heard. A function of the night's clock only, so two places that read the same clock see the same bolt. It is for the eye and the
/// ear: nothing here changes what the light rules count. The beat and the shape of a near bolt are those of the conservatory's storm.
/// </summary>
public static class Storm
{
    /// <summary>Seconds from one bolt to the next, near or far.</summary>
    public const double Period = 7.6;
    /// <summary>Seconds into the night when the first bolt strikes.</summary>
    public const double First = 2.8;
    /// <summary>Every so many bolts one is near; the others are a far flicker behind the roofs.</summary>
    public const int NearEvery = 3;
    public const double NearThunder = 0.42, FarThunder = 2.6;
    /// <summary>How bright a far bolt is beside a near one.</summary>
    public const double Far = 0.28;
    /// <summary>The most a flash reaches for players who asked for weaker ones.</summary>
    public const double Soft = 0.22;

    private const double Lasts = 0.65, SoftLasts = 1.4;

    /// <summary>
    /// How bright the sky is from lightning, 0 to 1. With <paramref name="soft"/> a bolt is one slow swell without flicker.
    /// </summary>
    public static double Flash(double time, bool soft = false)
    {
        if (!double.IsFinite(time) || time < First) return 0;
        long bolt = (long)((time - First) / Period);
        double local = time - First - bolt * Period, share = Near(bolt) ? 1 : Far;
        if (soft)
        {
            if (local >= SoftLasts) return 0;
            double swell = Math.Sin(Math.PI * local / SoftLasts);
            return Soft * share * swell * swell;
        }
        return share * Shape(local);
    }

    /// <summary>The thunder that starts between the two times, if one does: whether its bolt was near.</summary>
    public static bool? Thunder(double before, double now)
    {
        if (!double.IsFinite(before) || !double.IsFinite(now) || now <= before) return null;
        // only the bolts whose thunder can fall into the step
        long last = (long)Math.Floor((now - First - NearThunder) / Period);
        for (long bolt = last; bolt >= 0 && bolt >= last - 1; bolt--)
        {
            double at = First + bolt * Period + (Near(bolt) ? NearThunder : FarThunder);
            if (at > before && at <= now) return Near(bolt);
        }
        return null;
    }

    public static bool Near(long bolt) => bolt % NearEvery == 0;

    /// <summary>Two peaks and a tail.</summary>
    private static double Shape(double t) =>
        t > Lasts ? 0
        : t < 0.05 ? t / 0.05
        : t < 0.14 ? 1.0 - 0.72 * (t - 0.05) / 0.09
        : t < 0.21 ? 0.28 + 0.62 * (t - 0.14) / 0.07
        : t < 0.30 ? 0.90
        : 0.90 * Math.Exp(-(t - 0.30) * 9.5);
}
