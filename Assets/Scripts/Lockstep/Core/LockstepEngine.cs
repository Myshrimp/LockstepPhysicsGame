using System;
using System.Collections.Generic;
using FixMath.NET;

namespace ECSLock.Lockstep
{
    /// <summary>
    /// Deterministic prediction and rollback coordinator. It has no clock, Unity,
    /// rendering, or concrete networking dependency.
    /// </summary>
    public sealed class LockstepEngine : IDisposable
    {
        private const long InitialFrame = -1;

        private readonly LockstepConfiguration _configuration;
        private readonly ILockstepSimulation _simulation;
        private readonly LockstepCommandCodec _codec;
        private readonly EntitasSnapshotSerializer _snapshotSerializer;
        private readonly SortedDictionary<long, List<LockstepCommandEnvelope>> _commands =
            new SortedDictionary<long, List<LockstepCommandEnvelope>>();
        private readonly SortedDictionary<long, DeterministicSnapshot> _snapshots =
            new SortedDictionary<long, DeterministicSnapshot>();
        private readonly SortedDictionary<long, FrameHash> _hashes =
            new SortedDictionary<long, FrameHash>();
        private ILockstepCommandTransport _transport;
        private bool _isRollingBack;

        public event Action<FrameExecutedEventArgs> FrameExecuted;
        public event Action<FrameHash> FrameHashComputed;
        public event Action<HashMismatchEventArgs> DesyncDetected;
        public event Action<RollbackEventArgs> RollbackStarted;
        public event Action<RollbackEventArgs> RollbackCompleted;
        public event Action<LockstepCommandPacket> CommandSubmitted;

        public long CurrentFrame { get; private set; } = InitialFrame;
        public int TotalRollbacks { get; private set; }
        public long LastRollbackFrameCount { get; private set; }
        public Fix64 DeltaTime => _configuration.DeltaTime;
        public long LocalTargetFrame => CurrentFrame + _configuration.InputDelayFrames + 1;
        public LockstepConfiguration Configuration => _configuration;
        public ILockstepSimulation Simulation => _simulation;

        public LockstepEngine(
            LockstepConfiguration configuration,
            ILockstepSimulation simulation,
            LockstepCommandRegistry commandRegistry,
            ILockstepCommandTransport transport = null)
        {
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
            _configuration.Validate();
            _simulation = simulation ?? throw new ArgumentNullException(nameof(simulation));
            if (commandRegistry == null)
            {
                throw new ArgumentNullException(nameof(commandRegistry));
            }

            _codec = new LockstepCommandCodec(commandRegistry);
            _snapshotSerializer = new EntitasSnapshotSerializer(_simulation.World);
            CaptureFrame(InitialFrame);
            AttachTransport(transport);
        }

        public void AdvanceOneFrame()
        {
            if (_isRollingBack)
            {
                throw new InvalidOperationException("Cannot start a new predicted frame during rollback.");
            }

            ExecuteFrame(CurrentFrame + 1, false);
            PruneHistory();
        }

        public bool SubmitLocalCommand(
            int playerId,
            uint sequence,
            long targetFrame,
            ILockstepCommand command)
        {
            var envelope = _codec.CreateEnvelope(playerId, sequence, targetFrame, command);
            return SubmitEnvelope(envelope, true);
        }

        public bool SubmitLocalCommand(
            int playerId,
            uint sequence,
            ILockstepCommand command)
        {
            return SubmitLocalCommand(playerId, sequence, LocalTargetFrame, command);
        }

        public bool SubmitRemotePacket(LockstepCommandPacket packet)
        {
            var envelope = _codec.Deserialize(packet, _configuration.ProtocolVersion);
            return SubmitEnvelope(envelope, false);
        }

        public IReadOnlyList<LockstepCommandEnvelope> GetCommandsForFrame(long frame)
        {
            return _commands.TryGetValue(frame, out var commands)
                ? commands.ToArray()
                : Array.Empty<LockstepCommandEnvelope>();
        }

        public bool TryGetFrameHash(long frame, out FrameHash hash)
        {
            return _hashes.TryGetValue(frame, out hash);
        }

        public bool ShouldExchangeHash(long frame)
        {
            return frame >= 0 && frame % _configuration.HashIntervalFrames == 0;
        }

        public HashVerificationResult VerifyRemoteHash(FrameHash remote)
        {
            if (!_hashes.TryGetValue(remote.Frame, out var local))
            {
                return HashVerificationResult.UnknownFrame;
            }

            if (local.Value == remote.Value)
            {
                return HashVerificationResult.Match;
            }

            DesyncDetected?.Invoke(new HashMismatchEventArgs(local, remote));
            return HashVerificationResult.Mismatch;
        }

        public void AttachTransport(ILockstepCommandTransport transport)
        {
            if (ReferenceEquals(_transport, transport))
            {
                return;
            }

            DetachTransport();
            _transport = transport;
            if (_transport != null)
            {
                _transport.Received += OnTransportPacket;
            }
        }

        public void DetachTransport()
        {
            if (_transport != null)
            {
                _transport.Received -= OnTransportPacket;
                _transport = null;
            }
        }

        public void Dispose()
        {
            DetachTransport();
        }

        private bool SubmitEnvelope(LockstepCommandEnvelope envelope, bool broadcast)
        {
            ValidateSubmission(envelope);
            if (!_commands.TryGetValue(envelope.TargetFrame, out var commands))
            {
                commands = new List<LockstepCommandEnvelope>();
                _commands.Add(envelope.TargetFrame, commands);
            }

            for (var i = 0; i < commands.Count; i++)
            {
                var existing = commands[i];
                if (existing.PlayerId != envelope.PlayerId || existing.Sequence != envelope.Sequence)
                {
                    continue;
                }

                if (!SameCommand(existing, envelope))
                {
                    throw new InvalidOperationException(
                        "Conflicting command identity for player " + envelope.PlayerId
                        + ", sequence " + envelope.Sequence + ".");
                }

                return false;
            }

            var playerCommandCount = 0;
            for (var i = 0; i < commands.Count; i++)
            {
                if (commands[i].PlayerId == envelope.PlayerId)
                {
                    playerCommandCount++;
                }
            }

            if (playerCommandCount >= _configuration.MaxCommandsPerFramePerPlayer)
            {
                throw new InvalidOperationException("The per-player command limit was reached for frame " + envelope.TargetFrame + ".");
            }

            commands.Add(envelope);
            commands.Sort(CompareCommands);

            if (envelope.TargetFrame <= CurrentFrame)
            {
                Rollback(envelope.TargetFrame);
            }

            if (broadcast)
            {
                var packet = envelope.ToPacket(_configuration.ProtocolVersion);
                _transport?.Send(packet);
                CommandSubmitted?.Invoke(packet);
            }

            return true;
        }

        private void ValidateSubmission(LockstepCommandEnvelope envelope)
        {
            if (envelope.PlayerId < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(envelope), "PlayerId cannot be negative.");
            }

            if (envelope.TargetFrame < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(envelope), "TargetFrame cannot be negative.");
            }

            if (envelope.TargetFrame > CurrentFrame + _configuration.MaxFutureFrameLead)
            {
                throw new InvalidOperationException("The command exceeds MaxFutureFrameLead.");
            }

            if (envelope.TargetFrame <= CurrentFrame
                && !_snapshots.ContainsKey(envelope.TargetFrame - 1))
            {
                throw new InvalidOperationException(
                    "The command is older than MaxRollbackFrames and can no longer be applied.");
            }
        }

        private void Rollback(long fromFrame)
        {
            var toFrame = CurrentFrame;
            var eventArgs = new RollbackEventArgs(fromFrame, toFrame);
            RollbackStarted?.Invoke(eventArgs);
            _isRollingBack = true;
            try
            {
                _snapshotSerializer.Restore(_snapshots[fromFrame - 1]);
                CurrentFrame = fromFrame - 1;
                for (var frame = fromFrame; frame <= toFrame; frame++)
                {
                    ExecuteFrame(frame, true);
                }

                TotalRollbacks++;
                LastRollbackFrameCount = toFrame - fromFrame + 1;
            }
            finally
            {
                _isRollingBack = false;
            }

            PruneHistory();
            RollbackCompleted?.Invoke(eventArgs);
        }

        private void ExecuteFrame(long frame, bool isReplay)
        {
            var frameContext = new LockstepFrameContext(_simulation.World, frame, DeltaTime);
            if (_commands.TryGetValue(frame, out var commands))
            {
                for (var i = 0; i < commands.Count; i++)
                {
                    var envelope = commands[i];
                    envelope.Command.Execute(new LockstepCommandContext(
                        _simulation.World,
                        frame,
                        envelope.PlayerId,
                        envelope.Sequence,
                        DeltaTime));
                }
            }

            _simulation.ExecuteFrame(frameContext);
            CurrentFrame = frame;
            CaptureFrame(frame);
            FrameExecuted?.Invoke(new FrameExecutedEventArgs(frame, isReplay));
            if (!isReplay)
            {
                FrameHashComputed?.Invoke(_hashes[frame]);
            }
        }

        private void CaptureFrame(long frame)
        {
            var snapshot = _snapshotSerializer.Capture(frame);
            _snapshots[frame] = snapshot;
            _hashes[frame] = new FrameHash(frame, DeterministicSnapshotHash.Compute(snapshot));
        }

        private void PruneHistory()
        {
            var oldestRequiredSnapshot = CurrentFrame - _configuration.MaxRollbackFrames - 1;
            RemoveFramesBefore(_snapshots, oldestRequiredSnapshot);
            RemoveFramesBefore(_hashes, oldestRequiredSnapshot);
            RemoveFramesBefore(_commands, oldestRequiredSnapshot + 1);
        }

        private static void RemoveFramesBefore<T>(SortedDictionary<long, T> values, long minimumFrame)
        {
            if (values.Count == 0)
            {
                return;
            }

            var obsolete = new List<long>();
            foreach (var frame in values.Keys)
            {
                if (frame >= minimumFrame)
                {
                    break;
                }

                obsolete.Add(frame);
            }

            for (var i = 0; i < obsolete.Count; i++)
            {
                values.Remove(obsolete[i]);
            }
        }

        private static int CompareCommands(
            LockstepCommandEnvelope a,
            LockstepCommandEnvelope b)
        {
            var player = a.PlayerId.CompareTo(b.PlayerId);
            if (player != 0)
            {
                return player;
            }

            var sequence = a.Sequence.CompareTo(b.Sequence);
            return sequence != 0
                ? sequence
                : string.CompareOrdinal(a.CommandName, b.CommandName);
        }

        private static bool SameCommand(
            LockstepCommandEnvelope a,
            LockstepCommandEnvelope b)
        {
            if (!string.Equals(a.CommandName, b.CommandName, StringComparison.Ordinal)
                || a.TargetFrame != b.TargetFrame
                || a.Payload.Length != b.Payload.Length)
            {
                return false;
            }

            for (var i = 0; i < a.Payload.Length; i++)
            {
                if (a.Payload[i] != b.Payload[i])
                {
                    return false;
                }
            }

            return true;
        }

        private void OnTransportPacket(LockstepCommandPacket packet)
        {
            SubmitRemotePacket(packet);
        }
    }
}
