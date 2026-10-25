using System.Numerics;
using OpenEngine.Contracts.Physics;
using OpenEngine.Core.Input;
using OpenEngine.Core.Particles;
using OpenEngine.Core.Systems;

namespace Platformer;

/// <summary>
/// Writes the player's intent into the body before the physics step: horizontal velocity from the
/// move axis, jumping through the action buffer with coyote time, variable jump height on release.
/// </summary>
/// <remarks>
/// Runs once per fixed step in the logic phase. The ground check is a downward ray from the body
/// centre with a small skin, so standing still on a floor reports grounded. Writing the state every
/// step is fine for interpolation: the world resets the previous pose to the written one, and the
/// next step sets it to the same pose before integrating.
/// </remarks>
internal sealed class PlayerControllerSystem : ISystem
{
    private const float Speed = 180f;
    private const float JumpVelocity = 396f;
    private const float JumpCutFactor = 0.45f;
    private const float CoyoteTime = 0.1f;
    private const float JumpBufferWindow = 0.12f;
    private const float GroundSkin = 3f;

    private readonly IPhysicsWorld _world;
    private readonly InputActions _actions;
    private readonly ActionBuffer _buffer;
    private readonly uint _groundMask;
    private readonly ParticleSystem _particles;
    private readonly GameEventChannels _events;
    private float _coyote;
    private bool _wasGrounded;

    public PlayerControllerSystem(
        IPhysicsWorld world,
        InputActions actions,
        ActionBuffer buffer,
        uint groundMask,
        ParticleSystem particles,
        GameEventChannels events)
    {
        _world = world;
        _actions = actions;
        _buffer = buffer;
        _groundMask = groundMask;
        _particles = particles;
        _events = events;
    }

    public string Name => "player.controller";

    public void Update(in FrameContext context)
    {
        _buffer.Update(context.Elapsed);

        foreach (var chunk in context.World.Query<PlayerBody>().Chunks())
        {
            var bodies = chunk.Get<PlayerBody>();
            for (var i = 0; i < chunk.Count; i++)
            {
                var body = bodies[i].Body;
                var state = _world.GetState(body);
                var grounded = _world.Raycast(
                    state.Position,
                    new Vector2(0f, 1f),
                    bodies[i].HalfExtents.Y + GroundSkin,
                    out _,
                    _groundMask);

                _coyote = grounded ? CoyoteTime : System.Math.Max(0f, _coyote - context.Delta);

                if (grounded && !_wasGrounded && state.Velocity.Y > 150f)
                {
                    _particles.Emit(
                        state.Position + new Vector2(0f, bodies[i].HalfExtents.Y),
                        new ParticleSpawn(
                            Count: 8,
                            Angle: -System.MathF.PI / 2f,
                            Spread: 0.9f,
                            Speed: 40f,
                            SpeedJitter: 0.5f,
                            Life: 0.3f,
                            LifeJitter: 0.4f,
                            Size: 3f,
                            Gravity: Vector2.Zero,
                            Color: new Vector4(0.75f, 0.7f, 0.6f, 0.8f)));
                }

                _wasGrounded = grounded;
                var velocity = state.Velocity;
                velocity.X = _actions.Value("Move") * Speed;
                if (grounded && velocity.Y > 0f)
                {
                    velocity.Y = 0f;
                }

                if (_buffer.TryConsume("Jump", context.Elapsed, JumpBufferWindow) && _coyote > 0f)
                {
                    velocity.Y = -JumpVelocity;
                    _coyote = 0f;
                    _events.Jumped.Publish(new Jumped());
                }
                else if (_actions.WasReleased("Jump") && velocity.Y < 0f)
                {
                    velocity.Y *= JumpCutFactor;
                }

                // BodyState is immutable with a full constructor: no with-expression, pass the
                // values positionally. SetState only uses pose and velocity.
                _world.SetState(
                    body,
                    new BodyState(state.Position, state.Rotation, velocity, state.AngularVelocity, state.PreviousPosition, state.PreviousRotation));
            }
        }
    }
}
