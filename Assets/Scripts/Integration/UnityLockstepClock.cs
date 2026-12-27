using System;
using ECSLock.Lockstep;
using FixMath.NET;
using UnityEngine;

namespace ECSLock.Integration
{
    /// <summary>
    /// Optional Unity clock adapter. Create the engine in a bootstrap, then
    /// inject it here. Rendering and input remain outside the deterministic core.
    /// </summary>
    public sealed class UnityLockstepClock : MonoBehaviour
    {
        private LockstepEngine _engine;
        private FixedStepAccumulator _accumulator;

        public int LastAdvancedSteps { get; private set; }

        public void Initialize(LockstepEngine engine)
        {
            _engine = engine ?? throw new ArgumentNullException(nameof(engine));
            _accumulator = new FixedStepAccumulator(engine.Configuration);
        }

        private void Update()
        {
            if (_engine == null)
            {
                return;
            }

            // Float-to-fixed conversion happens only at the Unity boundary.
            var elapsed = (Fix64)(decimal)Time.deltaTime;
            LastAdvancedSteps = _accumulator.Advance(elapsed, _engine);
        }

        private void OnDestroy()
        {
            _engine?.Dispose();
        }
    }

    public static class UnityLockstepConfigurationLoader
    {
        public static LockstepConfiguration Load(TextAsset configurationAsset)
        {
            if (configurationAsset == null)
            {
                throw new ArgumentNullException(nameof(configurationAsset));
            }

            return LockstepConfiguration.Parse(configurationAsset.text);
        }
    }
}
