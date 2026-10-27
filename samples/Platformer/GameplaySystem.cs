using System.Numerics;
using OpenEngine.Contracts.Physics;
using OpenEngine.Core.ECS;
using OpenEngine.Core.Particles;
using OpenEngine.Core.Systems;

namespace Platformer;

/// <summary>What gameplay detection produced for one logic step; the scripted rules consume it.</summary>
internal sealed class RuleEvents
{
    /// <summary>Sensors touched this step, in contact order; coins and checkpoints are consumed already.</summary>
    public List<(Entity Sensor, SensorKind Kind)> Touches { get; } = [];

    /// <summary>The player fell off the map this step.</summary>
    public bool Fell { get; set; }

    public void Reset()
    {
        Touches.Clear();
        Fell = false;
    }
}

/// <summary>
/// Gameplay detection on top of physics: drives the kinematic platforms, reads the contacts the
/// last step produced (sensors fire on the tick after the touch, which keeps the outcome
/// deterministic) and watches for falling off the map. The rules — what a touch means — live in
/// the Lua script behind <see cref="ScriptedRules"/>; this system only prepares the events.
/// </summary>
internal sealed class GameplaySystem : ISystem
{
    private readonly IPhysicsWorld _physics;
    private readonly Dictionary<BodyHandle, Entity> _sensors;
    private readonly Entity _player;
    private readonly float _killY;
    private readonly ParticleSystem _particles;
    private readonly RuleEvents _rules;

    public GameplaySystem(
        IPhysicsWorld physics,
        Dictionary<BodyHandle, Entity> sensors,
        Entity player,
        float killY,
        ParticleSystem particles,
        RuleEvents rules)
    {
        _physics = physics;
        _sensors = sensors;
        _player = player;
        _killY = killY;
        _particles = particles;
        _rules = rules;
    }

    public string Name => "gameplay";

    public void Update(in FrameContext context)
    {
        MovePlatforms(context);
        _rules.Reset();
        CollectTouches(context);
        CheckFall(context);
        _particles.Update(context.Delta);
    }

    private void MovePlatforms(in FrameContext context)
    {
        foreach (var chunk in context.World.Query<Mover>().Chunks())
        {
            var movers = chunk.Get<Mover>();
            for (var i = 0; i < chunk.Count; i++)
            {
                var mover = movers[i];
                var state = _physics.GetState(mover.Body);
                var vx = mover.Amplitude * mover.Rate * System.MathF.Cos((mover.Rate * (float)context.Elapsed) + mover.Phase);
                _physics.SetState(
                    mover.Body,
                    new BodyState(state.Position, 0f, new Vector2(vx, 0f), 0f, state.PreviousPosition, 0f));
            }
        }
    }

    private void CollectTouches(in FrameContext context)
    {
        var contacts = _physics.Contacts;
        for (var i = 0; i < contacts.Length; i++)
        {
            var contact = contacts[i];
            if (!contact.IsBegin)
            {
                continue;
            }

            if (!_sensors.TryGetValue(contact.BodyA, out var entity)
                && !_sensors.TryGetValue(contact.BodyB, out entity))
            {
                continue;
            }

            if (!context.World.IsAlive(entity))
            {
                continue;
            }

            var sensor = context.World.Get<Sensor>(entity);
            if (sensor.Consumed)
            {
                continue;
            }

            // Consuming here keeps the outcome deterministic even while the rules are being
            // reloaded: a touched coin is spent exactly once no matter what the script does.
            if (sensor.Kind is SensorKind.Coin or SensorKind.Checkpoint)
            {
                sensor.Consumed = true;
                context.World.Set(entity, sensor);
            }

            _rules.Touches.Add((entity, sensor.Kind));
        }
    }

    private void CheckFall(in FrameContext context)
    {
        var player = context.World.Get<PlayerBody>(_player);
        if (_physics.GetState(player.Body).Position.Y > _killY)
        {
            _rules.Fell = true;
        }
    }
}
