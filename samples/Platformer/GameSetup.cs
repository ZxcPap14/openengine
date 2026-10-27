using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Contracts.Input;
using OpenEngine.Contracts.Physics;
using OpenEngine.Core.Assets;
using OpenEngine.Core.Diagnostics;
using OpenEngine.Core.ECS;
using OpenEngine.Core.Input;
using OpenEngine.Core.Particles;
using OpenEngine.Core.Rendering;
using OpenEngine.Core.Scenes;
using OpenEngine.Core.Systems;
using OpenEngine.Physics.Minimal;
using OpenEngine.Runtime.Looping;

namespace Platformer;

/// <summary>
/// One running game: the world, its physics bodies and the systems wired into the loop phases.
/// A fresh run and a restored save go through the same construction: the save is loaded before
/// any entity is created, so the world never holds duplicates, and one binding pass below gives
/// every body-holding component a fresh body in the fresh physics world.
/// </summary>
internal sealed class GameSetup
{
    public const int TileSize = 16;
    public const float PlayerHalfWidth = 6f;
    public const float PlayerHalfHeight = 7f;

    public static readonly Vector2 Spawn = new(4.5f * TileSize, 19.5f * TileSize);
    public static readonly Vector2 PlayerHalfExtents = new(PlayerHalfWidth, PlayerHalfHeight);

    public World World { get; }
    public PhysicsWorld Physics { get; }
    public GameLoop Loop { get; }
    public FrameProfiler Profiler { get; }
    public ParticleSystem Particles { get; }
    public SceneStore Store { get; }
    public string SavePath { get; }
    public SpriteInstance[] Sprites { get; }
    public SpriteEmitSystem Emit { get; }
    public FeedbackSystem Feedback { get; }
    public ScriptedRules Rules { get; }
    public Entity Game { get; }
    public Entity Player { get; }
    public BodyHandle PlayerHandle { get; }

    private GameSetup(
        World world,
        PhysicsWorld physics,
        GameLoop loop,
        FrameProfiler profiler,
        ParticleSystem particles,
        SceneStore store,
        string savePath,
        SpriteInstance[] sprites,
        SpriteEmitSystem emit,
        FeedbackSystem feedback,
        ScriptedRules rules,
        Entity game,
        Entity player,
        BodyHandle playerHandle)
    {
        World = world;
        Physics = physics;
        Loop = loop;
        Profiler = profiler;
        Particles = particles;
        Store = store;
        SavePath = savePath;
        Sprites = sprites;
        Emit = emit;
        Feedback = feedback;
        Rules = rules;
        Game = game;
        Player = player;
        PlayerHandle = playerHandle;
    }

    /// <summary>Builds a game over the map, restoring <paramref name="savePath"/> when it exists.</summary>
    public static GameSetup Create(Tilemap map, InputActions actions, ActionBuffer buffer, Sfx? sfx, string savePath, string rulesPath)
    {
        // Explicit ids keep the scene format stable across builds; Sensor and Mover used to fall
        // onto auto-assigned ids that move when registration order changes.
        ComponentRegistry.Register<PlayerBody>(0);
        ComponentRegistry.Register<GameState>(1);
        ComponentRegistry.Register<Sensor>(2);
        ComponentRegistry.Register<Mover>(3);

        var world = new World();
        // The profiler measures the simulation frame: phases, systems, module budget, allocations.
        var profiler = new FrameProfiler { Enabled = true };
        profiler.SetModuleBudget("platformer", 4.0);
        var loop = new GameLoop(world, 1d / 60d, profiler: profiler);
        var physics = new PhysicsWorld();
        TileBodies.Build(map, physics, Layers.Solid);

        var store = new SceneStore();
        var loaded = false;
        if (File.Exists(savePath))
        {
            // Validate on a throwaway world first: a save from an incompatible build must neither
            // crash the game at startup nor leave half-loaded entities behind.
            try
            {
                var bytes = File.ReadAllBytes(savePath);
                using (var probeStream = new MemoryStream(bytes))
                {
                    var probeWorld = new World();
                    SceneReader.Read(probeStream, probeWorld);
                }

                using (var stream = new MemoryStream(bytes))
                {
                    store.Load(stream, world);
                }

                loaded = true;
            }
            catch (Exception error)
            {
                Console.WriteLine($"save load failed ({error.GetType().Name}: {error.Message}); starting fresh");
            }
        }

        Entity game;
        Entity player;
        Entity mover;
        var sensorEntities = new List<Entity>();

        if (loaded)
        {
            game = SingleWith<GameState>(world);
            player = SingleWith<PlayerBody>(world);
            mover = SingleWith<Mover>(world);
            foreach (var chunk in world.Query<Sensor>().Chunks())
            {
                for (var i = 0; i < chunk.Count; i++)
                {
                    sensorEntities.Add(chunk.Entities[i]);
                }
            }

            Console.WriteLine($"save loaded: score {world.Get<GameState>(game).Score}, {sensorEntities.Count} sensors left");
        }
        else
        {
            player = world.Create();
            world.Add(player, new PlayerBody { Body = BodyHandle.Invalid, HalfExtents = PlayerHalfExtents });

            game = world.Create();
            world.Add(game, new GameState { Score = 0, Health = 3, Checkpoint = Spawn, Phase = GamePhase.Playing });

            // Sensors: coins to collect, spikes to avoid, the finish line and two checkpoints.
            foreach (var (x, y) in new[] { (10, 15), (13, 15), (20, 12), (34, 14), (44, 11), (56, 15), (18, 19), (31, 19), (42, 19) })
            {
                sensorEntities.Add(CreateSensor(world, new Vector2((x + 0.5f) * TileSize, (y + 0.5f) * TileSize), SensorKind.Coin, 5, new Vector2(5f, 5f)));
            }

            foreach (var (x, y) in new[] { (24, 19), (36, 19), (47, 19) })
            {
                sensorEntities.Add(CreateSensor(world, new Vector2((x + 0.5f) * TileSize, (y + 0.5f) * TileSize), SensorKind.Hazard, 4, new Vector2(7f, 5f)));
            }

            sensorEntities.Add(CreateSensor(world, new Vector2(59.5f * TileSize, 19.5f * TileSize), SensorKind.Finish, 6, new Vector2(8f, 15f)));
            sensorEntities.Add(CreateSensor(world, new Vector2(30.5f * TileSize, 19.5f * TileSize), SensorKind.Checkpoint, 7, new Vector2(8f, 15f)));
            sensorEntities.Add(CreateSensor(world, new Vector2(45.5f * TileSize, 19.5f * TileSize), SensorKind.Checkpoint, 7, new Vector2(8f, 15f)));

            // A kinematic platform oscillating over the second pit: a timing challenge, one body.
            mover = world.Create();
            world.Add(mover, new Mover
            {
                Body = BodyHandle.Invalid,
                Origin = new Vector2(51.5f * TileSize, 19f * TileSize),
                Amplitude = 26f,
                Rate = 1.2f,
                Phase = 0f,
                Tile = 3,
            });
        }

        // Binding: one pass over everything that holds a body handle, fresh game or loaded save alike.
        var sensors = new Dictionary<BodyHandle, Entity>();
        foreach (var entity in sensorEntities)
        {
            var component = world.Get<Sensor>(entity);
            var category = component.Kind switch
            {
                SensorKind.Coin => Layers.Pickup,
                SensorKind.Hazard => Layers.Hazard,
                _ => Layers.Trigger,
            };
            var sensorBody = physics.CreateBody(new BodyDesc
            {
                Type = BodyType.Static,
                Shape = ShapeDesc.Box(component.HalfExtents),
                Position = component.Center,
                IsSensor = true,
                Category = category,
                CollisionMask = Layers.Player,
            });
            component.Body = sensorBody;
            world.Set(entity, component);
            sensors.Add(sensorBody, entity);
        }

        var playerComponent = world.Get<PlayerBody>(player);
        var start = world.Get<GameState>(game).Checkpoint;
        var playerHandle = physics.CreateBody(new BodyDesc
        {
            Type = BodyType.Dynamic,
            Shape = ShapeDesc.Box(playerComponent.HalfExtents),
            Position = start,
            Friction = 0f,
            Category = Layers.Player,
            CollisionMask = Layers.Solid | Layers.Platform | Layers.Pickup | Layers.Hazard | Layers.Trigger,
        });
        playerComponent.Body = playerHandle;
        world.Set(player, playerComponent);

        var moverComponent = world.Get<Mover>(mover);
        var moverBody = physics.CreateBody(new BodyDesc
        {
            Type = BodyType.Kinematic,
            Shape = ShapeDesc.Box(new Vector2(24f, 8f)),
            Position = moverComponent.Origin,
            Category = Layers.Platform,
            CollisionMask = Layers.Solid | Layers.Player,
        });
        moverComponent.Body = moverBody;
        world.Set(mover, moverComponent);

        // The fixed-step loop is the M2 integration seam: the controller and gameplay detection
        // run in the logic phase, physics in the physics phase, sprite emission and the event
        // feedback in the update phase. The rules live in rules.lua behind ScriptedRules: the
        // detection system prepares touches and falling, the script decides the effects.
        var particles = new ParticleSystem(512);
        var events = new GameEventChannels();
        var feedback = new FeedbackSystem(events, sfx);
        var sprites = new SpriteInstance[4096];
        var rules = new RuleEvents();
        // Scoped() attributes every system to the "platformer" module; a real module's system
        // would implement IModuleScoped itself.
        loop.Logic.Add(Scoped(new PlayerControllerSystem(physics, actions, buffer, Layers.Solid | Layers.Platform, particles, events)));
        loop.Logic.Add(
            Scoped(new GameplaySystem(physics, sensors, player, (map.Height + 2) * TileSize, particles, rules)),
            ["player.controller"]);
        var scripted = new ScriptedRules(world, physics, game, player, particles, events, loop.Commands, rules, rulesPath);
        loop.Logic.Add(scripted.Host, ["gameplay"]);
        loop.Physics.Add(Scoped(new PhysicsStepSystem(physics)));
        var emit = new SpriteEmitSystem(physics, map, sprites, particles);
        loop.Update.Add(Scoped(emit));
        loop.Update.Add(Scoped(feedback), ["sprites.emit"]);

        return new GameSetup(world, physics, loop, profiler, particles, store, savePath, sprites, emit, feedback, scripted, game, player, playerHandle);
    }

    /// <summary>Attributes a system to the game's module so the profiler sums it onto one line.</summary>
    private static GameSetup.ScopedSystem Scoped(ISystem system) => new(system, "platformer");

    private sealed class ScopedSystem(ISystem inner, string moduleId) : ISystem, IModuleScoped
    {
        public string Name => inner.Name;

        public string ModuleId { get; } = moduleId;

        public void Update(in FrameContext context) => inner.Update(context);
    }

    /// <summary>The level: ground with two pits to cross, floating platforms, side walls. Tile ids
    /// match the atlas: 0 dirt, 1 grass, 3 brick platform; coins, spikes and the finish are
    /// entities, not tiles.</summary>
    public static Tilemap BuildMap(TextureHandle atlas)
    {
        var map = new Tilemap(64, 24, TileSize, TileSize, 8, 8, atlas);
        map.Fill(Tilemap.Empty);

        for (var y = 0; y < map.Height; y++)
        {
            map[0, y] = 0;
            map[1, y] = 0;
            map[62, y] = 0;
            map[63, y] = 0;
        }

        for (var x = 0; x < map.Width; x++)
        {
            map[x, 20] = 1;
            for (var y = 21; y < map.Height; y++)
            {
                map[x, y] = 0;
            }
        }

        foreach (var (from, to) in new[] { (26, 29), (50, 52) })
        {
            for (var x = from; x <= to; x++)
            {
                for (var y = 20; y < map.Height; y++)
                {
                    map[x, y] = Tilemap.Empty;
                }
            }
        }

        foreach (var (from, to, row) in new[] { (8, 14, 16), (18, 22, 13), (32, 38, 15), (42, 46, 12), (54, 58, 16) })
        {
            for (var x = from; x <= to; x++)
            {
                map[x, row] = 3;
            }
        }

        return map;
    }

    private static Entity CreateSensor(World world, Vector2 center, SensorKind kind, int tile, Vector2 halfExtents)
    {
        var entity = world.Create();
        world.Add(entity, new Sensor
        {
            Body = BodyHandle.Invalid,
            Kind = kind,
            Tile = tile,
            Center = center,
            HalfExtents = halfExtents,
        });
        return entity;
    }

    private static Entity SingleWith<T>(World world)
        where T : unmanaged
    {
        foreach (var chunk in world.Query<T>().Chunks())
        {
            if (chunk.Count > 0)
            {
                return chunk.Entities[0];
            }
        }

        throw new InvalidOperationException($"No entity with {typeof(T).Name} was found.");
    }
}
