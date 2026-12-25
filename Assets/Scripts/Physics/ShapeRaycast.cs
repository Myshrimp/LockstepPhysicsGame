using System;
using System.Collections.Generic;
using Entitas;
using FixMath.NET;

namespace ECSLock.Physics
{
    public struct ShapeRaycastHit
    {
        public Entity Entity;
        public FixedShape Shape;
        public Fix64 Distance;
        public FixedVector3 Point;
    }

    /// <summary>
    /// Fixed-point ray tests for world-space spheres, axis-aligned boxes and
    /// arbitrarily oriented capsules. Every candidate returns the nearest hit.
    /// </summary>
    public static class ShapeRaycast
    {
        public static bool Raycast(
            IEnumerable<Entity> entities,
            int shapeComponentIndex,
            FixedVector3 origin,
            FixedVector3 direction,
            Fix64 maxDistance,
            Entity ignoredEntity,
            out ShapeRaycastHit hit)
        {
            hit = default;
            if (entities == null || maxDistance < Fix64.Zero || direction.LengthSquared == Fix64.Zero)
            {
                return false;
            }

            var normalizedDirection = direction.Normalized;
            var found = false;
            var nearest = maxDistance;
            foreach (var entity in entities)
            {
                if (entity == ignoredEntity || entity == null || !entity.HasComponent(shapeComponentIndex))
                {
                    continue;
                }

                var component = (ShapeComponent)entity.GetComponent(shapeComponentIndex);
                if (component.Shapes == null)
                {
                    continue;
                }

                foreach (var shape in component.Shapes)
                {
                    if (shape == null || !Raycast(
                        shape,
                        origin,
                        normalizedDirection,
                        nearest,
                        out var distance))
                    {
                        continue;
                    }

                    found = true;
                    nearest = distance;
                    hit.Entity = entity;
                    hit.Shape = shape;
                    hit.Distance = distance;
                    hit.Point = origin + normalizedDirection * distance;
                }
            }

            return found;
        }

        public static bool Raycast(
            FixedShape shape,
            FixedVector3 origin,
            FixedVector3 direction,
            Fix64 maxDistance,
            out Fix64 distance)
        {
            distance = Fix64.Zero;
            if (shape == null || maxDistance < Fix64.Zero || direction.LengthSquared == Fix64.Zero)
            {
                return false;
            }

            var normalizedShape = shape.Normalized();
            var normalizedDirection = direction.Normalized;
            switch (normalizedShape.Type)
            {
                case FixedShapeType.Sphere:
                    return Sphere(
                        normalizedShape.Center,
                        normalizedShape.Radius,
                        origin,
                        normalizedDirection,
                        maxDistance,
                        out distance);
                case FixedShapeType.Box:
                    return Box(normalizedShape, origin, normalizedDirection, maxDistance, out distance);
                case FixedShapeType.Capsule:
                    return Capsule(normalizedShape, origin, normalizedDirection, maxDistance, out distance);
                default:
                    throw new ArgumentOutOfRangeException("Unknown fixed shape type.");
            }
        }

        private static bool Sphere(
            FixedVector3 center,
            Fix64 radius,
            FixedVector3 origin,
            FixedVector3 direction,
            Fix64 maxDistance,
            out Fix64 distance)
        {
            var offset = origin - center;
            var b = FixedVector3.Dot(offset, direction);
            var c = offset.LengthSquared - radius * radius;
            var discriminant = b * b - c;
            distance = Fix64.Zero;
            if (discriminant < Fix64.Zero)
            {
                return false;
            }

            var root = Fix64.Sqrt(discriminant);
            var near = -b - root;
            var far = -b + root;
            var candidate = near >= Fix64.Zero ? near : far;
            if (candidate < Fix64.Zero || candidate > maxDistance)
            {
                return false;
            }

            distance = candidate;
            return true;
        }

        private static bool Box(
            FixedShape box,
            FixedVector3 origin,
            FixedVector3 direction,
            Fix64 maxDistance,
            out Fix64 distance)
        {
            var half = box.Size / (Fix64)2;
            var near = Fix64.Zero;
            var far = maxDistance;
            for (var axis = 0; axis < 3; axis++)
            {
                var originComponent = GetComponent(origin, axis);
                var directionComponent = GetComponent(direction, axis);
                var centerComponent = GetComponent(box.Center, axis);
                var halfComponent = GetComponent(half, axis);
                var min = centerComponent - halfComponent;
                var max = centerComponent + halfComponent;

                if (directionComponent == Fix64.Zero)
                {
                    if (originComponent < min || originComponent > max)
                    {
                        distance = Fix64.Zero;
                        return false;
                    }

                    continue;
                }

                var inverse = Fix64.One / directionComponent;
                var first = (min - originComponent) * inverse;
                var second = (max - originComponent) * inverse;
                if (first > second)
                {
                    var swap = first;
                    first = second;
                    second = swap;
                }

                if (first > near)
                {
                    near = first;
                }

                if (second < far)
                {
                    far = second;
                }

                if (near > far)
                {
                    distance = Fix64.Zero;
                    return false;
                }
            }

            if (near < Fix64.Zero || near > maxDistance)
            {
                distance = Fix64.Zero;
                return false;
            }

            distance = near;
            return true;
        }

        private static bool Capsule(
            FixedShape capsule,
            FixedVector3 origin,
            FixedVector3 direction,
            Fix64 maxDistance,
            out Fix64 distance)
        {
            capsule.GetCapsuleSegment(out var start, out var end);
            var best = maxDistance;
            var found = false;

            // Infinite cylinder intersection, clipped to the capsule's segment.
            var axis = capsule.Axis;
            var directionAlongAxis = FixedVector3.Dot(direction, axis);
            var perpendicularDirection = direction - axis * directionAlongAxis;
            var offset = origin - start;
            var perpendicularOffset = offset - axis * FixedVector3.Dot(offset, axis);
            var a = perpendicularDirection.LengthSquared;
            if (a > Fix64.Zero)
            {
                var b = FixedVector3.Dot(perpendicularOffset, perpendicularDirection) * (Fix64)2;
                var c = perpendicularOffset.LengthSquared - capsule.Radius * capsule.Radius;
                var discriminant = b * b - a * c * (Fix64)4;
                if (discriminant >= Fix64.Zero)
                {
                    var root = Fix64.Sqrt(discriminant);
                    var denominator = a * (Fix64)2;
                    var first = (-b - root) / denominator;
                    var second = (-b + root) / denominator;
                    if (first > second)
                    {
                        var swap = first;
                        first = second;
                        second = swap;
                    }

                    found = ConsiderCapsuleSide(first, start, end, axis, origin, direction, ref best)
                        || ConsiderCapsuleSide(second, start, end, axis, origin, direction, ref best)
                        || found;
                }
            }

            // The two spherical caps include the hemisphere and degenerate cases.
            if (Sphere(start, capsule.Radius, origin, direction, best, out var startDistance))
            {
                best = startDistance;
                found = true;
            }

            if (Sphere(end, capsule.Radius, origin, direction, best, out var endDistance))
            {
                best = endDistance;
                found = true;
            }

            distance = found ? best : Fix64.Zero;
            return found;
        }

        private static bool ConsiderCapsuleSide(
            Fix64 candidate,
            FixedVector3 start,
            FixedVector3 end,
            FixedVector3 axis,
            FixedVector3 origin,
            FixedVector3 direction,
            ref Fix64 best)
        {
            if (candidate < Fix64.Zero || candidate > best)
            {
                return false;
            }

            var point = origin + direction * candidate;
            var projection = FixedVector3.Dot(point - start, axis);
            var segmentLength = (end - start).Length;
            if (projection < Fix64.Zero || projection > segmentLength)
            {
                return false;
            }

            best = candidate;
            return true;
        }

        private static Fix64 GetComponent(FixedVector3 value, int axis)
        {
            switch (axis)
            {
                case 0: return value.X;
                case 1: return value.Y;
                default: return value.Z;
            }
        }
    }
}
