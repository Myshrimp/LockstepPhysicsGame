using System;
using System.Collections.Generic;
using System.Linq;

namespace ECSLock.Lockstep
{
    public sealed class FrameHashComparisonFrame
    {
        public long Frame { get; }
        public IReadOnlyList<string> Hashes { get; }
        public bool IsMatch { get; }

        public FrameHashComparisonFrame(long frame, IEnumerable<string> hashes)
        {
            Frame = frame;
            Hashes = hashes.ToArray();
            var first = Hashes.FirstOrDefault();
            IsMatch = first != null && Hashes.All(hash => string.Equals(first, hash, StringComparison.OrdinalIgnoreCase));
        }
    }

    public sealed class FrameHashComparisonReport
    {
        public IReadOnlyList<string> Endpoints { get; }
        public IReadOnlyList<string> MetadataIssues { get; }
        public IReadOnlyList<FrameHashComparisonFrame> Frames { get; }
        public FrameHashComparisonFrame FirstDivergence { get; }
        public bool AreEqual => MetadataIssues.Count == 0 && FirstDivergence == null;

        public FrameHashComparisonReport(
            IEnumerable<string> endpoints,
            IEnumerable<string> metadataIssues,
            IEnumerable<FrameHashComparisonFrame> frames)
        {
            Endpoints = endpoints.ToArray();
            MetadataIssues = metadataIssues.ToArray();
            Frames = frames.ToArray();
            FirstDivergence = Frames.FirstOrDefault(frame => !frame.IsMatch);
        }
    }

    public static class FrameHashComparer
    {
        public static FrameHashComparisonReport Compare(params FrameHashLog[] logs)
        {
            if (logs == null || logs.Length < 2)
            {
                throw new ArgumentException("At least two hash logs are required.", nameof(logs));
            }

            if (logs.Any(log => log == null))
            {
                throw new ArgumentException("Hash logs cannot be null.", nameof(logs));
            }

            var endpoints = logs.Select(log => log.Header.Endpoint).ToArray();
            if (endpoints.Distinct(StringComparer.Ordinal).Count() != endpoints.Length)
            {
                throw new InvalidOperationException("Each compared hash log needs a unique endpoint name.");
            }

            var metadataIssues = CompareConfiguration(logs);
            var finalHashes = logs.Select(GetFinalHashes).ToArray();
            var allFrames = new SortedSet<long>(finalHashes.SelectMany(hashes => hashes.Keys));
            var comparisons = new List<FrameHashComparisonFrame>(allFrames.Count);
            foreach (var frame in allFrames)
            {
                comparisons.Add(new FrameHashComparisonFrame(
                    frame,
                    finalHashes.Select(hashes => hashes.TryGetValue(frame, out var hash) ? hash : null)));
            }

            return new FrameHashComparisonReport(endpoints, metadataIssues, comparisons);
        }

        private static Dictionary<long, string> GetFinalHashes(FrameHashLog log)
        {
            var result = new Dictionary<long, string>();
            foreach (var frame in log.Frames)
            {
                result[frame.Frame] = frame.Hash;
            }

            return result;
        }

        private static List<string> CompareConfiguration(IReadOnlyList<FrameHashLog> logs)
        {
            var issues = new List<string>();
            CompareValues(logs, issues, "ProtocolVersion", configuration => configuration.ProtocolVersion.ToString());
            CompareValues(logs, issues, "SimulationHz", configuration => configuration.SimulationHz.ToString());
            CompareValues(logs, issues, "InputDelayFrames", configuration => configuration.InputDelayFrames.ToString());
            CompareValues(logs, issues, "MaxRollbackFrames", configuration => configuration.MaxRollbackFrames.ToString());
            CompareValues(logs, issues, "MaxCommandsPerFramePerPlayer", configuration => configuration.MaxCommandsPerFramePerPlayer.ToString());
            CompareValues(logs, issues, "MaxFutureFrameLead", configuration => configuration.MaxFutureFrameLead.ToString());
            CompareValues(logs, issues, "HashIntervalFrames", configuration => configuration.HashIntervalFrames.ToString());
            CompareValues(logs, issues, "MaxStepsPerAdvance", configuration => configuration.MaxStepsPerAdvance.ToString());
            CompareValues(logs, issues, "CommandAssemblyNames", configuration => string.Join(",", configuration.CommandAssemblyNames ?? Array.Empty<string>()));
            return issues;
        }

        private static void CompareValues(
            IReadOnlyList<FrameHashLog> logs,
            ICollection<string> issues,
            string name,
            Func<LockstepConfiguration, string> selector)
        {
            var values = logs.Select(log => selector(log.Header.Configuration)).ToArray();
            if (values.Distinct(StringComparer.Ordinal).Count() > 1)
            {
                issues.Add(name + ": " + string.Join(" | ", values));
            }
        }
    }
}
