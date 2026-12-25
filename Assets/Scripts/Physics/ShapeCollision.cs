using System;
using FixMath.NET;

namespace ECSLock.Physics
{
    /// <summary>
    /// Deterministic fixed-point overlap tests. Touching counts as overlap.
    /// Boxes are axis-aligned; capsules may have any normalized axis.
    /// </summary>
    public static class ShapeCollision
    {
        public static bool Overlaps(ShapeComponent a, ShapeComponent b)
        {
            if (a == null || b == null || a.Shapes == null || b.Shapes == null)
            {
                return false;
            }

            foreach (var shapeA in a.Shapes)
            {
                if (shapeA == null)
                {
                    continue;
                }

                foreach (var shapeB in b.Shapes)
                {
                    if (shapeB != null && Overlaps(shapeA, shapeB))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public static bool Overlaps(FixedShape shapeA, FixedShape shapeB)
        {
            if (shapeA == null || shapeB == null)
            {
                return false;
            }

            var a = shapeA.Normalized();
            var b = shapeB.Normalized();
            if (a.Type > b.Type)
            {
                var swap = a;
                a = b;
                b = swap;
            }

            switch (a.Type)
            {
                case FixedShapeType.Box when b.Type == FixedShapeType.Box:
                    return BoxBox(a, b);
                case FixedShapeType.Box when b.Type == FixedShapeType.Sphere:
                    return SphereBox(b, a);
                case FixedShapeType.Box when b.Type == FixedShapeType.Capsule:
                    return CapsuleBox(b, a);
                case FixedShapeType.Sphere when b.Type == FixedShapeType.Sphere:
                    return SphereSphere(a, b);
                case FixedShapeType.Sphere when b.Type == FixedShapeType.Capsule:
                    return SphereCapsule(a, b);
                case FixedShapeType.Capsule when b.Type == FixedShapeType.Capsule:
                    return CapsuleCapsule(a, b);
                default:
                    throw new ArgumentOutOfRangeException("Unknown shape type combination.");
            }
        }

        public static Fix64 PointSegmentDistanceSquared(
            FixedVector3 point,
            FixedVector3 start,
            FixedVector3 end)
        {
            var segment = end - start;
            var lengthSquared = segment.LengthSquared;
            if (lengthSquared == Fix64.Zero)
            {
                return FixedVector3.DistanceSquared(point, start);
            }

            var t = FixedVector3.Dot(point - start, segment) / lengthSquared;
            t = Clamp01(t);
            var closest = start + segment * t;
            return FixedVector3.DistanceSquared(point, closest);
        }

        public static Fix64 SegmentSegmentDistanceSquared(
            FixedVector3 startA,
            FixedVector3 endA,
            FixedVector3 startB,
            FixedVector3 endB)
        {
            var directionA = endA - startA;
            var directionB = endB - startB;
            var betweenStarts = startA - startB;
            var lengthA = directionA.LengthSquared;
            var lengthB = directionB.LengthSquared;
            var bDotStarts = FixedVector3.Dot(directionB, betweenStarts);
            Fix64 s;
            Fix64 t;

            if (lengthA == Fix64.Zero && lengthB == Fix64.Zero)
            {
                return betweenStarts.LengthSquared;
            }

            if (lengthA == Fix64.Zero)
            {
                s = Fix64.Zero;
                t = Clamp01(bDotStarts / lengthB);
            }
            else
            {
                var aDotStarts = FixedVector3.Dot(directionA, betweenStarts);
                if (lengthB == Fix64.Zero)
                {
                    t = Fix64.Zero;
                    s = Clamp01(-aDotStarts / lengthA);
                }
                else
                {
                    var directionsDot = FixedVector3.Dot(directionA, directionB);
                    var denominator = lengthA * lengthB - directionsDot * directionsDot;
                    s = denominator != Fix64.Zero
                        ? Clamp01((directionsDot * bDotStarts - aDotStarts * lengthB) / denominator)
                        : Fix64.Zero;
                    t = (directionsDot * s + bDotStarts) / lengthB;

                    if (t < Fix64.Zero)
                    {
                        t = Fix64.Zero;
                        s = Clamp01(-aDotStarts / lengthA);
                    }
                    else if (t > Fix64.One)
                    {
                        t = Fix64.One;
                        s = Clamp01((directionsDot - aDotStarts) / lengthA);
                    }
                }
            }

            var closestA = startA + directionA * s;
            var closestB = startB + directionB * t;
            return FixedVector3.DistanceSquared(closestA, closestB);
        }

        private static bool SphereSphere(FixedShape a, FixedShape b)
        {
            var radii = a.Radius + b.Radius;
            return FixedVector3.DistanceSquared(a.Center, b.Center) <= radii * radii;
        }

        private static bool BoxBox(FixedShape a, FixedShape b)
        {
            var aHalf = a.Size / (Fix64)2;
            var bHalf = b.Size / (Fix64)2;
            return Fix64.Abs(a.Center.X - b.Center.X) <= aHalf.X + bHalf.X
                && Fix64.Abs(a.Center.Y - b.Center.Y) <= aHalf.Y + bHalf.Y
                && Fix64.Abs(a.Center.Z - b.Center.Z) <= aHalf.Z + bHalf.Z;
        }

        private static bool SphereBox(FixedShape sphere, FixedShape box)
        {
            var half = box.Size / (Fix64)2;
            var closest = FixedVector3.Clamp(sphere.Center, box.Center - half, box.Center + half);
            return FixedVector3.DistanceSquared(sphere.Center, closest) <= sphere.Radius * sphere.Radius;
        }

        private static bool SphereCapsule(FixedShape sphere, FixedShape capsule)
        {
            capsule.GetCapsuleSegment(out var start, out var end);
            var radii = sphere.Radius + capsule.Radius;
            return PointSegmentDistanceSquared(sphere.Center, start, end) <= radii * radii;
        }

        private static bool CapsuleCapsule(FixedShape a, FixedShape b)
        {
            a.GetCapsuleSegment(out var startA, out var endA);
            b.GetCapsuleSegment(out var startB, out var endB);
            var radii = a.Radius + b.Radius;
            return SegmentSegmentDistanceSquared(startA, endA, startB, endB) <= radii * radii;
        }

        private static bool CapsuleBox(FixedShape capsule, FixedShape box)
        {
            capsule.GetCapsuleSegment(out var start, out var end);
            var half = box.Size / (Fix64)2;
            var distanceSquared = SegmentBoxDistanceSquared(start, end, box.Center, half);
            return distanceSquared <= capsule.Radius * capsule.Radius;
        }

        // Exact segment/AABB distance: handle intersection, endpoint-to-face,
        // vertex-to-segment, and segment-to-edge closest-pair cases.
        private static Fix64 SegmentBoxDistanceSquared(
            FixedVector3 start,
            FixedVector3 end,
            FixedVector3 center,
            FixedVector3 half)
        {
            if (SegmentIntersectsBox(start, end, center, half))
            {
                return Fix64.Zero;
            }

            var min = center - half;
            var max = center + half;
            var closestStart = FixedVector3.Clamp(start, min, max);
            var closestEnd = FixedVector3.Clamp(end, min, max);
            var distance = FixedVector3.DistanceSquared(start, closestStart);
            distance = Min(distance, FixedVector3.DistanceSquared(end, closestEnd));

            for (var corner = 0; corner < 8; corner++)
            {
                var vertex = GetCorner(center, half, corner);
                distance = Min(distance, PointSegmentDistanceSquared(vertex, start, end));
            }

            for (var axis = 0; axis < 3; axis++)
            {
                var otherA = (axis + 1) % 3;
                var otherB = (axis + 2) % 3;
                for (var corner = 0; corner < 4; corner++)
                {
                    var edgeStart = center;
                    SetComponent(ref edgeStart, axis, GetComponent(center, axis) - GetComponent(half, axis));
                    SetComponent(ref edgeStart, otherA, GetComponent(center, otherA) + ((corner & 1) == 0 ? -GetComponent(half, otherA) : GetComponent(half, otherA)));
                    SetComponent(ref edgeStart, otherB, GetComponent(center, otherB) + ((corner & 2) == 0 ? -GetComponent(half, otherB) : GetComponent(half, otherB)));
                    var edgeEnd = edgeStart;
                    SetComponent(ref edgeEnd, axis, GetComponent(center, axis) + GetComponent(half, axis));
                    distance = Min(distance, SegmentSegmentDistanceSquared(start, end, edgeStart, edgeEnd));
                }
            }

            return distance;
        }

        private static bool SegmentIntersectsBox(
            FixedVector3 start,
            FixedVector3 end,
            FixedVector3 center,
            FixedVector3 half)
        {
            var direction = end - start;
            var tMin = Fix64.Zero;
            var tMax = Fix64.One;

            for (var axis = 0; axis < 3; axis++)
            {
                var origin = GetComponent(start, axis);
                var delta = GetComponent(direction, axis);
                var min = GetComponent(center, axis) - GetComponent(half, axis);
                var max = GetComponent(center, axis) + GetComponent(half, axis);

                if (delta == Fix64.Zero)
                {
                    if (origin < min || origin > max)
                    {
                        return false;
                    }

                    continue;
                }

                var inverse = Fix64.One / delta;
                var t1 = (min - origin) * inverse;
                var t2 = (max - origin) * inverse;
                if (t1 > t2)
                {
                    var swap = t1;
                    t1 = t2;
                    t2 = swap;
                }

                if (t1 > tMin)
                {
                    tMin = t1;
                }

                if (t2 < tMax)
                {
                    tMax = t2;
                }

                if (tMin > tMax)
                {
                    return false;
                }
            }

            return true;
        }

        private static FixedVector3 GetCorner(FixedVector3 center, FixedVector3 half, int corner)
        {
            return new FixedVector3(
                center.X + ((corner & 1) == 0 ? -half.X : half.X),
                center.Y + ((corner & 2) == 0 ? -half.Y : half.Y),
                center.Z + ((corner & 4) == 0 ? -half.Z : half.Z));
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

        private static void SetComponent(ref FixedVector3 value, int axis, Fix64 component)
        {
            switch (axis)
            {
                case 0: value.X = component; break;
                case 1: value.Y = component; break;
                default: value.Z = component; break;
            }
        }

        private static Fix64 Clamp01(Fix64 value)
        {
            if (value < Fix64.Zero)
            {
                return Fix64.Zero;
            }

            return value > Fix64.One ? Fix64.One : value;
        }

        private static Fix64 Min(Fix64 a, Fix64 b) => a < b ? a : b;
    }
}
