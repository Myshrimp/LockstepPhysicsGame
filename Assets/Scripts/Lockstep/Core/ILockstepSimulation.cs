using System;
using Entitas;

namespace ECSLock.Lockstep
{
    /// <summary>
    /// Owns game-system ordering. The engine owns frames, commands, snapshots and rollback.
    /// </summary>
    public interface ILockstepSimulation
    {
        Context<Entity> World { get; }

        void ExecuteFrame(LockstepFrameContext context);
    }

    /// <summary>
    /// Small adapter for composing existing Entitas IExecuteSystem instances without Unity.
    /// </summary>
    public sealed class DelegateLockstepSimulation : ILockstepSimulation
    {
        private readonly Action<LockstepFrameContext> _executeFrame;

        public Context<Entity> World { get; }

        public DelegateLockstepSimulation(
            Context<Entity> world,
            Action<LockstepFrameContext> executeFrame)
        {
            World = world ?? throw new ArgumentNullException(nameof(world));
            _executeFrame = executeFrame ?? throw new ArgumentNullException(nameof(executeFrame));
        }

        public void ExecuteFrame(LockstepFrameContext context)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            if (!ReferenceEquals(World, context.World))
            {
                throw new InvalidOperationException("The frame context belongs to a different world.");
            }

            _executeFrame(context);
        }
    }
}
