using System.IO;
using System.Runtime.Serialization;

namespace ECSLock.Lockstep
{
    [DataContract]
    public sealed class HashRecordingConfiguration
    {
        [DataMember]
        public bool Enabled { get; set; }

        [DataMember]
        public string OutputDirectory { get; set; }

        [DataMember]
        public int FlushIntervalFrames { get; set; }

        [DataMember]
        public bool IncludeInitialFrame { get; set; }

        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(OutputDirectory))
            {
                throw new InvalidDataException("HashRecording.OutputDirectory cannot be empty.");
            }

            if (FlushIntervalFrames <= 0)
            {
                throw new InvalidDataException("HashRecording.FlushIntervalFrames must be greater than zero.");
            }
        }
    }
}
