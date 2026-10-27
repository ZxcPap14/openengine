using OpenEngine.Contracts.Physics;
using OpenEngine.Core.ECS;
using OpenEngine.Core.Particles;
using OpenEngine.Scripting.Lua;

namespace Platformer;

/// <summary>
/// The gameplay rules as a Lua script. The C# side detects touches and falling
/// (<see cref="GameplaySystem"/>), the <c>rules.lua</c> handlers decide the effects through the
/// api closures below — the same effects the native rules used: score and typed events for the
/// feedback subscriber, command-buffer destroys, checkpoint state. Editing the file reloads the
/// chunk between frames and the new rules run from the next step, no restart.
/// </summary>
internal sealed class ScriptedRules
{
    private readonly World _world;
    private readonly IPhysicsWorld _physics;
    private readonly Entity _game;
    private readonly Entity _player;
    private readonly ParticleSystem _particles;
    private readonly GameEventChannels _events;
    private readonly CommandBuffer _commands;
    private readonly RuleEvents _touches;

    public ScriptedRules(
        World world,
        IPhysicsWorld physics,
        Entity game,
        Entity player,
        ParticleSystem particles,
        GameEventChannels events,
        CommandBuffer commands,
        RuleEvents touches,
        string rulesPath)
    {
        _world = world;
        _physics = physics;
        _game = game;
        _player = player;
        _particles = particles;
        _events = events;
        _commands = commands;
        _touches = touches;
        RulesPath = rulesPath;

        Sandbox = new LuaSandbox();
        Host = new ScriptHost(Sandbox);
        Host.LoadWatched(rulesPath);
        Host.RegisterHandler("on_rules");
        Host.DefineSnapshot("rules", FillRules);
        ExposeApi();
    }

    /// <summary>The sandbox behind the rules; kept for diagnostics and the reload counter.</summary>
    public LuaSandbox Sandbox { get; }

    /// <summary>The scripted-rules system: add it to the logic phase after gameplay.</summary>
    public ScriptHost Host { get; }

    /// <summary>Where rules.lua lives on disk; the smoke edits this file to prove the reload.</summary>
    public string RulesPath { get; }

    private void ExposeApi()
    {
        Host.ExposeApi("add_score", new Action<double>(AddScore));
        Host.ExposeApi("remove_sensor", new Action<ScriptEntity>(RemoveSensor));
        Host.ExposeApi("coin_fx", new Action<ScriptEntity>(CoinFx));
        Host.ExposeApi("hurt", new Action(Hurt));
        Host.ExposeApi("checkpoint", new Action<ScriptEntity>(Checkpoint));
        Host.ExposeApi("finish", new Action(Finish));
    }

    private void FillRules(SnapshotContext context)
    {
        var state = _world.Get<GameState>(_game);
        context.PutNumber("score", state.Score);
        context.PutNumber("health", state.Health);
        context.PutNumber("phase", (double)(byte)state.Phase);
        context.PutNumber("fell", _touches.Fell ? 1 : 0);
        context.PutNumber("events", _touches.Touches.Count);
        for (var i = 0; i < _touches.Touches.Count; i++)
        {
            context.PutNumber($"k{i + 1}", (double)(byte)_touches.Touches[i].Kind);
            context.PutEntity($"e{i + 1}", _touches.Touches[i].Sensor);
        }
    }

    private void AddScore(double value)
    {
        ref var state = ref _world.Get<GameState>(_game);
        state.Score += (int)value;
        _events.Coins.Publish(new CoinCollected(state.Score));
    }

    private void RemoveSensor(ScriptEntity handle)
    {
        var entity = Host.Resolve(handle);
        var sensor = _world.Get<Sensor>(entity);
        _physics.DestroyBody(sensor.Body);
        _commands.Destroy(entity);
    }

    private void CoinFx(ScriptEntity handle)
    {
        var entity = Host.Resolve(handle);
        var center = _world.Get<Sensor>(entity).Center;
        _particles.Emit(
            center,
            new ParticleSpawn(
                Count: 14,
                Angle: -System.MathF.PI / 2f,
                Spread: System.MathF.PI,
                Speed: 90f,
                SpeedJitter: 0.6f,
                Life: 0.4f,
                LifeJitter: 0.5f,
                Size: 3f,
                Gravity: new System.Numerics.Vector2(0f, 500f),
                Color: new System.Numerics.Vector4(1f, 0.85f, 0.35f, 1f)));
    }

    private void Hurt()
    {
        ref var game = ref _world.Get<GameState>(_game);
        if (game.Phase != GamePhase.Playing)
        {
            return;
        }

        game.Health--;
        _events.Damage.Publish(new PlayerDamaged(game.Health));
        var player = _world.Get<PlayerBody>(_player);
        var checkpoint = game.Checkpoint;
        _physics.SetState(player.Body, new BodyState(checkpoint, 0f, System.Numerics.Vector2.Zero, 0f, checkpoint, 0f));
        if (game.Health <= 0)
        {
            game.Phase = GamePhase.Died;
        }
    }

    private void Checkpoint(ScriptEntity handle)
    {
        var entity = Host.Resolve(handle);
        var position = _physics.GetState(_world.Get<Sensor>(entity).Body).Position;
        ref var state = ref _world.Get<GameState>(_game);
        state.Checkpoint = position;
        state.SaveRequested = true;
        _events.Checkpoints.Publish(new CheckpointReached());
    }

    private void Finish()
    {
        ref var state = ref _world.Get<GameState>(_game);
        state.Phase = GamePhase.Won;
        _events.Won.Publish(new GameWon(state.Score));
    }
}
