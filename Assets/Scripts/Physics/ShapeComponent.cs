using System;
using System.Collections.Generic;
using ECSLock.Lockstep;
using Entitas;
using FixMath.NET;

namespace ECSLock.Physics
{
    public enum FixedShapeType
    {
        Box = 0,
        Sphere = 1,
        Capsule = 2
    }

    /// <summary>
    /// A convex shape in world space. Box Size is its full axis-aligned size;
    /// capsule Height includes both hemispherical caps.
    /// </summary>
    [Serializable]
    public sealed class FixedShape
    {
        public FixedShapeType Type;
        public FixedVector3 Center;
        public FixedVector3 Size = FixedVector3.One;
        public FixedVector3 Axis = FixedVector3.UnitY;
        public long RadiusRaw;
        public long HeightRaw;

        public Fix64 Radius
        {
            get => Fix64.FromRaw(RadiusRaw);
            set => RadiusRaw = value.RawValue;
        }

        public Fix64 Height
        {
            get => Fix64.FromRaw(HeightRaw);
            set => HeightRaw = value.RawValue;
        }

        public static FixedShape Box(FixedVector3 center, FixedVector3 size)
        {
            return new FixedShape
            {
                Type = FixedShapeType.Box,
                Center = center,
                Size = size
            };
        }

        public static FixedShape Sphere(FixedVector3 center, Fix64 radius)
        {
            return new FixedShape
            {
                Type = FixedShapeType.Sphere,
                Center = center,
                Radius = radius
            };
        }

        public static FixedShape Capsule(
            FixedVector3 center,
            Fix64 radius,
            Fix64 height,
            FixedVector3 axis)
        {
            return new FixedShape
            {
                Type = FixedShapeType.Capsule,
                Center = center,
                Radius = radius,
                Height = height,
                Axis = axis
            };
        }

        public FixedShape Normalized()
        {
            var result = DeepCopy();
            result.Size = new FixedVector3(
                Fix64.Abs(Size.X),
                Fix64.Abs(Size.Y),
                Fix64.Abs(Size.Z));
            result.Radius = Fix64.Abs(Radius);

            if (result.Type == FixedShapeType.Capsule)
            {
                var diameter = result.Radius * (Fix64)2;
                var height = Fix64.Abs(Height);
                result.Height = height < diameter ? diameter : height;
                result.Axis = Axis.LengthSquared == Fix64.Zero ? FixedVector3.UnitY : Axis.Normalized;
            }

            return result;
        }

        public void GetCapsuleSegment(out FixedVector3 start, out FixedVector3 end)
        {
            var halfSegment = (Height - Radius * (Fix64)2) / (Fix64)2;
            var offset = Axis * halfSegment;
            start = Center - offset;
            end = Center + offset;
        }

        public FixedShape DeepCopy()
        {
            return new FixedShape
            {
                Type = Type,
                Center = Center,
                Size = Size,
                Axis = Axis,
                RadiusRaw = RadiusRaw,
                HeightRaw = HeightRaw
            };
        }
    }

    /// <summary>
    /// All colliders belonging to one item. Shapes are stored in world space so
    /// a single component can represent a hierarchy of baked child colliders.
    /// Moving baked content requires rebaking or explicitly transforming these shapes.
    /// </summary>
    [Serializable]
    [DeterministicState]
    public sealed class ShapeComponent : IComponent
    {
        public List<FixedShape> Shapes = new List<FixedShape>();

        public ShapeComponent DeepCopy()
        {
            var copy = new ShapeComponent();
            if (Shapes == null)
            {
                return copy;
            }

            foreach (var shape in Shapes)
            {
                if (shape != null)
                {
                    copy.Shapes.Add(shape.DeepCopy());
                }
            }

            return copy;
        }
    }
}
