using nkast.Aether.Physics2D.Common;
using nkast.Aether.Physics2D.Dynamics;
using AetherVector2 = nkast.Aether.Physics2D.Common.Vector2;

namespace OpenEngine.Physics;

/// <summary>
/// Conversions between engine vocabulary (<see cref="System.Numerics.Vector2"/>, body types,
/// category bits) and their Aether counterparts. All Aether types cross this file and only this
/// file, so the rest of the adapter speaks engine types.
/// </summary>
/// <remarks>
/// <para>
/// Aether runs in metres: its per-step translation cap and tolerances are Box2D constants tuned
/// for metre-scale bodies, and engine worlds are pixel-scale. The adapter therefore divides
/// lengths and velocities by <see cref="Scale"/> on the way in and multiplies on the way out.
/// A power of two keeps the conversions exact in floating point.
/// </para>
/// </remarks>
internal static class AetherConvert
{
    /// <summary>Engine units (pixels) per Aether unit (metre).</summary>
    public const float Scale = 32f;

    /// <summary>Converts an engine vector with a unit of length.</summary>
    public static AetherVector2 ToAetherLength(System.Numerics.Vector2 value) => new(value.X / Scale, value.Y / Scale);

    /// <summary>Converts an engine scalar length.</summary>
    public static float ToAetherLength(float value) => value / Scale;

    /// <summary>Converts an Aether vector with a unit of length.</summary>
    public static System.Numerics.Vector2 ToEngineLength(AetherVector2 value) => new(value.X * Scale, value.Y * Scale);

    /// <summary>Converts an Aether scalar length.</summary>
    public static float ToEngineLength(float value) => value * Scale;

    /// <summary>Converts a body type; the enums list the same members.</summary>
    public static BodyType ToAether(Contracts.Physics.BodyType type) => type switch
    {
        Contracts.Physics.BodyType.Static => BodyType.Static,
        Contracts.Physics.BodyType.Kinematic => BodyType.Kinematic,
        Contracts.Physics.BodyType.Dynamic => BodyType.Dynamic,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown body type."),
    };

    /// <summary>
    /// Converts category bits to Aether's flags enum. Bits beyond <c>Cat31</c> have no Aether
    /// counterpart and are dropped; the engine uses far fewer layers.
    /// </summary>
    public static Category ToCategory(uint bits) => (Category)unchecked((int)bits);
}
