using System;

namespace ECSLock.Lockstep
{
    /// <summary>
    /// Presentation-side local command boundary. The engine stores each command
    /// for CurrentFrame + InputDelayFrames + 1 and supplies its own replay buffer.
    /// </summary>
    public sealed class DelayedLocalCommandDispatcher
    {
        private readonly LockstepEngine _engine;
        private readonly int _playerId;
        private uint _nextSequence = 1;

        public DelayedLocalCommandDispatcher(LockstepEngine engine, int playerId)
        {
            _engine = engine ?? throw new ArgumentNullException(nameof(engine));
            if (playerId < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(playerId));
            }

            _playerId = playerId;
        }

        public int DelayFrames => _engine.Configuration.InputDelayFrames;
        public long NextTargetFrame => _engine.LocalTargetFrame;

        /// <summary>
        /// Queues one local command and returns the simulation frame that will
        /// execute it. DelayFrames = 0 therefore targets the very next frame.
        /// </summary>
        public long Submit(ILockstepCommand command)
        {
            if (command == null)
            {
                throw new ArgumentNullException(nameof(command));
            }

            var targetFrame = NextTargetFrame;
            _engine.SubmitLocalCommand(_playerId, _nextSequence++, targetFrame, command);
            return targetFrame;
        }
    }
}
