namespace OpenEngine.Benchmarks.Cases;

/// <summary>Every scenario the runner knows.</summary>
internal static class BenchCatalog
{
    /// <summary>Counts used by the scenarios; scenario names derive from them.</summary>
    public const int Small = 10_000;
    public const int Large = 100_000;
    public const int Sprites = 50_000;
    public const int Bodies = 2_000;

    /// <summary>Creates the scenario list in display order.</summary>
    /// <returns>Scenarios.</returns>
    public static IReadOnlyList<BenchCase> All() =>
    [
        new EcsUpdateBench(Small),
        new EcsUpdateBench(Large),
        new SpriteBuildBench(Small),
        new SpriteBuildBench(Sprites),
        new FrameCpuBench(Small),
        new SceneSaveBench(Small),
        new SceneLoadBench(Small),
        new PhysicsStepBench(Bodies),
        new PhysicsAetherStepBench(Bodies),
        new AudioMixBench(),
        new InputActionsBench(),
        new UiBuildBench(),
        new TextBuildBench(),
        new ParticlesEmitBench(),
        new LocalizationGetBench(),
        new EventsRoundTripBench(),
    ];
}
