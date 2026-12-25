using System.Text;

namespace AudioSeparator.Mobile.Services;

public sealed record AudioEditSegment(string FilePath, TimeSpan StartTime, TimeSpan EndTime, bool IsSilenced = false, int VolumePercent = 100);

public sealed class MobileAudioEditorService
{
    private const int OutputSampleRate = 44100;
    private const int BufferFrames = 16_384;

    public TimeSpan GetDuration(string path)
    {
        using var reader = PcmWaveReader.Open(path);
        return TimeSpan.FromSeconds(reader.FrameCount / (double)reader.SampleRate);
    }

    public float[] GetWaveformPeaks(string path, int bucketCount = 700)
    {
        using var reader = PcmWaveReader.Open(path);
        return reader.GetWaveformPeaks(bucketCount);
    }

    public Task<string> JoinSegmentsAsync(IReadOnlyList<AudioEditSegment> segments, CancellationToken cancellationToken, bool isPreview = false)
    {
        return Task.Run(() => JoinSegments(segments, cancellationToken, isPreview), cancellationToken);
    }

    private static string JoinSegments(IReadOnlyList<AudioEditSegment> segments, CancellationToken cancellationToken, bool isPreview)
    {
        if (segments.Count == 0)
        {
            throw new InvalidOperationException("Adicione pelo menos um trecho de áudio.");
        }
        if (segments.Any(segment => segment.VolumePercent is < 0 or > 100))
        {
            throw new InvalidOperationException("O volume de cada trecho deve estar entre 0 e 100%.");
        }

        var totalDuration = segments.Aggregate(TimeSpan.Zero, (total, segment) => total + segment.EndTime - segment.StartTime);
        if (totalDuration <= TimeSpan.Zero || totalDuration > TimeSpan.FromHours(2))
        {
            throw new InvalidOperationException("A duração total do repertório deve ser maior que zero e não ultrapassar 2 horas.");
        }

        var outputDirectory = isPreview
            ? Path.Combine(FileSystem.CacheDirectory, "audio-editor", "previews")
            : Path.Combine(FileSystem.AppDataDirectory, "audio-editor", "exports");
        Directory.CreateDirectory(outputDirectory);
        var outputPath = Path.Combine(outputDirectory, $"repertorio-{Guid.NewGuid():N}.wav");
        try
        {
            using var output = new FileStream(outputPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            using var writer = new BinaryWriter(output, Encoding.ASCII, leaveOpen: true);
            WriteHeader(writer, 0);
            long totalFrames = 0;
            var samples = new short[BufferFrames * 2];

            foreach (var segment in segments)
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var reader = PcmWaveReader.Open(segment.FilePath);
                if (segment.StartTime < TimeSpan.Zero || segment.EndTime <= segment.StartTime || segment.EndTime > reader.Duration)
                {
                    throw new InvalidOperationException($"Confira o início e o fim do trecho {Path.GetFileName(segment.FilePath)}.");
                }

                var sourceStartFrame = (long)Math.Round(segment.StartTime.TotalSeconds * reader.SampleRate);
                var outputFrames = (long)Math.Round((segment.EndTime - segment.StartTime).TotalSeconds * OutputSampleRate);
                var writtenFrames = 0L;
                while (writtenFrames < outputFrames)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var frameCount = (int)Math.Min(BufferFrames, outputFrames - writtenFrames);
                    if (segment.IsSilenced)
                    {
                        Array.Clear(samples, 0, frameCount * 2);
                    }
                    else
                    {
                        reader.ReadResampledStereo(sourceStartFrame, writtenFrames, frameCount, samples);
                        if (segment.VolumePercent < 100)
                        {
                            var gain = segment.VolumePercent / 100f;
                            for (var index = 0; index < frameCount * 2; index++)
                            {
                                samples[index] = (short)Math.Round(samples[index] * gain);
                            }
                        }
                    }
                    for (var index = 0; index < frameCount * 2; index++)
                    {
                        writer.Write(samples[index]);
                    }
                    writtenFrames += frameCount;
                    totalFrames += frameCount;
                }
            }

            var dataLength = checked(totalFrames * 2 * sizeof(short));
            if (dataLength > uint.MaxValue - 36L)
            {
                throw new InvalidDataException("O WAV final excede o limite de tamanho do formato WAV padrão.");
            }
            writer.Flush();
            output.Position = 0;
            WriteHeader(writer, dataLength);
            writer.Flush();
            return outputPath;
        }
        catch
        {
            if (File.Exists(outputPath))
            {
                File.Delete(outputPath);
            }
            throw;
        }
    }

    private static void WriteHeader(BinaryWriter writer, long dataLength)
    {
        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(checked((uint)(36 + dataLength)));
        writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        writer.Write(16);
        writer.Write((ushort)1);
        writer.Write((ushort)2);
        writer.Write(OutputSampleRate);
        writer.Write(OutputSampleRate * 2 * sizeof(short));
        writer.Write((ushort)(2 * sizeof(short)));
        writer.Write((ushort)16);
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(checked((uint)dataLength));
    }

    private sealed class PcmWaveReader : IDisposable
    {
        private readonly FileStream _stream;
        private readonly BinaryReader _reader;
        private readonly long _dataOffset;
        private readonly int _channels;
        private readonly int _bitsPerSample;

        public int SampleRate { get; }
        public long FrameCount { get; }
        public TimeSpan Duration => TimeSpan.FromSeconds(FrameCount / (double)SampleRate);

        private PcmWaveReader(FileStream stream, BinaryReader reader, long dataOffset, uint dataLength, int sampleRate, int channels, int bitsPerSample)
        {
            _stream = stream;
            _reader = reader;
            _dataOffset = dataOffset;
            SampleRate = sampleRate;
            _channels = channels;
            _bitsPerSample = bitsPerSample;
            FrameCount = dataLength / (uint)(channels * bitsPerSample / 8);
        }

        public static PcmWaveReader Open(string path)
        {
            var stream = File.OpenRead(path);
            var reader = new BinaryReader(stream, Encoding.ASCII, leaveOpen: true);
            try
            {
                if (new string(reader.ReadChars(4)) != "RIFF")
                {
                    throw new InvalidDataException("O editor mobile aceita WAV PCM. Converta o arquivo para WAV antes de editar.");
                }
                reader.ReadUInt32();
                if (new string(reader.ReadChars(4)) != "WAVE")
                {
                    throw new InvalidDataException("O cabeçalho WAV é inválido.");
                }

                ushort format = 0;
                ushort channels = 0;
                ushort bitsPerSample = 0;
                var sampleRate = 0;
                long dataOffset = -1;
                uint dataLength = 0;
                while (stream.Position + 8 <= stream.Length)
                {
                    var chunkName = new string(reader.ReadChars(4));
                    var chunkLength = reader.ReadUInt32();
                    var chunkEnd = stream.Position + chunkLength;
                    if (chunkEnd > stream.Length)
                    {
                        throw new InvalidDataException("O arquivo WAV está incompleto.");
                    }
                    if (chunkName == "fmt ")
                    {
                        if (chunkLength < 16)
                        {
                            throw new InvalidDataException("O formato WAV está inválido.");
                        }
                        format = reader.ReadUInt16();
                        channels = reader.ReadUInt16();
                        sampleRate = reader.ReadInt32();
                        stream.Position += 6;
                        bitsPerSample = reader.ReadUInt16();
                    }
                    else if (chunkName == "data")
                    {
                        dataOffset = stream.Position;
                        dataLength = chunkLength;
                    }
                    stream.Position = chunkEnd + (chunkLength & 1);
                }

                var blockAlignment = channels * bitsPerSample / 8;
                if (format != 1 || channels is < 1 or > 2 || bitsPerSample is not (8 or 16) || sampleRate is < 8000 or > 96000 || dataOffset < 0 || blockAlignment == 0 || dataLength % blockAlignment != 0)
                {
                    throw new InvalidDataException("Use WAV PCM mono/estéreo, 8/16 bits e taxa de amostragem de 8 a 96 kHz.");
                }
                return new PcmWaveReader(stream, reader, dataOffset, dataLength, sampleRate, channels, bitsPerSample);
            }
            catch
            {
                reader.Dispose();
                stream.Dispose();
                throw;
            }
        }

        public float[] GetWaveformPeaks(int bucketCount)
        {
            if (bucketCount <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(bucketCount));
            }

            var peaks = new float[bucketCount];
            if (FrameCount == 0) return peaks;
            var bytesPerSample = _bitsPerSample / 8;
            var bytesPerFrame = _channels * bytesPerSample;
            var sampleBytes = new byte[bytesPerFrame];
            for (var bucket = 0; bucket < bucketCount; bucket++)
            {
                var startFrame = (long)bucket * FrameCount / bucketCount;
                var endFrame = (long)(bucket + 1) * FrameCount / bucketCount;
                var framesInBucket = Math.Max(1, endFrame - startFrame);
                var sampleCount = (int)Math.Min(16, framesInBucket);
                for (var sample = 0; sample < sampleCount; sample++)
                {
                    var frame = startFrame + (sampleCount == 1 ? framesInBucket / 2 : (long)sample * (framesInBucket - 1) / (sampleCount - 1));
                    _stream.Position = _dataOffset + frame * bytesPerFrame;
                    _stream.ReadExactly(sampleBytes);
                    for (var channel = 0; channel < _channels; channel++)
                    {
                        var amplitude = Math.Abs((long)ReadSample(sampleBytes, 0, channel, bytesPerSample));
                        peaks[bucket] = Math.Max(peaks[bucket], amplitude / 32768f);
                    }
                }
            }

            return peaks;
        }

        public void ReadResampledStereo(long sourceStartFrame, long outputStartFrame, int outputFrameCount, short[] destination)
        {
            var sourceFramesPerOutput = SampleRate / (double)OutputSampleRate;
            var firstSourceFrame = Math.Min(FrameCount - 1, sourceStartFrame + (long)Math.Floor(outputStartFrame * sourceFramesPerOutput));
            var lastSourcePosition = sourceStartFrame + (outputStartFrame + outputFrameCount - 1d) * sourceFramesPerOutput;
            var lastSourceFrame = Math.Min(FrameCount - 1, (long)Math.Ceiling(lastSourcePosition));
            var sourceFrameCount = checked((int)(lastSourceFrame - firstSourceFrame + 1));
            var bytesPerSample = _bitsPerSample / 8;
            var bytes = new byte[checked(sourceFrameCount * _channels * bytesPerSample)];
            _stream.Position = _dataOffset + firstSourceFrame * _channels * bytesPerSample;
            _stream.ReadExactly(bytes);

            for (var outputFrame = 0; outputFrame < outputFrameCount; outputFrame++)
            {
                var sourcePosition = sourceStartFrame + (outputStartFrame + outputFrame) * sourceFramesPerOutput;
                var lowerFrame = Math.Min((long)Math.Floor(sourcePosition), FrameCount - 1);
                var upperFrame = Math.Min(lowerFrame + 1, FrameCount - 1);
                var fraction = (float)(sourcePosition - lowerFrame);
                var left0 = ReadSample(bytes, checked((int)(lowerFrame - firstSourceFrame)), 0, bytesPerSample);
                var left1 = ReadSample(bytes, checked((int)(upperFrame - firstSourceFrame)), 0, bytesPerSample);
                var right0 = _channels == 1 ? left0 : ReadSample(bytes, checked((int)(lowerFrame - firstSourceFrame)), 1, bytesPerSample);
                var right1 = _channels == 1 ? left1 : ReadSample(bytes, checked((int)(upperFrame - firstSourceFrame)), 1, bytesPerSample);
                destination[outputFrame * 2] = (short)Math.Clamp((int)MathF.Round(left0 + (left1 - left0) * fraction), short.MinValue, short.MaxValue);
                destination[outputFrame * 2 + 1] = (short)Math.Clamp((int)MathF.Round(right0 + (right1 - right0) * fraction), short.MinValue, short.MaxValue);
            }
        }

        private int ReadSample(byte[] bytes, int frame, int channel, int bytesPerSample)
        {
            var index = (frame * _channels + channel) * bytesPerSample;
            return bytesPerSample == 2 ? BitConverter.ToInt16(bytes, index) : (bytes[index] - 128) << 8;
        }

        public void Dispose()
        {
            _reader.Dispose();
            _stream.Dispose();
        }
    }
}
