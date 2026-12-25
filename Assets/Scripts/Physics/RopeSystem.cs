using System;
using Entitas;
using FixMath.NET;

namespace ECSLock.Physics
{
    /// <summary>
    /// Advances the rope tip by one fixed-step segment, attaches to the nearest
    /// shape, then applies a damped spring force to both connected entities.
    /// </summary>
    public sealed class RopeSystem : IExecuteSystem
    {
        private readonly IGroup<Entity> _ropeEntities;
        private readonly IGroup<Entity> _targetEntities;
        private readonly int _ropeComponentIndex;
        private readonly int _shapeComponentIndex;
        private readonly int _positionComponentIndex;
        private readonly int _velocityComponentIndex;
        private readonly int _forceComponentIndex;
        private readonly int _motorComponentIndex;

        public Fix64 DeltaTime;

        public RopeSystem(
            IGroup<Entity> ropeEntities,
            IGroup<Entity> targetEntities,
            int ropeComponentIndex,
            int shapeComponentIndex,
            int positionComponentIndex,
            int velocityComponentIndex,
            int forceComponentIndex,
            int motorComponentIndex = -1)
        {
            _ropeEntities = ropeEntities ?? throw new ArgumentNullException(nameof(ropeEntities));
            _targetEntities = targetEntities ?? throw new ArgumentNullException(nameof(targetEntities));
            _ropeComponentIndex = ropeComponentIndex;
            _shapeComponentIndex = shapeComponentIndex;
            _positionComponentIndex = positionComponentIndex;
            _velocityComponentIndex = velocityComponentIndex;
            _forceComponentIndex = forceComponentIndex;
            _motorComponentIndex = motorComponentIndex;
        }

        public void Execute()
        {
            if (DeltaTime < Fix64.Zero)
            {
                throw new InvalidOperationException("DeltaTime cannot be negative.");
            }

            var targets = _targetEntities.GetEntities();
            foreach (var entity in _ropeEntities.GetEntities())
            {
                var rope = (RopeComponent)entity.GetComponent(_ropeComponentIndex);
                var position = (PositionComponent)entity.GetComponent(_positionComponentIndex);

                if (rope.FireRequested)
                {
                    rope.FireRequested = false;
                    if (rope.IsFiring || rope.IsConnected)
                    {
                        Release(rope);
                    }
                    else
                    {
                        BeginFiring(entity, rope, position.Value);
                    }
                }

                if (rope.IsFiring)
                {
                    AdvanceTip(entity, rope, position.Value, targets);
                }

                if (rope.IsConnected)
                {
                    ApplySpring(entity, rope, position.Value);
                }
            }
        }

        private void BeginFiring(Entity entity, RopeComponent rope, FixedVector3 origin)
        {
            var facing = rope.Direction;
            if (_motorComponentIndex >= 0 && entity.HasComponent(_motorComponentIndex))
            {
                var motor = (MotorComponent)entity.GetComponent(_motorComponentIndex);
                facing = motor.Facing;
            }

            rope.Direction = facing.LengthSquared == Fix64.Zero ? FixedVector3.UnitX : facing.Normalized;
            rope.Tip = origin;
            rope.Travelled = Fix64.Zero;
            rope.Target = null;
            rope.TargetOffset = FixedVector3.Zero;
            rope.IsConnected = false;
            rope.IsFiring = true;
        }

        private void AdvanceTip(
            Entity owner,
            RopeComponent rope,
            FixedVector3 origin,
            Entity[] targets)
        {
            var remaining = rope.Range - rope.Travelled;
            if (remaining <= Fix64.Zero || rope.Speed <= Fix64.Zero)
            {
                Release(rope);
                return;
            }

            var segmentLength = rope.Speed * DeltaTime;
            if (segmentLength > remaining)
            {
                segmentLength = remaining;
            }

            if (segmentLength <= Fix64.Zero)
            {
                return;
            }

            if (ShapeRaycast.Raycast(
                targets,
                _shapeComponentIndex,
                rope.Tip,
                rope.Direction,
                segmentLength,
                owner,
                out var hit))
            {
                rope.IsFiring = false;
                rope.IsConnected = true;
                rope.Tip = hit.Point;
                rope.Target = hit.Entity;
                var targetPosition = (PositionComponent)hit.Entity.GetComponent(_positionComponentIndex);
                rope.TargetOffset = hit.Point - targetPosition.Value;
                var hitDistance = (origin - hit.Point).Length;
                if (hitDistance < rope.RestLength)
                {
                    rope.RestLength = hitDistance;
                }

                return;
            }

            rope.Tip += rope.Direction * segmentLength;
            rope.Travelled += segmentLength;
            if (rope.Travelled >= rope.Range)
            {
                Release(rope);
            }
        }

        private void ApplySpring(Entity owner, RopeComponent rope, FixedVector3 ownerPosition)
        {
            var target = rope.Target;
            if (target == null || !target.HasComponent(_positionComponentIndex))
            {
                Release(rope);
                return;
            }

            var targetPosition = ((PositionComponent)target.GetComponent(_positionComponentIndex)).Value;
            var anchor = targetPosition + rope.TargetOffset;
            rope.Tip = anchor;

            var offset = anchor - ownerPosition;
            var distance = offset.Length;
            if (distance <= Fix64.Zero)
            {
                return;
            }

            var extension = distance - rope.RestLength;
            if (extension <= Fix64.Zero)
            {
                return;
            }

            var direction = offset / distance;
            var ownerVelocity = ((VelocityComponent)owner.GetComponent(_velocityComponentIndex)).Value;
            var targetVelocity = target.HasComponent(_velocityComponentIndex)
                ? ((VelocityComponent)target.GetComponent(_velocityComponentIndex)).Value
                : FixedVector3.Zero;
            var separatingSpeed = FixedVector3.Dot(targetVelocity - ownerVelocity, direction);
            if (separatingSpeed < Fix64.Zero)
            {
                separatingSpeed = Fix64.Zero;
            }

            var magnitude = rope.SpringStrength * extension + rope.Damping * separatingSpeed;
            if (magnitude < Fix64.Zero)
            {
                magnitude = Fix64.Zero;
            }

            var springForce = direction * magnitude;
            ForceUtility.AddForce(owner, _forceComponentIndex, springForce);
            if (target.HasComponent(_forceComponentIndex))
            {
                ForceUtility.AddForce(target, _forceComponentIndex, -springForce);
            }
        }

        private static void Release(RopeComponent rope)
        {
            rope.IsFiring = false;
            rope.IsConnected = false;
            rope.Target = null;
            rope.TargetOffset = FixedVector3.Zero;
            rope.Travelled = Fix64.Zero;
        }
    }
}
