using ECSLock.Lockstep;
using Entitas;

namespace ECSLock.Physics
{
    [DeterministicState]
    public sealed class PositionComponent : IComponent
    {
        public FixedVector3 Value;
    }
}
