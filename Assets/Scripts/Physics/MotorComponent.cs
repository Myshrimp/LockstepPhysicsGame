using System;
using ECSLock.Lockstep;
using Entitas;
using FixMath.NET;

namespace ECSLock.Physics
{
    /// <summary>
    /// Fixed-point character intent. A motor only acts on the ForceComponent and
    /// VelocityComponent belonging to the same entity as its ShapeComponent.
    /// </summary>
    [Serializable]
    [DeterministicState]
    public sealed class MotorComponent : IComponent
    {
        public FixedVector3 MoveIntent;
        public FixedVector3 Facing = FixedVector3.UnitX;
        public Fix64 MoveForce = (Fix64)35;
        public Fix64 JumpImpulse = (Fix64)7;
        public Fix64 MaxHorizontalSpeed = (Fix64)5;
        // Maximum braking acceleration while grounded with no movement input.
        public Fix64 GroundFriction = (Fix64)25;
        public bool JumpRequested;
        public bool IsGrounded;
    }
}
