using System;
using Entitas;
using FixMath.NET;

namespace ECSLock.Physics
{
    /// <summary>
    /// Converts character intent into forces and a jump impulse. Gravity,
    /// integration and collision remain the responsibility of the other systems.
    /// </summary>
    public sealed class MotorSystem : IExecuteSystem
    {
        private readonly IGroup<Entity> _entities;
        private readonly int _motorComponentIndex;
        private readonly int _forceComponentIndex;
        private readonly int _velocityComponentIndex;

        public Fix64 DeltaTime;

        public MotorSystem(
            IGroup<Entity> entities,
            int motorComponentIndex,
            int forceComponentIndex,
            int velocityComponentIndex)
        {
            _entities = entities ?? throw new ArgumentNullException(nameof(entities));
            _motorComponentIndex = motorComponentIndex;
            _forceComponentIndex = forceComponentIndex;
            _velocityComponentIndex = velocityComponentIndex;
        }

        public void Execute()
        {
            if (DeltaTime < Fix64.Zero)
            {
                throw new InvalidOperationException("DeltaTime cannot be negative.");
            }

            foreach (var entity in _entities.GetEntities())
            {
                var motor = (MotorComponent)entity.GetComponent(_motorComponentIndex);
                var velocity = (VelocityComponent)entity.GetComponent(_velocityComponentIndex);

                if (ForceUtility.IsEnvironment(entity))
                {
                    motor.JumpRequested = false;
                    ForceUtility.ClearPendingForces(entity, _forceComponentIndex);
                    continue;
                }

                var horizontalIntent = new FixedVector3(motor.MoveIntent.X, Fix64.Zero, motor.MoveIntent.Z);
                if (horizontalIntent.LengthSquared > Fix64.One)
                {
                    horizontalIntent = horizontalIntent.Normalized;
                }

                if (horizontalIntent.LengthSquared > Fix64.Zero)
                {
                    motor.Facing = horizontalIntent.Normalized;
                    ForceUtility.AddForce(
                        entity,
                        _forceComponentIndex,
                        horizontalIntent * motor.MoveForce);
                }
                else
                {
                    ApplyGroundFriction(entity, motor, velocity.Value);
                }

                LimitHorizontalSpeed(velocity.Value, motor.MaxHorizontalSpeed, out var limitedVelocity);
                velocity.Value = limitedVelocity;

                if (motor.JumpRequested && motor.IsGrounded)
                {
                    ForceUtility.AddImpulse(
                        entity,
                        _forceComponentIndex,
                        FixedVector3.UnitY * motor.JumpImpulse);
                    motor.IsGrounded = false;
                }

                // Input is an edge, not a force that remains active every tick.
                motor.JumpRequested = false;
            }
        }

        private void ApplyGroundFriction(
            Entity entity,
            MotorComponent motor,
            FixedVector3 currentVelocity)
        {
            if (!motor.IsGrounded || DeltaTime <= Fix64.Zero || motor.GroundFriction <= Fix64.Zero)
            {
                return;
            }

            var horizontal = new FixedVector3(currentVelocity.X, Fix64.Zero, currentVelocity.Z);
            var speed = horizontal.Length;
            if (speed <= Fix64.Zero)
            {
                return;
            }

            // Cap the counter-force at the amount that exactly stops this tick.
            // This avoids numerical overshoot and never reverses the movement.
            var stoppingDeceleration = speed / DeltaTime;
            var mass = ((ForceComponent)entity.GetComponent(_forceComponentIndex)).Mass;
            var brakingForce = stoppingDeceleration <= motor.GroundFriction
                // This form cancels exactly when force integration uses the same
                // mass and DeltaTime, without normalizing a nearly-zero vector.
                ? -horizontal * (mass / DeltaTime)
                : -horizontal.Normalized * (mass * motor.GroundFriction);
            ForceUtility.AddForce(entity, _forceComponentIndex, brakingForce);
        }

        private static void LimitHorizontalSpeed(
            FixedVector3 velocity,
            Fix64 maximumSpeed,
            out FixedVector3 result)
        {
            var maximum = Fix64.Abs(maximumSpeed);
            var horizontal = new FixedVector3(velocity.X, Fix64.Zero, velocity.Z);
            if (maximum > Fix64.Zero && horizontal.LengthSquared > maximum * maximum)
            {
                horizontal = horizontal.Normalized * maximum;
            }

            result = new FixedVector3(horizontal.X, velocity.Y, horizontal.Z);
        }
    }
}
