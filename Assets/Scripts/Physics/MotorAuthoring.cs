using UnityEngine;

namespace ECSLock.Physics
{
    /// <summary>
    /// Scene-side motor tuning. Float values cross into the fixed-point simulation
    /// only once, when the runtime components are created.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ShapeAuthoring))]
    public sealed class MotorAuthoring : MonoBehaviour
    {
        [SerializeField, Min(0f)]
        private float moveForce = 35f;

        [SerializeField, Min(0f)]
        private float jumpImpulse = 7f;

        [SerializeField, Min(0.01f)]
        private float maxHorizontalSpeed = 5f;

        [SerializeField, Min(0f), Tooltip("Ground braking acceleration when movement input is released.")]
        private float groundFriction = 25f;

        [SerializeField, Min(0.1f)]
        private float ropeRange = 12f;

        [SerializeField, Min(0.1f)]
        private float ropeSpeed = 18f;

        [SerializeField, Min(0f)]
        private float ropeRestLength = 2f;

        [SerializeField, Min(0f)]
        private float springStrength = 35f;

        [SerializeField, Min(0f)]
        private float ropeDamping = 4f;

        public MotorComponent CreateMotor()
        {
            return new MotorComponent
            {
                MoveForce = ToFixed(moveForce),
                JumpImpulse = ToFixed(jumpImpulse),
                MaxHorizontalSpeed = ToFixed(maxHorizontalSpeed),
                GroundFriction = ToFixed(groundFriction),
                Facing = FixedVector3.UnitX
            };
        }

        public RopeComponent CreateRope()
        {
            return new RopeComponent
            {
                Direction = FixedVector3.UnitX,
                Range = ToFixed(ropeRange),
                Speed = ToFixed(ropeSpeed),
                RestLength = ToFixed(ropeRestLength),
                SpringStrength = ToFixed(springStrength),
                Damping = ToFixed(ropeDamping)
            };
        }

        private static FixMath.NET.Fix64 ToFixed(float value)
        {
            return (FixMath.NET.Fix64)(decimal)value;
        }
    }
}
