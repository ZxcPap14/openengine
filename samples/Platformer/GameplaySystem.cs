using System.Numerics;
using OpenEngine.Contracts.Physics;
using OpenEngine.Core.ECS;
using OpenEngine.Core.Particles;
using OpenEngine.Core.Systems;

namespace Platformer;

/// <summary>
/// Gameplay rules on top of physics: drives the kinematic platforms, reads the contacts the last
/// step produced (sensors fire on the tick after the touch, which keeps the outcome deterministic)
/// and applies damage with a respawn at the checkpoint. Falling off the map has no sensor: the
/// system checks the position directly. Outcomes are published as typed events; feedback (sound,
/// the saved indicator) lives in <see cref="FeedbackSystem"/>.
/// </summary>
internal sealed class GameplaySystem : ISystem
{
    private readonly IPhysicsWorld _physics;
    private readonly Entity _game;
    private readonly Entity _player;
    private readonly Dictionary<BodyHandle, Entity> _sensors;
    private readonly float _killY;
    private readonly ParticleSystem _particles;
    private readonly GameEventChannels _events;

    public GameplaySystem(
        IPhysicsWorld physics,
        Entity game,
        Entity player,
        Dictionary<BodyHandle, Entity> sensors,
        float killY,
        ParticleSystem particles,
        GameEventChannels events)
    {
        _physics = physics;
        _game = game;
        _player = player;
        _sensors = sensors;
        _killY = killY;
        _particles = particles;
        _events = events;
    }

    public string Name => "gameplay";

    public void Update(in FrameContext context)
    {
        MovePlatforms(context);
        ApplyContacts(context);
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

    private void ApplyContacts(in FrameContext context)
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

            switch (sensor.Kind)
            {
                case SensorKind.Coin:
                    sensor.Consumed = true;
                    context.World.Set(entity, sensor);
                    context.World.Get<GameState>(_game).Score++;
                    _events.Coins.Publish(new CoinCollected(context.World.Get<GameState>(_game).Score));
                    _particles.Emit(
                        _physics.GetState(sensor.Body).Position,
                        new ParticleSpawn(
                            Count: 14,
                            Angle: -System.MathF.PI / 2f,
                            Spread: System.MathF.PI,
                            Speed: 90f,
                            SpeedJitter: 0.6f,
                            Life: 0.4f,
                            LifeJitter: 0.5f,
                            Size: 3f,
                            Gravity: new Vector2(0f, 500f),
                            Color: new Vector4(1f, 0.85f, 0.35f, 1f)));
                    _physics.DestroyBody(sensor.Body);
                    context.Commands.Destroy(entity);
                    break;

                case SensorKind.Hazard:
                    Damage(context);
                    break;

                case SensorKind.Checkpoint:
                    ref var state = ref context.World.Get<GameState>(_game);
                    state.Checkpoint = _physics.GetState(sensor.Body).Position;
                    state.SaveRequested = true;
                    sensor.Consumed = true;
                    context.World.Set(entity, sensor);
                    _events.Checkpoints.Publish(new CheckpointReached());
                    break;

                case SensorKind.Finish:
                    var finalScore = context.World.Get<GameState>(_game).Score;
                    context.World.Get<GameState>(_game).Phase = GamePhase.Won;
                    _events.Won.Publish(new GameWon(finalScore));
                    break;
            }
        }
    }

    private void CheckFall(in FrameContext context)
    {
        var player = context.World.Get<PlayerBody>(_player);
        if (_physics.GetState(player.Body).Position.Y > _killY)
        {
            Damage(context);
        }
    }

    private void Damage(in FrameContext context)
    {
        ref var game = ref context.World.Get<GameState>(_game);
        if (game.Phase != GamePhase.Playing)
        {
            return;
        }

        game.Health--;
        _events.Damage.Publish(new PlayerDamaged(game.Health));
        var player = context.World.Get<PlayerBody>(_player);
        var checkpoint = game.Checkpoint;
        _physics.SetState(player.Body, new BodyState(checkpoint, 0f, Vector2.Zero, 0f, checkpoint, 0f));
        if (game.Health <= 0)
        {
            game.Phase = GamePhase.Died;
        }
    }
}
