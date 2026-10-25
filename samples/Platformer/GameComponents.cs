using System.Numerics;
using OpenEngine.Contracts.Physics;
using OpenEngine.Core.ECS;

namespace Platformer;

/// <summary>Collision layers: a pair interacts when both bodies' masks match the other's category.</summary>
internal static class Layers
{
    public const uint Solid = 1u << 0;
    public const uint Player = 1u << 1;
    public const uint Platform = 1u << 2;
    public const uint Pickup = 1u << 3;
    public const uint Hazard = 1u << 4;
    public const uint Trigger = 1u << 5;
}

/// <summary>What a sensor entity does on first touch.</summary>
internal enum SensorKind : byte
{
    Coin,
    Hazard,
    Finish,
    Checkpoint,
}

/// <summary>Where the run stands: playing, dead (restart screen) or finished (victory screen).</summary>
internal enum GamePhase : byte
{
    Playing,
    Died,
    Won,
}

/// <summary>Links an entity to its rigid body; physics owns the pose, the controller owns the intent.</summary>
internal struct PlayerBody
{
    public BodyHandle Body;
    public Vector2 HalfExtents;
}

/// <summary>Run progress: score, health, respawn point, screen state and a pending save.</summary>
internal struct GameState
{
    public int Score;
    public int Health;
    public Vector2 Checkpoint;
    public GamePhase Phase;
    public bool SaveRequested;
}

/// <summary>A touch-triggered pickup, danger, goal or checkpoint. Consumed coins are destroyed.</summary>
/// <remarks>
/// The kind, tile and half extents live here so a body can be recreated from the component alone:
/// a save keeps component data, not bodies, so after a load every sensor gets a fresh body.
/// </remarks>
internal struct Sensor
{
    public BodyHandle Body;
    public SensorKind Kind;
    public int Tile;
    public Vector2 Center;
    public Vector2 HalfExtents;
    public bool Consumed;
}

/// <summary>A kinematic platform oscillating horizontally around its origin.</summary>
internal struct Mover
{
    public BodyHandle Body;
    public Vector2 Origin;
    public float Amplitude;
    public float Rate;
    public float Phase;
    public int Tile;
}
