using System.Numerics;

namespace OpenEngine.Core.Particles;

/// <summary>
/// Description of one burst: how many particles to spawn around a point and how they move.
/// </summary>
/// <remarks>
/// Plain data like the input actions: a burst is a value the game can build per frame without
/// allocation, and the system owns all particle storage. Directions are radians, <c>0</c> points
/// right and angles grow clockwise, matching the sprite space.
/// </remarks>
/// <param name="Count">Particles to spawn; extras past the pool capacity are dropped.</param>
/// <param name="Angle">Base direction in radians; 0 points right, PI/2 points down.</param>
/// <param name="Spread">Half-width of the random cone around the base direction, in radians.</param>
/// <param name="Speed">Base speed in units per second.</param>
/// <param name="SpeedJitter">Per-particle speed varies by <c>±Speed * SpeedJitter</c>.</param>
/// <param name="Life">Base lifetime in seconds.</param>
/// <param name="LifeJitter">Per-particle life varies by <c>±Life * LifeJitter</c>.</param>
/// <param name="Size">Quad edge length in world units.</param>
/// <param name="Gravity">Acceleration applied to every particle of the burst, units per second².</param>
/// <param name="Color">Tint; the alpha fades to zero over the particle's life.</param>
public readonly record struct ParticleSpawn(
    int Count,
    float Angle,
    float Spread,
    float Speed,
    float SpeedJitter,
    float Life,
    float LifeJitter,
    float Size,
    Vector2 Gravity,
    Vector4 Color);
