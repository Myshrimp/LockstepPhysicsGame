using ECSLock.Lockstep;
using Entitas;
using FixMath.NET;

namespace ECSLock.Physics
{
    /// <summary>
    /// Runtime rope state. TargetOffset is the fixed-point offset from the
    /// target PositionComponent to the attached point.
    /// </summary>
    [DeterministicState]
    public sealed class RopeComponent : IComponent
    {
        public bool IsFiring;
        public bool IsConnected;
        public bool FireRequested;
        public FixedVector3 Tip;
        public FixedVector3 Direction = FixedVector3.UnitX;
        public Entity Target;
        public FixedVector3 TargetOffset;
        public Fix64 Travelled;
        public Fix64 RestLength = (Fix64)2;
        public Fix64 Range = (Fix64)12;
        public Fix64 Speed = (Fix64)18;
        public Fix64 SpringStrength = (Fix64)35;
        public Fix64 Damping = (Fix64)4;
    }
}
