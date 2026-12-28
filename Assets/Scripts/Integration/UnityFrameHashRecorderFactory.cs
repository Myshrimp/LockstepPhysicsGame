using System;
using System.IO;
using ECSLock.Lockstep;
using UnityEngine;

namespace ECSLock.Integration
{
    /// <summary>
    /// Resolves the configured directory below Application.persistentDataPath
    /// unless an absolute directory is supplied.
    /// </summary>
    public static class UnityFrameHashRecorderFactory
    {
        public static FrameHashRecorder Create(
            LockstepEngine engine,
            string endpoint,
            string runId)
        {
            if (engine == null)
            {
                throw new ArgumentNullException(nameof(engine));
            }

            var settings = engine.Configuration.HashRecording;
            if (!settings.Enabled)
            {
                return null;
            }

            var directory = Path.IsPathRooted(settings.OutputDirectory)
                ? settings.OutputDirectory
                : Path.Combine(Application.persistentDataPath, settings.OutputDirectory);
            var path = Path.Combine(directory, FrameHashRecorder.CreateFileName(endpoint, runId));
            return new FrameHashRecorder(engine, endpoint, runId, path, settings);
        }
    }
}
