using Entitas;
using FixMath.NET;

namespace ECSLock.Physics
{
    public sealed class ForceComponent : IComponent
    {
        public FixedVector3 AccumulatedForce;
        public FixedVector3 AccumulatedImpulse;
        public Fix64 Mass = Fix64.One;

        public void Clear()
        {
            AccumulatedForce = FixedVector3.Zero;
            AccumulatedImpulse = FixedVector3.Zero;
        }
    }

    public sealed class VelocityComponent : IComponent
    {
        public FixedVector3 Value;
    }
}
