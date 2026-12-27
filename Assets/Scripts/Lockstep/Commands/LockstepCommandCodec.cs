using System;

namespace ECSLock.Lockstep
{
    public sealed class LockstepCommandPacket
    {
        public int ProtocolVersion { get; }
        public int PlayerId { get; }
        public uint Sequence { get; }
        public long TargetFrame { get; }
        public string CommandName { get; }
        public byte[] Payload { get; }

        public LockstepCommandPacket(
            int protocolVersion,
            int playerId,
            uint sequence,
            long targetFrame,
            string commandName,
            byte[] payload)
        {
            ProtocolVersion = protocolVersion;
            PlayerId = playerId;
            Sequence = sequence;
            TargetFrame = targetFrame;
            CommandName = commandName ?? throw new ArgumentNullException(nameof(commandName));
            Payload = payload ?? throw new ArgumentNullException(nameof(payload));
        }
    }

    public sealed class LockstepCommandEnvelope
    {
        public int PlayerId { get; }
        public uint Sequence { get; }
        public long TargetFrame { get; }
        public string CommandName { get; }
        public ILockstepCommand Command { get; }
        internal byte[] Payload { get; }

        internal LockstepCommandEnvelope(
            int playerId,
            uint sequence,
            long targetFrame,
            string commandName,
            ILockstepCommand command,
            byte[] payload)
        {
            PlayerId = playerId;
            Sequence = sequence;
            TargetFrame = targetFrame;
            CommandName = commandName;
            Command = command;
            Payload = payload;
        }

        public LockstepCommandPacket ToPacket(int protocolVersion)
        {
            return new LockstepCommandPacket(
                protocolVersion,
                PlayerId,
                Sequence,
                TargetFrame,
                CommandName,
                (byte[])Payload.Clone());
        }
    }

    public sealed class LockstepCommandCodec
    {
        private readonly LockstepCommandRegistry _registry;

        public LockstepCommandCodec(LockstepCommandRegistry registry)
        {
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        }

        internal LockstepCommandEnvelope CreateEnvelope(
            int playerId,
            uint sequence,
            long targetFrame,
            ILockstepCommand command)
        {
            if (command == null)
            {
                throw new ArgumentNullException(nameof(command));
            }

            var type = command.GetType();
            var name = _registry.GetName(type);
            var payload = DeterministicBinarySerializer.Serialize(command, false);
            return new LockstepCommandEnvelope(playerId, sequence, targetFrame, name, command, payload);
        }

        public LockstepCommandPacket Serialize(
            LockstepCommandEnvelope envelope,
            int protocolVersion)
        {
            if (envelope == null)
            {
                throw new ArgumentNullException(nameof(envelope));
            }

            return envelope.ToPacket(protocolVersion);
        }

        public LockstepCommandEnvelope Deserialize(
            LockstepCommandPacket packet,
            int expectedProtocolVersion)
        {
            if (packet == null)
            {
                throw new ArgumentNullException(nameof(packet));
            }

            if (packet.ProtocolVersion != expectedProtocolVersion)
            {
                throw new InvalidOperationException(
                    "Protocol mismatch. Expected " + expectedProtocolVersion + ", received " + packet.ProtocolVersion + ".");
            }

            var type = _registry.GetType(packet.CommandName);
            var command = (ILockstepCommand)DeterministicBinarySerializer.Deserialize(
                packet.Payload,
                type,
                null,
                false);
            return new LockstepCommandEnvelope(
                packet.PlayerId,
                packet.Sequence,
                packet.TargetFrame,
                packet.CommandName,
                command,
                (byte[])packet.Payload.Clone());
        }
    }

    /// <summary>
    /// Implemented by FishNet or another transport in the integration layer.
    /// Received packets are authoritative input; local packets are not echoed back.
    /// </summary>
    public interface ILockstepCommandTransport : IDisposable
    {
        event Action<LockstepCommandPacket> Received;

        void Send(LockstepCommandPacket packet);
    }
}
