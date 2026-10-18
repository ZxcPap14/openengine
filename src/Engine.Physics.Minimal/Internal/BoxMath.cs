using System.Numerics;

namespace OpenEngine.Physics.Minimal.Internal;

/// <summary>Overlap between two axis-aligned boxes.</summary>
/// <param name="Normal">Unit normal pointing from the first box to the second.</param>
/// <param name="Penetration">Overlap depth along the normal.</param>
/// <param name="Point">Centre of the overlap rectangle.</param>
internal readonly record struct BoxContact(Vector2 Normal, float Penetration, Vector2 Point);

/// <summary>Minimal 2D box math: overlap, projections and ray casts. No allocation, no exceptions.</summary>
internal static class BoxMath
{
    private const float Epsilon = 1e-6f;

    /// <summary>Computes the contact between two axis-aligned boxes, if they overlap.</summary>
    /// <param name="positionA">Centre of the first box.</param>
    /// <param name="halfA">Half extents of the first box.</param>
    /// <param name="positionB">Centre of the second box.</param>
    /// <param name="halfB">Half extents of the second box.</param>
    /// <param name="contact">Contact when the method returns true.</param>
    /// <returns>True when the boxes overlap.</returns>
    public static bool TryContact(
        Vector2 positionA,
        Vector2 halfA,
        Vector2 positionB,
        Vector2 halfB,
        out BoxContact contact)
    {
        var overlapX = (positionA.X + halfA.X < positionB.X + halfB.X ? positionA.X + halfA.X : positionB.X + halfB.X)
            - (positionA.X - halfA.X > positionB.X - halfB.X ? positionA.X - halfA.X : positionB.X - halfB.X);
        if (overlapX <= 0f)
        {
            contact = default;
            return false;
        }

        var overlapY = (positionA.Y + halfA.Y < positionB.Y + halfB.Y ? positionA.Y + halfA.Y : positionB.Y + halfB.Y)
            - (positionA.Y - halfA.Y > positionB.Y - halfB.Y ? positionA.Y - halfA.Y : positionB.Y - halfB.Y);
        if (overlapY <= 0f)
        {
            contact = default;
            return false;
        }

        Vector2 normal;
        float penetration;
        if (overlapX < overlapY)
        {
            normal = positionB.X >= positionA.X ? Vector2.UnitX : -Vector2.UnitX;
            penetration = overlapX;
        }
        else
        {
            normal = positionB.Y >= positionA.Y ? Vector2.UnitY : -Vector2.UnitY;
            penetration = overlapY;
        }

        var minX = positionA.X - halfA.X > positionB.X - halfB.X ? positionA.X - halfA.X : positionB.X - halfB.X;
        var maxX = positionA.X + halfA.X < positionB.X + halfB.X ? positionA.X + halfA.X : positionB.X + halfB.X;
        var minY = positionA.Y - halfA.Y > positionB.Y - halfB.Y ? positionA.Y - halfA.Y : positionB.Y - halfB.Y;
        var maxY = positionA.Y + halfA.Y < positionB.Y + halfB.Y ? positionA.Y + halfA.Y : positionB.Y + halfB.Y;

        contact = new BoxContact(normal, penetration, new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f));
        return true;
    }

    /// <summary>Casts a ray against one axis-aligned box.</summary>
    /// <param name="origin">Ray origin.</param>
    /// <param name="direction">Normalized ray direction.</param>
    /// <param name="maxDistance">Maximum distance.</param>
    /// <param name="center">Box centre.</param>
    /// <param name="half">Box half extents.</param>
    /// <param name="distance">Entry distance when the method returns true.</param>
    /// <param name="normal">Surface normal at the entry point.</param>
    /// <param name="point">Entry point.</param>
    /// <returns>True when the ray hits the box within <paramref name="maxDistance"/>.</returns>
    public static bool Raycast(
        Vector2 origin,
        Vector2 direction,
        float maxDistance,
        Vector2 center,
        Vector2 half,
        out float distance,
        out Vector2 normal,
        out Vector2 point)
    {
        var near = 0f;
        var far = maxDistance;
        normal = Vector2.Zero;

        if (!ClipAxis(origin.X, direction.X, center.X - half.X, center.X + half.X, ref near, ref far, ref normal, Vector2.UnitX))
        {
            distance = 0f;
            point = default;
            return false;
        }

        if (!ClipAxis(origin.Y, direction.Y, center.Y - half.Y, center.Y + half.Y, ref near, ref far, ref normal, Vector2.UnitY))
        {
            distance = 0f;
            point = default;
            return false;
        }

        distance = near;
        point = origin + (direction * near);
        return true;
    }

    private static bool ClipAxis(
        float origin,
        float direction,
        float min,
        float max,
        ref float near,
        ref float far,
        ref Vector2 normal,
        Vector2 axis)
    {
        if (System.MathF.Abs(direction) < Epsilon)
        {
            return origin >= min && origin <= max;
        }

        var inverse = 1f / direction;
        var entry = (min - origin) * inverse;
        var exit = (max - origin) * inverse;
        var entryNormal = direction > 0f ? -axis : axis;

        if (entry > exit)
        {
            (entry, exit) = (exit, entry);
            entryNormal = -entryNormal;
        }

        if (entry > near)
        {
            near = entry;
            normal = entryNormal;
        }

        if (exit < far)
        {
            far = exit;
        }

        return near <= far;
    }
}
