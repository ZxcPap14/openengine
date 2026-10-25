using OpenEngine.Contracts.Physics;
using OpenEngine.Core.Systems;

namespace Platformer;

/// <summary>Advances the physics world by the fixed step; the world itself owns no clock.</summary>
internal sealed class PhysicsStepSystem : ISystem
{
    private readonly IPhysicsWorld _world;

    public PhysicsStepSystem(IPhysicsWorld world)
    {
        _world = world;
    }

    public string Name => "physics.step";

    public void Update(in FrameContext context)
    {
        _world.Step(context.Delta);
    }
}
