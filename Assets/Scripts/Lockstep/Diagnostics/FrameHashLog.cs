using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace ECSLock.Lockstep
{
    public static class FrameHashLogFormat
    {
        public const int CurrentVersion = 1;
        public const string HeaderKind = "header";
        public const string FrameKind = "frame";
        public const string FileExtension = ".hash.jsonl";
    }

    [DataContract]
    public sealed class FrameHashLogHeader
    {
        [DataMember]
        public int FormatVersion { get; set; }

        [DataMember]
        public string Endpoint { get; set; }

        [DataMember]
        public string RunId { get; set; }

        [DataMember]
        public string CreatedUtc { get; set; }

        [DataMember]
        public LockstepConfiguration Configuration { get; set; }
    }

    [DataContract]
    public sealed class FrameHashLogFrame
    {
        [DataMember]
        public long Frame { get; set; }

        [DataMember]
        public string Hash { get; set; }

        [DataMember]
        public bool IsReplay { get; set; }

        [DataMember]
        public int RollbackIndex { get; set; }

        [DataMember]
        public long ExecutionIndex { get; set; }
    }

    [DataContract]
    internal sealed class FrameHashLogLine
    {
        [DataMember(EmitDefaultValue = false)]
        public string Kind { get; set; }

        [DataMember(EmitDefaultValue = false)]
        public FrameHashLogHeader Header { get; set; }

        [DataMember(EmitDefaultValue = false)]
        public long? Frame { get; set; }

        [DataMember(EmitDefaultValue = false)]
        public string Hash { get; set; }

        [DataMember(EmitDefaultValue = false)]
        public bool? IsReplay { get; set; }

        [DataMember(EmitDefaultValue = false)]
        public int? RollbackIndex { get; set; }

        [DataMember(EmitDefaultValue = false)]
        public long? ExecutionIndex { get; set; }

        public static FrameHashLogLine FromHeader(FrameHashLogHeader header)
        {
            return new FrameHashLogLine
            {
                Kind = FrameHashLogFormat.HeaderKind,
                Header = header
            };
        }

        public static FrameHashLogLine FromFrame(FrameHashLogFrame frame)
        {
            return new FrameHashLogLine
            {
                Kind = FrameHashLogFormat.FrameKind,
                Frame = frame.Frame,
                Hash = frame.Hash,
                IsReplay = frame.IsReplay,
                RollbackIndex = frame.RollbackIndex,
                ExecutionIndex = frame.ExecutionIndex
            };
        }
    }

    public sealed class FrameHashLog
    {
        public FrameHashLogHeader Header { get; }
        public IReadOnlyList<FrameHashLogFrame> Frames { get; }

        public FrameHashLog(FrameHashLogHeader header, IEnumerable<FrameHashLogFrame> frames)
        {
            Header = header ?? throw new ArgumentNullException(nameof(header));
            if (frames == null)
            {
                throw new ArgumentNullException(nameof(frames));
            }

            Frames = new List<FrameHashLogFrame>(frames).AsReadOnly();
        }
    }

    public static class FrameHashLogReader
    {
        public static FrameHashLog Read(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("A hash log path is required.", nameof(path));
            }

            FrameHashLogHeader header = null;
            var frames = new List<FrameHashLogFrame>();
            var previousExecutionIndex = -1L;
            var lineNumber = 0;
            foreach (var line in File.ReadLines(path, Encoding.UTF8))
            {
                lineNumber++;
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                FrameHashLogLine record;
                try
                {
                    record = FrameHashLogSerializer.Deserialize(line);
                }
                catch (Exception exception) when (exception is InvalidDataException || exception is SerializationException)
                {
                    throw new InvalidDataException("Invalid hash log line " + lineNumber + ".", exception);
                }

                if (record.Kind == FrameHashLogFormat.HeaderKind)
                {
                    if (header != null || frames.Count != 0 || record.Header == null)
                    {
                        throw new InvalidDataException("The hash log header must appear once before all frames.");
                    }

                    ValidateHeader(record.Header);
                    header = record.Header;
                    continue;
                }

                if (header == null || record.Kind != FrameHashLogFormat.FrameKind)
                {
                    throw new InvalidDataException("Unknown hash log record at line " + lineNumber + ".");
                }

                var frame = ValidateFrame(record, previousExecutionIndex);
                previousExecutionIndex = frame.ExecutionIndex;
                frames.Add(frame);
            }

            if (header == null)
            {
                throw new InvalidDataException("The hash log has no header.");
            }

            return new FrameHashLog(header, frames);
        }

        private static void ValidateHeader(FrameHashLogHeader header)
        {
            if (header.FormatVersion != FrameHashLogFormat.CurrentVersion)
            {
                throw new InvalidDataException("Unsupported hash log format version: " + header.FormatVersion + ".");
            }

            if (string.IsNullOrWhiteSpace(header.Endpoint)
                || string.IsNullOrWhiteSpace(header.RunId)
                || header.Configuration == null)
            {
                throw new InvalidDataException("The hash log header is incomplete.");
            }
        }

        private static FrameHashLogFrame ValidateFrame(
            FrameHashLogLine record,
            long previousExecutionIndex)
        {
            if (!record.Frame.HasValue
                || !record.IsReplay.HasValue
                || !record.RollbackIndex.HasValue
                || !record.ExecutionIndex.HasValue
                || string.IsNullOrWhiteSpace(record.Hash)
                || !ulong.TryParse(record.Hash, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out _))
            {
                throw new InvalidDataException("The hash log contains an incomplete frame record.");
            }

            if (record.ExecutionIndex.Value <= previousExecutionIndex)
            {
                throw new InvalidDataException("Hash log execution indices must be strictly increasing.");
            }

            return new FrameHashLogFrame
            {
                Frame = record.Frame.Value,
                Hash = record.Hash,
                IsReplay = record.IsReplay.Value,
                RollbackIndex = record.RollbackIndex.Value,
                ExecutionIndex = record.ExecutionIndex.Value
            };
        }
    }

    internal static class FrameHashLogSerializer
    {
        private static readonly DataContractJsonSerializer Serializer =
            new DataContractJsonSerializer(typeof(FrameHashLogLine));

        public static string Serialize(FrameHashLogLine line)
        {
            using (var stream = new MemoryStream())
            {
                Serializer.WriteObject(stream, line);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }

        public static FrameHashLogLine Deserialize(string json)
        {
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                return (FrameHashLogLine)Serializer.ReadObject(stream);
            }
        }
    }
}
