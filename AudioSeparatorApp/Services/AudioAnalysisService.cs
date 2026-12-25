
using System.Diagnostics;
using System.Text;
using Whisper.net;

namespace AudioSeparatorApp.Services;

public sealed record ChordEstimate(TimeSpan Time, string Chord);

public sealed record AudioAnalysisResult(
    string Lyrics,
    IReadOnlyList<ChordEstimate> Chords,
    string ChordSheet,
    TimeSpan Duration = default,
    LyricsComparisonResult? LyricsComparison = null);

public sealed class AudioAnalysisService
{
    private const int SampleRate = 16000;
    private const int FftSize = 4096;
    private readonly string[] _modelCandidates;

    public AudioAnalysisService(IWebHostEnvironment environment)
    {
        _modelCandidates =
        [
            Path.Combine(AppContext.BaseDirectory, "models", "ggml-tiny.bin"),
            Path.Combine(environment.ContentRootPath, "models", "ggml-tiny.bin"),
            Path.GetFullPath(Path.Combine(environment.ContentRootPath, "..", "..", "..", "..", "models", "ggml-tiny.bin"))
        ];
    }

    public async Task<AudioAnalysisResult> AnalyzeAsync(
        string audioPath,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(audioPath))
        {
            throw new FileNotFoundException(
                "O áudio enviado não foi encontrado.",
                audioPath);
        }

        var modelPath = _modelCandidates.FirstOrDefault(File.Exists);

        if (modelPath is null)
        {
            throw new FileNotFoundException(
                $"O modelo de reconhecimento de voz não foi encontrado. Caminhos verificados: {string.Join("; ", _modelCandidates)}");
        }

        var normalizedPath = Path.Combine(
            Path.GetTempPath(),
            $"audioseparator-{Guid.NewGuid():N}.wav");

        try
        {
            await ConvertToPcmWavAsync(
                audioPath,
                normalizedPath,
                cancellationToken);

            var samples = ReadMonoPcm16Wav(
                normalizedPath,
                out var sampleRate);

            if (sampleRate != SampleRate)
            {
                throw new InvalidDataException(
                    "O áudio convertido não está na taxa de amostragem esperada.");
            }

            if (samples.Length > SampleRate * 60 * 30)
            {
                throw new InvalidOperationException(
                    "O áudio deve ter no máximo 30 minutos para esta análise.");
            }

            // Calcula a duração real do áudio em segundos.
            var duration = TimeSpan.FromSeconds(
                samples.Length / (double)SampleRate);

            using var factory = WhisperFactory.FromPath(modelPath);

            using var processor = factory.CreateBuilder()
                .WithLanguage("pt")
                .WithPrompt("Português brasileiro. Áudio cantado: transcreva literalmente apenas as palavras audíveis, sem completar versos ou inventar palavras.")
                .Build();

            var lyrics = new StringBuilder();
            var transcript = new List<TranscriptSegment>();

            await using (var stream = File.OpenRead(normalizedPath))
            {
                await foreach (
                    var segment in processor
                        .ProcessAsync(stream)
                        .WithCancellation(cancellationToken))
                {
                    lyrics.Append(segment.Text);

                    transcript.Add(
                        new TranscriptSegment(
                            segment.Start,
                            segment.End,
                            segment.Text));
                }
            }

            var chords = EstimateChords(samples);

            var chordSheet = ChordSheetFormatter.Format(
                transcript,
                chords);

            return new AudioAnalysisResult(
                lyrics.ToString().Trim(),
                chords,
                chordSheet,
                duration);
        }
        finally
        {
            if (File.Exists(normalizedPath))
            {
                File.Delete(normalizedPath);
            }
        }
    }

    private static async Task ConvertToPcmWavAsync(
        string inputPath,
        string outputPath,
        CancellationToken cancellationToken)
    {
        var ffmpeg = Path.Combine(
            AppContext.BaseDirectory,
            "ffmpeg",
            "bin",
            OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg");

        if (!File.Exists(ffmpeg))
        {
            ffmpeg = "ffmpeg";
        }

        var startInfo = new ProcessStartInfo(ffmpeg)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        startInfo.ArgumentList.Add("-y");
        startInfo.ArgumentList.Add("-i");
        startInfo.ArgumentList.Add(inputPath);
        startInfo.ArgumentList.Add("-vn");
        startInfo.ArgumentList.Add("-ac");
        startInfo.ArgumentList.Add("1");
        startInfo.ArgumentList.Add("-ar");
        startInfo.ArgumentList.Add(
            SampleRate.ToString(
                System.Globalization.CultureInfo.InvariantCulture));
        startInfo.ArgumentList.Add("-c:a");
        startInfo.ArgumentList.Add("pcm_s16le");
        startInfo.ArgumentList.Add(outputPath);

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException(
                "Não foi possível iniciar o FFmpeg para preparar o áudio.");

        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();

        await process.WaitForExitAsync(cancellationToken);

        var output = await outputTask;
        var error = await errorTask;

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"Não foi possível decodificar o áudio: {(string.IsNullOrWhiteSpace(error) ? output : error).Trim()}");
        }
    }

    private static float[] ReadMonoPcm16Wav(
        string path,
        out int sampleRate)
    {
        using var stream = File.OpenRead(path);

        using var reader = new BinaryReader(
            stream,
            Encoding.ASCII,
            leaveOpen: true);

        if (new string(reader.ReadChars(4)) != "RIFF")
        {
            throw new InvalidDataException(
                "O FFmpeg não gerou um WAV válido.");
        }

        reader.ReadUInt32();

        if (new string(reader.ReadChars(4)) != "WAVE")
        {
            throw new InvalidDataException(
                "O FFmpeg não gerou um WAV válido.");
        }

        ushort audioFormat = 0;
        ushort channels = 0;
        ushort bitsPerSample = 0;

        sampleRate = 0;

        long dataOffset = -1;
        uint dataLength = 0;

        while (stream.Position + 8 <= stream.Length)
        {
            var chunkName = new string(reader.ReadChars(4));
            var chunkSize = reader.ReadUInt32();

            var chunkEnd = stream.Position + chunkSize;

            if (chunkEnd > stream.Length)
            {
                throw new InvalidDataException(
                    "O WAV contém um bloco incompleto.");
            }

            if (chunkName == "fmt ")
            {
                audioFormat = reader.ReadUInt16();
                channels = reader.ReadUInt16();
                sampleRate = reader.ReadInt32();

                stream.Position += 6;

                bitsPerSample = reader.ReadUInt16();
            }
            else if (chunkName == "data")
            {
                dataOffset = stream.Position;
                dataLength = chunkSize;
            }

            stream.Position = chunkEnd + (chunkSize & 1);
        }

        if (audioFormat != 1 ||
            channels != 1 ||
            bitsPerSample != 16 ||
            sampleRate != SampleRate ||
            dataOffset < 0 ||
            dataLength > (uint)(SampleRate * 60 * 30 * sizeof(short)))
        {
            throw new InvalidDataException(
                "O áudio precisa ser PCM mono de 16 bits, até 30 minutos, após a conversão.");
        }

        stream.Position = dataOffset;

        var bytes = reader.ReadBytes((int)dataLength);

        var samples = new float[bytes.Length / sizeof(short)];

        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] =
                BitConverter.ToInt16(
                    bytes,
                    index * sizeof(short)) / 32768f;
        }

        return samples;
    }

    private static IReadOnlyList<ChordEstimate> EstimateChords(
        float[] samples)
    {
        var result = new List<ChordEstimate>();

        var real = new double[FftSize];
        var imaginary = new double[FftSize];

        var pitchNames = new[]
        {
            "C", "C#", "D", "D#", "E", "F",
            "F#", "G", "G#", "A", "A#", "B"
        };

        var framesPerChord = (int)Math.Ceiling(
            SampleRate * 2d / (FftSize / 2));

        var votes = new Dictionary<string, int>(
            StringComparer.Ordinal);

        var frameNumber = 0;

        for (
            var offset = 0;
            offset + FftSize <= samples.Length;
            offset += FftSize / 2)
        {
            Array.Clear(real);
            Array.Clear(imaginary);

            for (var index = 0; index < FftSize; index++)
            {
                var window =
                    0.5 - 0.5 * Math.Cos(
                        2 * Math.PI * index / (FftSize - 1));

                real[index] = samples[offset + index] * window;
            }

            Transform(real, imaginary);

            var chroma = new double[12];
            var totalEnergy = 0d;

            for (var midi = 36; midi <= 84; midi++)
            {
                var frequency =
                    440 * Math.Pow(2, (midi - 69) / 12d);

                var bin = (int)Math.Round(
                    frequency * FftSize / SampleRate);

                var energy =
                    real[bin] * real[bin] +
                    imaginary[bin] * imaginary[bin];

                chroma[midi % 12] += energy;
                totalEnergy += energy;
            }

            var chord = totalEnergy < 1e-8
                ? "?"
                : FindChord(chroma, pitchNames);

            votes[chord] = votes.GetValueOrDefault(chord) + 1;

            frameNumber++;

            if (frameNumber % framesPerChord == 0)
            {
                result.Add(
                    new ChordEstimate(
                        TimeSpan.FromSeconds(
                            (frameNumber / framesPerChord - 1) * 2),
                        MostVoted(votes)));

                votes.Clear();
            }
        }

        if (votes.Count > 0)
        {
            result.Add(
                new ChordEstimate(
                    TimeSpan.FromSeconds(
                        (frameNumber / framesPerChord) * 2),
                    MostVoted(votes)));
        }

        return result;
    }

    private static string FindChord(
        double[] chroma,
        string[] pitchNames)
    {
        var total = chroma.Sum();

        if (total <= 0)
        {
            return "?";
        }

        var bestScore = 0d;
        var bestChord = "?";

        foreach (var root in Enumerable.Range(0, 12))
        {
            foreach (var (suffix, third) in new[]
            {
                ("", 4),
                ("m", 3)
            })
            {
                var score =
                    (chroma[root] +
                     chroma[(root + third) % 12] +
                     chroma[(root + 7) % 12]) / total;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestChord = pitchNames[root] + suffix;
                }
            }
        }

        return bestScore >= 0.42
            ? bestChord
            : "?";
    }

    private static string MostVoted(
        Dictionary<string, int> votes) =>
        votes.OrderByDescending(pair => pair.Value)
            .First()
            .Key;

    private static void Transform(
        double[] real,
        double[] imaginary)
    {
        var count = real.Length;

        for (int i = 1, j = 0; i < count; i++)
        {
            var bit = count >> 1;

            for (; (j & bit) != 0; bit >>= 1)
            {
                j ^= bit;
            }

            j ^= bit;

            if (i < j)
            {
                (real[i], real[j]) = (real[j], real[i]);

                (imaginary[i], imaginary[j]) =
                    (imaginary[j], imaginary[i]);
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

                    var oddReal =
                        real[odd] * factorReal -
                        imaginary[odd] * factorImaginary;

                    var oddImaginary =
                        real[odd] * factorImaginary +
                        imaginary[odd] * factorReal;

                    real[odd] = real[even] - oddReal;
                    imaginary[odd] = imaginary[even] - oddImaginary;

                    real[even] += oddReal;
                    imaginary[even] += oddImaginary;

                    (factorReal, factorImaginary) =
                        (
                            factorReal * stepReal -
                            factorImaginary * stepImaginary,

                            factorReal * stepImaginary +
                            factorImaginary * stepReal
                        );
                }
            }
        }
    }
}
