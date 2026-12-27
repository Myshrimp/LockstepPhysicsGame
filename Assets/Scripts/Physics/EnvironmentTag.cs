using Entitas;

namespace ECSLock.Physics
{
    /// <summary>
    /// Marks an entity as static environment. FixedForceSystem and ForceUtility
    /// reject gravity, continuous forces, and impulses for entities with this tag.
    /// </summary>
    [ECSLock.Lockstep.DeterministicState]
    public sealed class EnvironmentTag : IComponent
    {
    }
}
