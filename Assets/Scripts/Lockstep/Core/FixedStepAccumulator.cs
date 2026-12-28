using System;
using FixMath.NET;

namespace ECSLock.Lockstep
{
    /// <summary>
    /// Fixed-step clock used by the presentation loop. Unity time is converted
    /// to Fix64 at this boundary and never used by game systems.
    /// </summary>
    public sealed class FixedStepAccumulator
    {
        private readonly LockstepConfiguration _configuration;
        private Fix64 _accumulator;

        public Fix64 AccumulatedTime => _accumulator;
        public Fix64 DroppedTime { get; private set; }

        public FixedStepAccumulator(LockstepConfiguration configuration)
        {
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
            _configuration.Validate();
        }

        public int Advance(
            Fix64 elapsedTime,
            LockstepEngine engine,
            Action beforeFrame = null)
        {
            if (engine == null)
            {
                throw new ArgumentNullException(nameof(engine));
            }

            if (elapsedTime < Fix64.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(elapsedTime));
            }

            _accumulator += elapsedTime;
            var steps = 0;
            while (_accumulator >= engine.DeltaTime && steps < _configuration.MaxStepsPerAdvance)
            {
                // Input submission belongs immediately before its corresponding
                // simulation step, including every catch-up step in one render frame.
                beforeFrame?.Invoke();
                engine.AdvanceOneFrame();
                _accumulator -= engine.DeltaTime;
                steps++;
            }

            if (_accumulator >= engine.DeltaTime)
            {
                var excess = _accumulator - _accumulator % engine.DeltaTime;
                DroppedTime += excess;
                _accumulator -= excess;
            }

            return steps;
        }

        public void Reset()
        {
            _accumulator = Fix64.Zero;
            DroppedTime = Fix64.Zero;
        }
    }
}
