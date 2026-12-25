using System;
using System.Globalization;
using FixMath.NET;

namespace ECSLock.Physics
{
    /// <summary>
    /// Unity-serializable three-dimensional vector whose simulation values are Fix64.
    /// The public raw fields are intentional: Unity can serialize them, unlike Fix64 itself.
    /// </summary>
    [Serializable]
    public struct FixedVector3 : IEquatable<FixedVector3>
    {
        public long XRaw;
        public long YRaw;
        public long ZRaw;

        public static readonly FixedVector3 Zero = new FixedVector3(Fix64.Zero, Fix64.Zero, Fix64.Zero);
        public static readonly FixedVector3 One = new FixedVector3(Fix64.One, Fix64.One, Fix64.One);
        public static readonly FixedVector3 UnitX = new FixedVector3(Fix64.One, Fix64.Zero, Fix64.Zero);
        public static readonly FixedVector3 UnitY = new FixedVector3(Fix64.Zero, Fix64.One, Fix64.Zero);
        public static readonly FixedVector3 UnitZ = new FixedVector3(Fix64.Zero, Fix64.Zero, Fix64.One);

        public Fix64 X
        {
            get => Fix64.FromRaw(XRaw);
            set => XRaw = value.RawValue;
        }

        public Fix64 Y
        {
            get => Fix64.FromRaw(YRaw);
            set => YRaw = value.RawValue;
        }

        public Fix64 Z
        {
            get => Fix64.FromRaw(ZRaw);
            set => ZRaw = value.RawValue;
        }

        public Fix64 LengthSquared => Dot(this, this);
        public Fix64 Length => Fix64.Sqrt(LengthSquared);

        public FixedVector3 Normalized
        {
            get
            {
                var length = Length;
                return length == Fix64.Zero ? Zero : this / length;
            }
        }

        public FixedVector3(Fix64 x, Fix64 y, Fix64 z)
        {
            XRaw = x.RawValue;
            YRaw = y.RawValue;
            ZRaw = z.RawValue;
        }

        public static FixedVector3 FromRaw(long xRaw, long yRaw, long zRaw)
        {
            return new FixedVector3
            {
                XRaw = xRaw,
                YRaw = yRaw,
                ZRaw = zRaw
            };
        }

        public static FixedVector3 Min(FixedVector3 a, FixedVector3 b)
        {
            return new FixedVector3(
                a.X < b.X ? a.X : b.X,
                a.Y < b.Y ? a.Y : b.Y,
                a.Z < b.Z ? a.Z : b.Z);
        }

        public static FixedVector3 Max(FixedVector3 a, FixedVector3 b)
        {
            return new FixedVector3(
                a.X > b.X ? a.X : b.X,
                a.Y > b.Y ? a.Y : b.Y,
                a.Z > b.Z ? a.Z : b.Z);
        }

        public static FixedVector3 Clamp(FixedVector3 value, FixedVector3 min, FixedVector3 max)
        {
            return Min(Max(value, min), max);
        }

        public static Fix64 Dot(FixedVector3 a, FixedVector3 b)
        {
            return a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        }

        public static FixedVector3 Cross(FixedVector3 a, FixedVector3 b)
        {
            return new FixedVector3(
                a.Y * b.Z - a.Z * b.Y,
                a.Z * b.X - a.X * b.Z,
                a.X * b.Y - a.Y * b.X);
        }

        public static Fix64 DistanceSquared(FixedVector3 a, FixedVector3 b)
        {
            return (a - b).LengthSquared;
        }

        public static FixedVector3 operator +(FixedVector3 a, FixedVector3 b)
        {
            return new FixedVector3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        }

        public static FixedVector3 operator -(FixedVector3 a, FixedVector3 b)
        {
            return new FixedVector3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        }

        public static FixedVector3 operator -(FixedVector3 value)
        {
            return new FixedVector3(-value.X, -value.Y, -value.Z);
        }

        public static FixedVector3 operator *(FixedVector3 value, Fix64 scale)
        {
            return new FixedVector3(value.X * scale, value.Y * scale, value.Z * scale);
        }

        public static FixedVector3 operator *(Fix64 scale, FixedVector3 value)
        {
            return value * scale;
        }

        public static FixedVector3 operator /(FixedVector3 value, Fix64 divisor)
        {
            return new FixedVector3(value.X / divisor, value.Y / divisor, value.Z / divisor);
        }

        public static bool operator ==(FixedVector3 a, FixedVector3 b) => a.Equals(b);
        public static bool operator !=(FixedVector3 a, FixedVector3 b) => !a.Equals(b);

        public bool Equals(FixedVector3 other)
        {
            return XRaw == other.XRaw && YRaw == other.YRaw && ZRaw == other.ZRaw;
        }

        public override bool Equals(object obj) => obj is FixedVector3 other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                var hash = XRaw.GetHashCode();
                hash = (hash * 397) ^ YRaw.GetHashCode();
                return (hash * 397) ^ ZRaw.GetHashCode();
            }
        }

        public override string ToString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "({0}, {1}, {2})",
                (decimal)X,
                (decimal)Y,
                (decimal)Z);
        }
    }
}
