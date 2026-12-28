using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using FixMath.NET;

namespace ECSLock.Lockstep
{
    [DataContract]
    public sealed class LockstepConfiguration
    {
        [DataMember]
        public int SimulationHz { get; set; }

        [DataMember]
        public int InputDelayFrames { get; set; }

        [DataMember]
        public int MaxRollbackFrames { get; set; }

        [DataMember]
        public int MaxCommandsPerFramePerPlayer { get; set; }

        [DataMember]
        public int MaxFutureFrameLead { get; set; }

        [DataMember]
        public int HashIntervalFrames { get; set; }

        [DataMember]
        public int MaxStepsPerAdvance { get; set; }

        [DataMember]
        public int ProtocolVersion { get; set; }

        [DataMember]
        public string[] CommandAssemblyNames { get; set; }

        [DataMember]
        public HashRecordingConfiguration HashRecording { get; set; }

        public Fix64 DeltaTime => Fix64.One / (Fix64)SimulationHz;

        public static LockstepConfiguration Load(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("A configuration path is required.", nameof(path));
            }

            return Parse(File.ReadAllText(path, Encoding.UTF8));
        }

        public static LockstepConfiguration Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new ArgumentException("Configuration JSON is required.", nameof(json));
            }

            var serializer = new DataContractJsonSerializer(typeof(LockstepConfiguration));
            LockstepConfiguration configuration;
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                configuration = serializer.ReadObject(stream) as LockstepConfiguration;
            }

            if (configuration == null)
            {
                throw new InvalidDataException("The lockstep configuration is empty.");
            }

            configuration.Validate();
            return configuration;
        }

        public void Validate()
        {
            RequirePositive(SimulationHz, nameof(SimulationHz));
            RequireNonNegative(InputDelayFrames, nameof(InputDelayFrames));
            RequirePositive(MaxRollbackFrames, nameof(MaxRollbackFrames));
            RequirePositive(MaxCommandsPerFramePerPlayer, nameof(MaxCommandsPerFramePerPlayer));
            RequirePositive(MaxFutureFrameLead, nameof(MaxFutureFrameLead));
            RequirePositive(HashIntervalFrames, nameof(HashIntervalFrames));
            RequirePositive(MaxStepsPerAdvance, nameof(MaxStepsPerAdvance));
            RequirePositive(ProtocolVersion, nameof(ProtocolVersion));

            if (MaxFutureFrameLead <= InputDelayFrames)
            {
                throw new InvalidDataException("MaxFutureFrameLead must exceed InputDelayFrames.");
            }

            if (CommandAssemblyNames == null || CommandAssemblyNames.Length == 0)
            {
                throw new InvalidDataException("At least one command assembly name is required.");
            }

            for (var i = 0; i < CommandAssemblyNames.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(CommandAssemblyNames[i]))
                {
                    throw new InvalidDataException("Command assembly names cannot be empty.");
                }
            }

            if (HashRecording == null)
            {
                throw new InvalidDataException("HashRecording configuration is required.");
            }

            HashRecording.Validate();
        }

        private static void RequirePositive(int value, string name)
        {
            if (value <= 0)
            {
                throw new InvalidDataException(name + " must be greater than zero.");
            }
        }

        private static void RequireNonNegative(int value, string name)
        {
            if (value < 0)
            {
                throw new InvalidDataException(name + " cannot be negative.");
            }
        }
    }
}
