using OpenEngine.Core.ECS;

namespace OpenEngine.Benchmarks.Cases;

/// <summary>Measures one query-driven update over a world of <c>N</c> entities.</summary>
internal sealed class EcsUpdateBench : BenchCase
{
    private readonly int _entityCount;
    private World _world = null!;

    /// <summary>Creates the scenario.</summary>
    /// <param name="entityCount">Entities in the world.</param>
    public EcsUpdateBench(int entityCount) => _entityCount = entityCount;

    /// <inheritdoc />
    public override string Name => $"ecs.update.{_entityCount / 1000}k";

    /// <inheritdoc />
    public override void Setup() => _world = BenchWorlds.CreateWorld(_entityCount);

    /// <inheritdoc />
    public override void Iterate() => BenchSystems.Move(_world, 1f / 60f);
}
