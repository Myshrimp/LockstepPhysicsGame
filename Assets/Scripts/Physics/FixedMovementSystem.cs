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

        public Fix64 DeltaTime;
        public int CollisionIterations = 12;

        public FixedMovementSystem(
            IGroup<Entity> movingEntities,
            IGroup<Entity> environmentEntities,
            int shapeComponentIndex,
            int positionComponentIndex,
            int velocityComponentIndex)
        {
            _movingEntities = movingEntities ?? throw new ArgumentNullException(nameof(movingEntities));
            _environmentEntities = environmentEntities ?? throw new ArgumentNullException(nameof(environmentEntities));
            _shapeComponentIndex = shapeComponentIndex;
            _positionComponentIndex = positionComponentIndex;
            _velocityComponentIndex = velocityComponentIndex;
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
                var displacement = velocity.Value * DeltaTime;
                if (displacement == FixedVector3.Zero)
                {
                    continue;
                }

                var originalPosition = position.Value;
                var originalCenters = CaptureCenters(shape);
                Translate(shape, displacement);
                if (!CollidesWithEnvironment(shape, environments))
                {
                    position.Value = originalPosition + displacement;
                    continue;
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
                velocity.Value = FixedVector3.Zero;
            }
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
