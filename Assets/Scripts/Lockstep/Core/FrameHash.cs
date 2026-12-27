using System;
using System.Globalization;
using System.Text;

namespace ECSLock.Lockstep
{
    public struct FrameHash : IEquatable<FrameHash>
    {
        public long Frame { get; }
        public ulong Value { get; }

        public FrameHash(long frame, ulong value)
        {
            Frame = frame;
            Value = value;
        }

        public string Hex => Value.ToString("x16", CultureInfo.InvariantCulture);

        public bool Equals(FrameHash other)
        {
            return Frame == other.Frame && Value == other.Value;
        }

        public override bool Equals(object obj)
        {
            return obj is FrameHash other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return (Frame.GetHashCode() * 397) ^ Value.GetHashCode();
            }
        }

        public override string ToString()
        {
            var builder = new StringBuilder();
            builder.Append(Frame.ToString(CultureInfo.InvariantCulture));
            builder.Append(':');
            builder.Append(Hex);
            return builder.ToString();
        }
    }

    public enum HashVerificationResult
    {
        Match,
        Mismatch,
        UnknownFrame
    }

    public sealed class HashMismatchEventArgs : EventArgs
    {
        public FrameHash Local { get; }
        public FrameHash Remote { get; }

        public HashMismatchEventArgs(FrameHash local, FrameHash remote)
        {
            Local = local;
            Remote = remote;
        }
    }

    public sealed class RollbackEventArgs : EventArgs
    {
        public long FromFrame { get; }
        public long ToFrame { get; }

        public RollbackEventArgs(long fromFrame, long toFrame)
        {
            FromFrame = fromFrame;
            ToFrame = toFrame;
        }
    }

    public sealed class FrameExecutedEventArgs : EventArgs
    {
        public long Frame { get; }
        public bool IsReplay { get; }

        public FrameExecutedEventArgs(long frame, bool isReplay)
        {
            Frame = frame;
            IsReplay = isReplay;
        }
    }
}
