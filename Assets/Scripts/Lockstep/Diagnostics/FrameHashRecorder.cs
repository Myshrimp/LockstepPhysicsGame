using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace ECSLock.Lockstep
{
    /// <summary>
    /// Records predicted and replayed frame hashes as UTF-8 JSON Lines.
    /// The final occurrence of a frame is its latest corrected value.
    /// </summary>
    public sealed class FrameHashRecorder : IDisposable
    {
        private readonly LockstepEngine _engine;
        private readonly HashRecordingConfiguration _settings;
        private readonly FileStream _stream;
        private readonly StreamWriter _writer;
        private long _nextExecutionIndex;
        private int _recordsSinceFlush;
        private bool _disposed;

        public string OutputPath { get; }

        public FrameHashRecorder(
            LockstepEngine engine,
            string endpoint,
            string runId,
            string outputPath,
            HashRecordingConfiguration settings)
        {
            _engine = engine ?? throw new ArgumentNullException(nameof(engine));
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _settings.Validate();
            if (string.IsNullOrWhiteSpace(endpoint))
            {
                throw new ArgumentException("An endpoint name is required.", nameof(endpoint));
            }

            if (string.IsNullOrWhiteSpace(runId))
            {
                throw new ArgumentException("A run ID is required.", nameof(runId));
            }

            if (string.IsNullOrWhiteSpace(outputPath))
            {
                throw new ArgumentException("An output path is required.", nameof(outputPath));
            }

            OutputPath = Path.GetFullPath(outputPath);
            var directory = Path.GetDirectoryName(OutputPath);
            if (string.IsNullOrEmpty(directory))
            {
                throw new InvalidOperationException("The hash log output directory cannot be resolved.");
            }

            Directory.CreateDirectory(directory);
            _stream = new FileStream(OutputPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            _writer = new StreamWriter(_stream, new UTF8Encoding(false))
            {
                AutoFlush = false
            };

            try
            {
                WriteHeader(endpoint, runId);
                if (_settings.IncludeInitialFrame)
                {
                    RecordFrame(_engine.CurrentFrame, false);
                }

                _engine.FrameExecuted += OnFrameExecuted;
            }
            catch
            {
                _engine.FrameExecuted -= OnFrameExecuted;
                _writer.Dispose();
                _stream.Dispose();
                throw;
            }
        }

        public static string CreateFileName(string endpoint, string runId)
        {
            return Sanitize(endpoint) + "_" + Sanitize(runId) + FrameHashLogFormat.FileExtension;
        }

        public void Flush()
        {
            ThrowIfDisposed();
            _writer.Flush();
            _stream.Flush(true);
            _recordsSinceFlush = 0;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _engine.FrameExecuted -= OnFrameExecuted;
            _writer.Flush();
            _stream.Flush(true);
            _writer.Dispose();
            _stream.Dispose();
            _disposed = true;
        }

        private void WriteHeader(string endpoint, string runId)
        {
            var header = new FrameHashLogHeader
            {
                FormatVersion = FrameHashLogFormat.CurrentVersion,
                Endpoint = endpoint,
                RunId = runId,
                CreatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                Configuration = _engine.Configuration
            };
            Write(FrameHashLogLine.FromHeader(header));
        }

        private void OnFrameExecuted(FrameExecutedEventArgs args)
        {
            RecordFrame(args.Frame, args.IsReplay);
        }

        private void RecordFrame(long frame, bool isReplay)
        {
            if (!_engine.TryGetFrameHash(frame, out var hash))
            {
                throw new InvalidOperationException("Cannot record a hash for unknown frame " + frame + ".");
            }

            Write(FrameHashLogLine.FromFrame(new FrameHashLogFrame
            {
                Frame = frame,
                Hash = hash.Hex,
                IsReplay = isReplay,
                RollbackIndex = _engine.TotalRollbacks,
                ExecutionIndex = _nextExecutionIndex++
            }));
        }

        private void Write(FrameHashLogLine line)
        {
            ThrowIfDisposed();
            _writer.WriteLine(FrameHashLogSerializer.Serialize(line));
            _recordsSinceFlush++;
            if (_recordsSinceFlush >= _settings.FlushIntervalFrames)
            {
                Flush();
            }
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(FrameHashRecorder));
            }
        }

        private static string Sanitize(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException("File name parts cannot be empty.", nameof(value));
            }

            var invalid = Path.GetInvalidFileNameChars();
            var characters = value.Trim().ToCharArray();
            for (var i = 0; i < characters.Length; i++)
            {
                if (char.IsControl(characters[i]) || Array.IndexOf(invalid, characters[i]) >= 0)
                {
                    characters[i] = '_';
                }
            }

            return new string(characters);
        }
    }
}
