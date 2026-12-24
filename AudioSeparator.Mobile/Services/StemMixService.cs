using System.Text;
using AudioSeparator.Mobile.Models;

namespace AudioSeparator.Mobile.Services;

public sealed class StemMixService
{
    private const int BufferFrames = 16_384;

    public Task<string> MixAsync(SeparationResult result, IReadOnlySet<string> excludedStemNames, CancellationToken cancellationToken)
    {
        return Task.Run(() => Mix(result, excludedStemNames, cancellationToken), cancellationToken);
    }

    private static string Mix(SeparationResult result, IReadOnlySet<string> excludedStemNames, CancellationToken cancellationToken)
    {
        var includedStems = result.Stems
            .Where(stem => !excludedStemNames.Contains(stem.Name))
            .ToArray();
        if (includedStems.Length == 0)
        {
            throw new InvalidOperationException("Mantenha pelo menos uma faixa para exportar a mixagem.");
        }

        var outputDirectory = Path.GetDirectoryName(includedStems[0].FilePath)
            ?? throw new InvalidDataException("A pasta das faixas não foi encontrada.");
        var outputPath = Path.Combine(outputDirectory, "mixagem-personalizada.wav");
        var readers = new List<PcmStemReader>();
        try
        {
            foreach (var stem in includedStems)
            {
                readers.Add(PcmStemReader.Open(stem.FilePath));
            }

            var first = readers[0];
            if (first.SampleRate != result.SampleRate || first.Channels != 2 || first.BitsPerSample != 16 || first.FrameCount != result.SampleCount)
            {
                throw new InvalidDataException("Uma faixa separada tem formato ou duração incompatível.");
            }
            foreach (var reader in readers.Skip(1))
            {
                if (reader.SampleRate != first.SampleRate || reader.Channels != first.Channels || reader.BitsPerSample != first.BitsPerSample || reader.FrameCount != first.FrameCount)
                {
                    throw new InvalidDataException("As faixas separadas não têm o mesmo formato e duração.");
                }
            }

            using var output = File.Create(outputPath);
            using var writer = new BinaryWriter(output, Encoding.ASCII, leaveOpen: true);
            WriteHeader(writer, first.SampleRate, first.Channels, first.FrameCount);
            var samplesPerBuffer = BufferFrames * first.Channels;
            var sum = new long[samplesPerBuffer];
            var mixed = new short[samplesPerBuffer];
            var buffers = readers.Select(_ => new short[samplesPerBuffer]).ToArray();
            var remainingFrames = first.FrameCount;
            while (remainingFrames > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var frameCount = (int)Math.Min(BufferFrames, remainingFrames);
                var sampleCount = frameCount * first.Channels;
                Array.Clear(sum, 0, sampleCount);
                for (var readerIndex = 0; readerIndex < readers.Count; readerIndex++)
                {
                    readers[readerIndex].ReadSamples(buffers[readerIndex], sampleCount);
                    for (var sampleIndex = 0; sampleIndex < sampleCount; sampleIndex++)
                    {
                        sum[sampleIndex] += buffers[readerIndex][sampleIndex];
                    }
                }
                for (var sampleIndex = 0; sampleIndex < sampleCount; sampleIndex++)
                {
                    var normalized = (int)Math.Round(sum[sampleIndex] / (double)readers.Count);
                    mixed[sampleIndex] = (short)Math.Clamp(normalized, short.MinValue, short.MaxValue);
                }
                foreach (var sample in mixed.AsSpan(0, sampleCount))
                {
                    writer.Write(sample);
                }
                remainingFrames -= frameCount;
            }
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
        finally
        {
            foreach (var reader in readers)
            {
                reader.Dispose();
            }
        }
    }

    private static void WriteHeader(BinaryWriter writer, int sampleRate, int channels, long frameCount)
    {
        var dataLength = checked((int)(frameCount * channels * sizeof(short)));
        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(checked(36 + dataLength));
        writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        writer.Write(16);
        writer.Write((ushort)1);
        writer.Write((ushort)channels);
        writer.Write(sampleRate);
        writer.Write(sampleRate * channels * sizeof(short));
        writer.Write((ushort)(channels * sizeof(short)));
        writer.Write((ushort)16);
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(dataLength);
    }

    private sealed class PcmStemReader : IDisposable
    {
        private readonly FileStream _stream;
        private readonly BinaryReader _reader;

        public int SampleRate { get; private set; }
        public int Channels { get; private set; }
        public int BitsPerSample { get; private set; }
        public long FrameCount { get; private set; }

        private PcmStemReader(FileStream stream, BinaryReader reader)
        {
            _stream = stream;
            _reader = reader;
        }

        public static PcmStemReader Open(string path)
        {
            var stream = File.OpenRead(path);
            var reader = new BinaryReader(stream, Encoding.ASCII, leaveOpen: true);
            var result = new PcmStemReader(stream, reader);
            try
            {
                if (new string(reader.ReadChars(4)) != "RIFF")
                {
                    throw new InvalidDataException("A faixa separada não é um WAV válido.");
                }
                reader.ReadUInt32();
                if (new string(reader.ReadChars(4)) != "WAVE")
                {
                    throw new InvalidDataException("O cabeçalho da faixa separada é inválido.");
                }

                ushort audioFormat = 0;
                uint dataLength = 0;
                long dataOffset = -1;
                var hasData = false;
                while (stream.Position + 8 <= stream.Length)
                {
                    var chunkName = new string(reader.ReadChars(4));
                    var chunkLength = reader.ReadUInt32();
                    var chunkEnd = stream.Position + chunkLength;
                    if (chunkEnd > stream.Length)
                    {
                        throw new InvalidDataException("A faixa separada está incompleta.");
                    }
                    if (chunkName == "fmt ")
                    {
                        if (chunkLength < 16)
                        {
                            throw new InvalidDataException("O formato da faixa separada é inválido.");
                        }
                        audioFormat = reader.ReadUInt16();
                        result.Channels = reader.ReadUInt16();
                        result.SampleRate = reader.ReadInt32();
                        stream.Position += 6;
                        result.BitsPerSample = reader.ReadUInt16();
                    }
                    else if (chunkName == "data")
                    {
                        dataOffset = stream.Position;
                        dataLength = chunkLength;
                        hasData = true;
                    }
                    stream.Position = chunkEnd + (chunkLength & 1);
                }

                var blockAlignment = result.Channels * result.BitsPerSample / 8;
                if (audioFormat != 1 || result.Channels is < 1 or > 2 || result.BitsPerSample != 16 || result.SampleRate < 8000 || result.SampleRate > 96000 || !hasData || dataOffset < 0 || blockAlignment == 0 || dataLength % blockAlignment != 0)
                {
                    throw new InvalidDataException("Use as faixas WAV PCM de 16 bits geradas pelo aplicativo.");
                }
                result.FrameCount = dataLength / blockAlignment;
                stream.Position = dataOffset;
                return result;
            }
            catch
            {
                result.Dispose();
                throw;
            }
        }

        public void ReadSamples(short[] destination, int sampleCount)
        {
            for (var index = 0; index < sampleCount; index++)
            {
                destination[index] = _reader.ReadInt16();
            }
        }

        public void Dispose()
        {
            _reader.Dispose();
            _stream.Dispose();
        }
    }
}
