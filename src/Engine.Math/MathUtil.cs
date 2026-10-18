namespace OpenEngine.Math;

/// <summary>
/// Small scalar helpers shared by every subsystem. Vectors and matrices arrive with the
/// renderer; for M0 only the primitives that the loop needs are here.
/// </summary>
public static class MathUtil
{
    /// <summary>Clamps <paramref name="value"/> into the inclusive range.</summary>
    public static float Clamp(float value, float min, float max) =>
        value < min ? min : value > max ? max : value;

    /// <summary>Clamps <paramref name="value"/> into the inclusive range.</summary>
    public static double Clamp(double value, double min, double max) =>
        value < min ? min : value > max ? max : value;

    /// <summary>Clamps <paramref name="value"/> into [0, 1].</summary>
    public static float Clamp01(float value) => Clamp(value, 0f, 1f);

    /// <summary>Linear interpolation with the factor clamped to [0, 1].</summary>
    public static float Lerp(float from, float to, float factor) => from + ((to - from) * Clamp01(factor));

    /// <summary>True when the two values differ by no more than <paramref name="epsilon"/>.</summary>
    public static bool Approximately(float a, float b, float epsilon = 1e-5f) =>
        System.MathF.Abs(a - b) <= epsilon;
}
