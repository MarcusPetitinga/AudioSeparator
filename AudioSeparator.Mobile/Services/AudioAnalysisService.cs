using System.Text;
using AudioSeparator.Mobile.Models;
using Whisper.net;

namespace AudioSeparator.Mobile.Services;

public sealed class AudioAnalysisService
{
    public async Task<AudioAnalysisResult> AnalyzeWavAsync(string wavPath, CancellationToken cancellationToken)
    {
        if (!File.Exists(wavPath))
        {
            throw new FileNotFoundException("O arquivo de áudio não foi encontrado.", wavPath);
        }

        var modelPath = Path.Combine(FileSystem.CacheDirectory, "ggml-tiny.bin");
        if (!File.Exists(modelPath))
        {
            var temporaryModelPath = $"{modelPath}.{Guid.NewGuid():N}.tmp";
            try
            {
                await using var modelStream = await FileSystem.OpenAppPackageFileAsync("ggml-tiny.bin");
                await using (var output = File.Create(temporaryModelPath))
                {
                    await modelStream.CopyToAsync(output, cancellationToken);
                }
                File.Move(temporaryModelPath, modelPath, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporaryModelPath))
                {
                    File.Delete(temporaryModelPath);
                }
            }
        }

        var normalizedPath = Path.Combine(FileSystem.CacheDirectory, $"normalized-{Guid.NewGuid():N}.wav");
        try
        {
            var samples = await NormalizeWavAsync(wavPath, normalizedPath, cancellationToken);
            using var factory = WhisperFactory.FromPath(modelPath);
            using var processor = factory.CreateBuilder()
                .WithLanguage("pt")
                .WithPrompt("Português brasileiro. Áudio cantado: transcreva literalmente apenas as palavras audíveis, sem completar versos ou inventar palavras.")
                .Build();
            var lyrics = new StringBuilder();
            var transcript = new List<TranscriptSegment>();
            await using (var stream = File.OpenRead(normalizedPath))
            {
                await foreach (var segment in processor.ProcessAsync(stream).WithCancellation(cancellationToken))
                {
                    lyrics.Append(segment.Text);
                    transcript.Add(new TranscriptSegment(segment.Start, segment.End, segment.Text));
                }
            }

            var chords = EstimateChords(samples);
            return new AudioAnalysisResult(lyrics.ToString().Trim(), chords, ChordSheetFormatter.Format(transcript, chords));
        }
        finally
        {
            if (File.Exists(normalizedPath))
            {
                File.Delete(normalizedPath);
            }
        }
    }

    private static async Task<float[]> NormalizeWavAsync(string inputPath, string outputPath, CancellationToken cancellationToken)
    {
        await using var source = File.OpenRead(inputPath);
        using var reader = new BinaryReader(source, Encoding.ASCII, leaveOpen: true);
        if (new string(reader.ReadChars(4)) != "RIFF")
        {
            throw new InvalidDataException("No Android, selecione um arquivo WAV PCM. Outros formatos ainda não são suportados nesta versão.");
        }
        reader.ReadUInt32();
        if (new string(reader.ReadChars(4)) != "WAVE")
        {
            throw new InvalidDataException("O arquivo WAV é inválido.");
        }

        ushort format = 0;
        ushort channels = 0;
        ushort bitsPerSample = 0;
        var sourceRate = 0;
        long dataOffset = -1;
        uint dataLength = 0;
        while (source.Position + 8 <= source.Length)
        {
            var chunk = new string(reader.ReadChars(4));
            var length = reader.ReadUInt32();
            var end = source.Position + length;
            if (end > source.Length)
            {
                throw new InvalidDataException("O arquivo WAV está incompleto.");
            }
            if (chunk == "fmt ")
            {
                format = reader.ReadUInt16();
                channels = reader.ReadUInt16();
                sourceRate = reader.ReadInt32();
                source.Position += 6;
                bitsPerSample = reader.ReadUInt16();
            }
            if (chunk == "data")
            {
                dataOffset = source.Position;
                dataLength = length;
            }
            source.Position = end + (length & 1);
        }

        if (format != 1 || (bitsPerSample != 16 && bitsPerSample != 8) || channels is < 1 or > 2 || dataOffset < 0 || dataLength > int.MaxValue || sourceRate < 8000 || sourceRate > 96000)
        {
            throw new InvalidDataException("Use WAV PCM mono/estéreo, 8/16 bits e taxa de amostragem entre 8 e 96 kHz.");
        }

        source.Position = dataOffset;
        var bytes = reader.ReadBytes((int)dataLength);
        var bytesPerSample = bitsPerSample / 8;
        var frameCount = bytes.Length / (bytesPerSample * channels);
        if (frameCount == 0 || frameCount > sourceRate * 60 * 10)
        {
            throw new InvalidDataException("O áudio precisa ter duração entre 1 amostra e 10 minutos.");
        }

        var mono = new float[frameCount];
        for (var frame = 0; frame < frameCount; frame++)
        {
            var sampleTotal = 0f;
            for (var channel = 0; channel < channels; channel++)
            {
                var index = (frame * channels + channel) * bytesPerSample;
                sampleTotal += bitsPerSample == 16
                    ? BitConverter.ToInt16(bytes, index) / 32768f
                    : (bytes[index] - 128) / 128f;
            }
            mono[frame] = sampleTotal / channels;
        }

        var targetCount = (int)Math.Round(frameCount * 16000d / sourceRate);
        var resampled = new float[targetCount];
        for (var index = 0; index < targetCount; index++)
        {
            var position = index * (double)sourceRate / 16000;
            var lower = Math.Min((int)position, frameCount - 1);
            var upper = Math.Min(lower + 1, frameCount - 1);
            var fraction = (float)(position - lower);
            resampled[index] = mono[lower] * (1 - fraction) + mono[upper] * fraction;
        }

        await WritePcmWavAsync(outputPath, resampled, cancellationToken);
        return resampled;
    }

    private static async Task WritePcmWavAsync(string path, float[] samples, CancellationToken cancellationToken)
    {
        await using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + samples.Length * 2);
        writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        writer.Write(16);
        writer.Write((ushort)1);
        writer.Write((ushort)1);
        writer.Write(16000);
        writer.Write(32000);
        writer.Write((ushort)2);
        writer.Write((ushort)16);
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(samples.Length * 2);
        foreach (var sample in samples)
        {
            var value = (short)Math.Clamp((int)Math.Round(sample * 32767), short.MinValue, short.MaxValue);
            writer.Write(value);
        }
        await stream.FlushAsync(cancellationToken);
    }

    private static IReadOnlyList<ChordEstimate> EstimateChords(float[] samples)
    {
        const int size = 4096;
        var names = new[] { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
        var real = new double[size];
        var imaginary = new double[size];
        var chords = new List<ChordEstimate>();
        for (var offset = 0; offset + size <= samples.Length; offset += 16000 * 2)
        {
            Array.Clear(real);
            Array.Clear(imaginary);
            for (var i = 0; i < size; i++)
            {
                real[i] = samples[offset + i] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (size - 1)));
            }
            Transform(real, imaginary);
            var chroma = new double[12];
            for (var midi = 36; midi <= 84; midi++)
            {
                var frequency = 440 * Math.Pow(2, (midi - 69) / 12d);
                var bin = (int)Math.Round(frequency * size / 16000d);
                chroma[midi % 12] += real[bin] * real[bin] + imaginary[bin] * imaginary[bin];
            }

            var total = chroma.Sum();
            var best = "?";
            var bestScore = 0d;
            for (var root = 0; root < 12; root++)
            {
                foreach (var (suffix, third) in new[] { ("", 4), ("m", 3) })
                {
                    var score = total == 0 ? 0 : (chroma[root] + chroma[(root + third) % 12] + chroma[(root + 7) % 12]) / total;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = names[root] + suffix;
                    }
                }
            }
            chords.Add(new ChordEstimate(TimeSpan.FromSeconds(offset / 16000d), bestScore >= 0.42 ? best : "?"));
        }
        return chords;
    }

    private static void Transform(double[] real, double[] imaginary)
    {
        var count = real.Length;
        for (int i = 1, j = 0; i < count; i++)
        {
            var bit = count >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j)
            {
                (real[i], real[j]) = (real[j], real[i]);
                (imaginary[i], imaginary[j]) = (imaginary[j], imaginary[i]);
            }
        }
        for (var length = 2; length <= count; length <<= 1)
        {
            var angle = -2 * Math.PI / length;
            var stepReal = Math.Cos(angle);
            var stepImaginary = Math.Sin(angle);
            for (var start = 0; start < count; start += length)
            {
                var factorReal = 1d;
                var factorImaginary = 0d;
                for (var offset = 0; offset < length / 2; offset++)
                {
                    var even = start + offset;
                    var odd = even + length / 2;
                    var oddReal = real[odd] * factorReal - imaginary[odd] * factorImaginary;
                    var oddImaginary = real[odd] * factorImaginary + imaginary[odd] * factorReal;
                    real[odd] = real[even] - oddReal;
                    imaginary[odd] = imaginary[even] - oddImaginary;
                    real[even] += oddReal;
                    imaginary[even] += oddImaginary;
                    (factorReal, factorImaginary) = (factorReal * stepReal - factorImaginary * stepImaginary, factorReal * stepImaginary + factorImaginary * stepReal);
                }
            }
        }
    }
}
