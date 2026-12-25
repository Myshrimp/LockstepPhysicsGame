using System;
using Entitas;
using FixMath.NET;

namespace ECSLock.Physics
{
    /// <summary>
    /// Moves dynamic world-space shapes and stops them at the first environment
    /// contact. Collision search uses fixed-point bisection between the previous
    /// safe position and an overlapping predicted position.
    /// </summary>
    public sealed class FixedMovementSystem : IExecuteSystem
    {
        private readonly IGroup<Entity> _movingEntities;
        private readonly IGroup<Entity> _environmentEntities;
        private readonly int _shapeComponentIndex;
        private readonly int _positionComponentIndex;
        private readonly int _velocityComponentIndex;
        private readonly int _motorComponentIndex;

        public Fix64 DeltaTime;
        public int CollisionIterations = 12;

        public FixedMovementSystem(
            IGroup<Entity> movingEntities,
            IGroup<Entity> environmentEntities,
            int shapeComponentIndex,
            int positionComponentIndex,
            int velocityComponentIndex,
            int motorComponentIndex = -1)
        {
            _movingEntities = movingEntities ?? throw new ArgumentNullException(nameof(movingEntities));
            _environmentEntities = environmentEntities ?? throw new ArgumentNullException(nameof(environmentEntities));
            _shapeComponentIndex = shapeComponentIndex;
            _positionComponentIndex = positionComponentIndex;
            _velocityComponentIndex = velocityComponentIndex;
            _motorComponentIndex = motorComponentIndex;
        }

        public void Execute()
        {
            if (DeltaTime < Fix64.Zero)
            {
                throw new InvalidOperationException("DeltaTime cannot be negative.");
            }

            if (CollisionIterations < 1)
            {
                throw new InvalidOperationException("CollisionIterations must be at least one.");
            }

            var environments = _environmentEntities.GetEntities();
            foreach (var entity in _movingEntities.GetEntities())
            {
                if (ForceUtility.IsEnvironment(entity))
                {
                    continue;
                }

                var position = (PositionComponent)entity.GetComponent(_positionComponentIndex);
                var velocity = (VelocityComponent)entity.GetComponent(_velocityComponentIndex);
                var shape = (ShapeComponent)entity.GetComponent(_shapeComponentIndex);
                var motor = _motorComponentIndex >= 0 && entity.HasComponent(_motorComponentIndex)
                    ? (MotorComponent)entity.GetComponent(_motorComponentIndex)
                    : null;
                if (motor != null)
                {
                    motor.IsGrounded = false;
                }

                var displacement = velocity.Value * DeltaTime;
                if (motor != null)
                {
                    MoveMotor(position, velocity, shape, motor, displacement, environments);
                }
                else if (displacement != FixedVector3.Zero
                    && MoveDisplacement(position, shape, displacement, environments))
                {
                    // Preserve the original non-character landing behavior.
                    velocity.Value = FixedVector3.Zero;
                }
            }
        }

        private void MoveMotor(
            PositionComponent position,
            VelocityComponent velocity,
            ShapeComponent shape,
            MotorComponent motor,
            FixedVector3 displacement,
            Entity[] environments)
        {
            // Splitting horizontal and vertical motion lets a grounded character
            // slide along the floor instead of treating floor contact as a wall.
            var horizontal = new FixedVector3(displacement.X, Fix64.Zero, displacement.Z);
            if (horizontal != FixedVector3.Zero
                && MoveDisplacement(position, shape, horizontal, environments))
            {
                velocity.Value = new FixedVector3(Fix64.Zero, velocity.Value.Y, Fix64.Zero);
            }

            var vertical = new FixedVector3(Fix64.Zero, displacement.Y, Fix64.Zero);
            if (vertical != FixedVector3.Zero
                && MoveDisplacement(position, shape, vertical, environments))
            {
                if (vertical.Y < Fix64.Zero)
                {
                    motor.IsGrounded = true;
                }

                velocity.Value = new FixedVector3(velocity.Value.X, Fix64.Zero, velocity.Value.Z);
            }
        }

        private bool MoveDisplacement(
            PositionComponent position,
            ShapeComponent shape,
            FixedVector3 displacement,
            Entity[] environments)
        {
            var originalPosition = position.Value;
            var originalCenters = CaptureCenters(shape);
            Translate(shape, displacement);
            if (!CollidesWithEnvironment(shape, environments))
            {
                position.Value = originalPosition + displacement;
                return false;
            }

            RestoreCenters(shape, originalCenters);
            var low = Fix64.Zero;
            var high = Fix64.One;
            for (var iteration = 0; iteration < CollisionIterations; iteration++)
            {
                var middle = (low + high) / (Fix64)2;
                SetCenters(shape, originalCenters, displacement * middle);
                if (CollidesWithEnvironment(shape, environments))
                {
                    high = middle;
                }
                else
                {
                    low = middle;
                }
            }

            SetCenters(shape, originalCenters, displacement * low);
            position.Value = originalPosition + displacement * low;
            return true;
        }

        private bool CollidesWithEnvironment(ShapeComponent movingShape, Entity[] environments)
        {
            foreach (var environment in environments)
            {
                var environmentShape = (ShapeComponent)environment.GetComponent(_shapeComponentIndex);
                if (ShapeCollision.Overlaps(movingShape, environmentShape))
                {
                    return true;
                }
            }

            return false;
        }

        private static FixedVector3[] CaptureCenters(ShapeComponent component)
        {
            var centers = new FixedVector3[component.Shapes.Count];
            for (var i = 0; i < component.Shapes.Count; i++)
            {
                centers[i] = component.Shapes[i].Center;
            }

            return centers;
        }

        private static void RestoreCenters(ShapeComponent component, FixedVector3[] centers)
        {
            for (var i = 0; i < centers.Length; i++)
            {
                component.Shapes[i].Center = centers[i];
            }
        }

        private static void SetCenters(
            ShapeComponent component,
            FixedVector3[] originalCenters,
            FixedVector3 displacement)
        {
            for (var i = 0; i < originalCenters.Length; i++)
            {
                component.Shapes[i].Center = originalCenters[i] + displacement;
            }
        }

        private static void Translate(ShapeComponent component, FixedVector3 displacement)
        {
            foreach (var shape in component.Shapes)
            {
                shape.Center += displacement;
            }
        }
    }
}
