using System;
using Entitas;
using FixMath.NET;

namespace ECSLock.Lockstep
{
    public sealed class LockstepFrameContext
    {
        public Context<Entity> World { get; }
        public long Frame { get; }
        public Fix64 DeltaTime { get; }

        public LockstepFrameContext(Context<Entity> world, long frame, Fix64 deltaTime)
        {
            World = world ?? throw new ArgumentNullException(nameof(world));
            Frame = frame;
            DeltaTime = deltaTime;
        }
    }

    public sealed class LockstepCommandContext
    {
        public Context<Entity> World { get; }
        public long Frame { get; }
        public int PlayerId { get; }
        public uint Sequence { get; }
        public Fix64 DeltaTime { get; }

        public LockstepCommandContext(
            Context<Entity> world,
            long frame,
            int playerId,
            uint sequence,
            Fix64 deltaTime)
        {
            World = world ?? throw new ArgumentNullException(nameof(world));
            Frame = frame;
            PlayerId = playerId;
            Sequence = sequence;
            DeltaTime = deltaTime;
        }

        public Entity FindEntity(int creationIndex)
        {
            return World.FindEntity(creationIndex);
        }
    }
}
