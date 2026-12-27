using System;

namespace ECSLock.Lockstep
{
    /// <summary>
    /// Marks an ECS component whose complete public-field state belongs to the
    /// deterministic simulation. Untagged components are presentation-only.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
    public sealed class DeterministicStateAttribute : Attribute
    {
    }
}
