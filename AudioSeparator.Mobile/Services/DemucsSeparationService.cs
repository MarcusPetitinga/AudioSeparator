using System.Text;
using AudioSeparator.Mobile.Models;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace AudioSeparator.Mobile.Services;

public sealed class DemucsSeparationService
{
    private const int SampleRate = 44100;
    private const int SegmentLength = 171990;
    private const int FftLength = 4096;
    private const int HopLength = 1024;
    private const int FrequencyBins = FftLength / 2;
    private const int SpecFrames = 168;
    private const int SourceCount = 6;
    private const int LeftPad = HopLength * 3 / 2;
    private const int InverseCropStart = FftLength / 2 + LeftPad;
    private static readonly string[] SourceNames = ["drums", "bass", "other", "vocals", "guitar", "piano"];

    public Task<SeparationResult> SeparateWavAsync(
        string inputPath,
        IProgress<double>? progress,
        CancellationToken cancellationToken,
        bool fastMode = true)
    {
        return Task.Run(() => SeparateWav(inputPath, progress, cancellationToken, fastMode), cancellationToken);
    }

    private static SeparationResult SeparateWav(string inputPath, IProgress<double>? progress, CancellationToken cancellationToken, bool fastMode)
    {
        if (!File.Exists(inputPath))
        {
            throw new FileNotFoundException("O arquivo de áudio não foi encontrado.", inputPath);
        }

        using var audio = PcmWavReader.Open(inputPath);
        var totalSamples = (int)Math.Round(audio.FrameCount * (double)SampleRate / audio.SampleRate);
        if (totalSamples <= 0 || totalSamples > SampleRate * 120 * 60)
        {
            throw new InvalidDataException("A separação aceita áudio com duração entre 1 amostra e 2 horas.");
        }

        var modelPath = GetModelPath(cancellationToken);
        var outputDirectory = Path.Combine(FileSystem.AppDataDirectory, "separated", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outputDirectory);
        try
        {
            using var options = new SessionOptions
            {
                GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
                IntraOpNumThreads = Math.Max(1, Math.Min(4, Environment.ProcessorCount)),
                InterOpNumThreads = 1,
                EnableCpuMemArena = false,
                EnableMemoryPattern = false
            };
            using var session = new InferenceSession(modelPath, options);
            ValidateModel(session);

            var writers = SourceNames.Select(name => new PcmWavWriter(Path.Combine(outputDirectory, $"{name}.wav"))).ToArray();
            try
            {
                var overlap = fastMode ? SegmentLength / 10 : SegmentLength / 4;
                var hop = SegmentLength - overlap;
                var chunkCount = totalSamples <= SegmentLength ? 1 : (int)Math.Ceiling((totalSamples - SegmentLength) / (double)hop) + 1;
                var merger = new SegmentMerger(writers, SegmentLength, hop);
                var fft = new Fft4096();
                var mix = new float[2 * SegmentLength];
                var spectrum = new float[2 * FrequencyBins * SpecFrames * 2];
                var left = new float[SegmentLength];
                var right = new float[SegmentLength];
                var window = CreateTriangularWindow(SegmentLength);
                var inverseWindow = Fft4096.CreatePeriodicHann();
                var inverseWeights = CreateInverseWeights(inverseWindow, SpecFrames + 4);
                var inverseLength = inverseWeights.Length;

                for (var chunkIndex = 0; chunkIndex < chunkCount; chunkIndex++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var offset = chunkIndex * hop;
                    var validSamples = Math.Min(SegmentLength, totalSamples - offset);
                    audio.ReadResampledStereo(offset, validSamples, left, right, cancellationToken);
                    var peak = 0f;
                    for (var index = 0; index < validSamples; index++)
                    {
                        peak = Math.Max(peak, Math.Max(Math.Abs(left[index]), Math.Abs(right[index])));
                    }
                    var gain = peak > 1f ? 1f / peak : 1f;
                    for (var index = 0; index < SegmentLength; index++)
                    {
                        var l = index < validSamples ? left[index] * gain : 0f;
                        var r = index < validSamples ? right[index] * gain : 0f;
                        left[index] = l;
                        right[index] = r;
                        mix[index] = l;
                        mix[SegmentLength + index] = r;
                    }

                    CreateSpectrum(left, right, spectrum, fft);
                    var mixTensor = new DenseTensor<float>(mix, [1, 2, SegmentLength]);
                    var specTensor = new DenseTensor<float>(spectrum, [1, 2, FrequencyBins, SpecFrames, 2]);
                    using var outputs = session.Run(
                        [NamedOnnxValue.CreateFromTensor("mix", mixTensor), NamedOnnxValue.CreateFromTensor("spec", specTensor)],
                        ["freq", "time"]);
                    var freq = outputs.Single(output => output.Name == "freq").AsTensor<float>().ToArray();
                    var time = outputs.Single(output => output.Name == "time").AsTensor<float>().ToArray();
                    var stemsLeft = new float[SourceCount][];
                    var stemsRight = new float[SourceCount][];
                    for (var source = 0; source < SourceCount; source++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var reconstructedLeft = ReconstructSpectrum(freq, source, 0, inverseLength, inverseWindow, inverseWeights, fft);
                        var reconstructedRight = ReconstructSpectrum(freq, source, 2, inverseLength, inverseWindow, inverseWeights, fft);
                        var sourceTimeOffset = source * 2 * SegmentLength;
                        stemsLeft[source] = new float[SegmentLength];
                        stemsRight[source] = new float[SegmentLength];
                        for (var index = 0; index < SegmentLength; index++)
                        {
                            var inverseIndex = InverseCropStart + index;
                            stemsLeft[source][index] = reconstructedLeft[inverseIndex] + time[sourceTimeOffset + index];
                            stemsRight[source][index] = reconstructedRight[inverseIndex] + time[sourceTimeOffset + SegmentLength + index];
                        }
                    }

                    merger.Add(offset, validSamples, stemsLeft, stemsRight, window, gain == 0 ? 1f : 1f / gain, chunkIndex == chunkCount - 1, cancellationToken);
                    progress?.Report((chunkIndex + 1d) / chunkCount);
                }

                foreach (var writer in writers)
                {
                    writer.Dispose();
                }
            }
            catch
            {
                foreach (var writer in writers)
                {
                    writer.Dispose();
                }
                throw;
            }

            return new SeparationResult(
                SourceNames.Select((name, index) => new SeparatedStem(name, Path.Combine(outputDirectory, $"{name}.wav"))).ToArray(),
                SampleRate,
                totalSamples);
        }
        catch
        {
            if (Directory.Exists(outputDirectory))
            {
                Directory.Delete(outputDirectory, recursive: true);
            }
            throw;
        }
    }

    private static string GetModelPath(CancellationToken cancellationToken)
    {
        var modelPath = Path.Combine(FileSystem.CacheDirectory, "demucs_htdemucs_6s_s39_fp16w_ca.onnx");
        if (File.Exists(modelPath))
        {
            return modelPath;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var temporaryPath = $"{modelPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            using var modelStream = FileSystem.OpenAppPackageFileAsync("demucs_htdemucs_6s_s39_fp16w_ca.onnx").GetAwaiter().GetResult();
            using (var destination = File.Create(temporaryPath))
            {
                modelStream.CopyTo(destination);
            }
            File.Move(temporaryPath, modelPath, overwrite: true);
            return modelPath;
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private static void ValidateModel(InferenceSession session)
    {
        if (!session.InputMetadata.TryGetValue("mix", out var mix) ||
            !session.InputMetadata.TryGetValue("spec", out var spec) ||
            !session.OutputMetadata.TryGetValue("freq", out var freq) ||
            !session.OutputMetadata.TryGetValue("time", out var time) ||
            mix.Dimensions.Length != 3 || mix.Dimensions[2] != SegmentLength ||
            spec.Dimensions.Length != 5 || spec.Dimensions[2] != FrequencyBins || spec.Dimensions[3] != SpecFrames ||
            freq.Dimensions.Length != 5 || freq.Dimensions[1] != SourceCount || freq.Dimensions[2] != 4 || freq.Dimensions[3] != FrequencyBins || freq.Dimensions[4] != SpecFrames ||
            time.Dimensions.Length != 4 || time.Dimensions[1] != SourceCount || time.Dimensions[2] != 2 || time.Dimensions[3] != SegmentLength)
        {
            throw new InvalidOperationException("O modelo de separação incluído não corresponde às dimensões HTDemucs esperadas.");
        }
    }

    private static void CreateSpectrum(float[] left, float[] right, float[] destination, Fft4096 fft)
    {
        var leftPadded = CreateStftPadding(left);
        var rightPadded = CreateStftPadding(right);
        var real = new float[FftLength];
        var imaginary = new float[FftLength];
        var window = Fft4096.CreatePeriodicHann();
        const float normalization = 1f / 64f;
        for (var channel = 0; channel < 2; channel++)
        {
            var padded = channel == 0 ? leftPadded : rightPadded;
            for (var frame = 0; frame < SpecFrames; frame++)
            {
                var frameOffset = (frame + 2) * HopLength;
                Array.Clear(imaginary);
                for (var sample = 0; sample < FftLength; sample++)
                {
                    real[sample] = padded[frameOffset + sample] * window[sample];
                }
                fft.Transform(real, imaginary, inverse: false);
                for (var bin = 0; bin < FrequencyBins; bin++)
                {
                    var index = ((channel * FrequencyBins + bin) * SpecFrames + frame) * 2;
                    destination[index] = real[bin] * normalization;
                    destination[index + 1] = imaginary[bin] * normalization;
                }
            }
        }
    }

    private static float[] CreateStftPadding(float[] samples)
    {
        var rightPad = Math.Max(0, LeftPad + SpecFrames * HopLength - samples.Length);
        var padded = new float[samples.Length + LeftPad + rightPad];
        for (var index = 0; index < LeftPad; index++)
        {
            padded[index] = samples[ReflectIndex(LeftPad - index, samples.Length)];
        }
        Array.Copy(samples, 0, padded, LeftPad, samples.Length);
        for (var index = 0; index < rightPad; index++)
        {
            padded[LeftPad + samples.Length + index] = samples[ReflectIndex(samples.Length - 2 - index, samples.Length)];
        }

        var centered = new float[padded.Length + FftLength];
        for (var index = 0; index < FftLength / 2; index++)
        {
            centered[index] = padded[ReflectIndex(FftLength / 2 - index, padded.Length)];
        }
        Array.Copy(padded, 0, centered, FftLength / 2, padded.Length);
        for (var index = 0; index < FftLength / 2; index++)
        {
            centered[FftLength / 2 + padded.Length + index] = padded[ReflectIndex(padded.Length - 2 - index, padded.Length)];
        }
        return centered;
    }

    private static int ReflectIndex(int index, int length)
    {
        while (index < 0 || index >= length)
        {
            index = index < 0 ? -index : 2 * length - index - 2;
        }
        return index;
    }

    private static float[] ReconstructSpectrum(
        float[] spectrum,
        int source,
        int channelOffset,
        int outputLength,
        float[] window,
        float[] inverseWeights,
        Fft4096 fft)
    {
        var output = new float[outputLength];
        var real = new float[FftLength];
        var imaginary = new float[FftLength];
        var channelStride = FrequencyBins * SpecFrames;
        var sourceStride = 4 * channelStride;
        var normalization = 64f;
        for (var frame = 0; frame < SpecFrames; frame++)
        {
            for (var bin = 0; bin < FrequencyBins; bin++)
            {
                var index = source * sourceStride + channelOffset * channelStride + bin * SpecFrames + frame;
                real[bin] = spectrum[index];
                imaginary[bin] = spectrum[index + channelStride];
            }
            real[FrequencyBins] = 0;
            imaginary[FrequencyBins] = 0;
            for (var bin = FrequencyBins + 1; bin < FftLength; bin++)
            {
                real[bin] = real[FftLength - bin];
                imaginary[bin] = -imaginary[FftLength - bin];
            }
            fft.Transform(real, imaginary, inverse: true);
            var frameOffset = (frame + 2) * HopLength;
            for (var sample = 0; sample < FftLength; sample++)
            {
                output[frameOffset + sample] += real[sample] * normalization * window[sample];
            }
        }

        for (var index = 0; index < output.Length; index++)
        {
            output[index] *= inverseWeights[index];
        }
        return output;
    }

    private static float[] CreateInverseWeights(float[] window, int frames)
    {
        var length = FftLength + HopLength * (frames - 1);
        var weights = new float[length];
        for (var frame = 0; frame < frames; frame++)
        {
            var offset = frame * HopLength;
            for (var sample = 0; sample < FftLength; sample++)
            {
                weights[offset + sample] += window[sample] * window[sample];
            }
        }
        for (var index = 0; index < weights.Length; index++)
        {
            weights[index] = weights[index] > 1e-8f ? 1f / weights[index] : 0f;
        }
        return weights;
    }

    private static float[] CreateTriangularWindow(int length)
    {
        var window = new float[length];
        var midpoint = length / 2;
        for (var index = 0; index < length; index++)
        {
            window[index] = (index < midpoint ? index + 1 : length - index) / (float)midpoint;
        }
        return window;
    }

    private sealed class SegmentMerger
    {
        private readonly PcmWavWriter[] _writers;
        private readonly float[][] _left;
        private readonly float[][] _right;
        private readonly float[] _weights;
        private readonly int _hop;
        private readonly int _segmentLength;

        public SegmentMerger(PcmWavWriter[] writers, int segmentLength, int hop)
        {
            _writers = writers;
            _segmentLength = segmentLength;
            _hop = hop;
            _left = Enumerable.Range(0, SourceCount).Select(_ => new float[segmentLength]).ToArray();
            _right = Enumerable.Range(0, SourceCount).Select(_ => new float[segmentLength]).ToArray();
            _weights = new float[segmentLength];
        }

        public void Add(
            int offset,
            int validSamples,
            float[][] stemsLeft,
            float[][] stemsRight,
            float[] window,
            float gain,
            bool isLast,
            CancellationToken cancellationToken)
        {
            for (var index = 0; index < validSamples; index++)
            {
                _weights[index] += window[index];
            }
            for (var source = 0; source < SourceCount; source++)
            {
                for (var index = 0; index < validSamples; index++)
                {
                    var weight = window[index];
                    _left[source][index] += stemsLeft[source][index] * gain * weight;
                    _right[source][index] += stemsRight[source][index] * gain * weight;
                }
            }

            var count = isLast ? validSamples : Math.Min(_hop, validSamples);
            var samples = new short[count * 2];
            for (var source = 0; source < SourceCount; source++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                for (var index = 0; index < count; index++)
                {
                    var weight = _weights[index];
                    var left = weight > 1e-8f ? _left[source][index] / weight : 0f;
                    var right = weight > 1e-8f ? _right[source][index] / weight : 0f;
                    samples[index * 2] = ToPcm16(left);
                    samples[index * 2 + 1] = ToPcm16(right);
                }
                _writers[source].Write(samples);
            }

            if (!isLast)
            {
                for (var source = 0; source < SourceCount; source++)
                {
                    Array.Copy(_left[source], _hop, _left[source], 0, _segmentLength - _hop);
                    Array.Clear(_left[source], _segmentLength - _hop, _hop);
                    Array.Copy(_right[source], _hop, _right[source], 0, _segmentLength - _hop);
                    Array.Clear(_right[source], _segmentLength - _hop, _hop);
                }
                Array.Copy(_weights, _hop, _weights, 0, _segmentLength - _hop);
                Array.Clear(_weights, _segmentLength - _hop, _hop);
            }
        }

        private static short ToPcm16(float sample)
        {
            var scaled = Math.Clamp(sample, -1f, 1f) * 32767f;
            return (short)Math.Clamp((int)MathF.Round(scaled), short.MinValue, short.MaxValue);
        }
    }

    private sealed class PcmWavWriter : IDisposable
    {
        private readonly FileStream _stream;
        private readonly BinaryWriter _writer;
        private long _dataLength;
        private bool _disposed;

        public PcmWavWriter(string path)
        {
            _stream = File.Create(path);
            _writer = new BinaryWriter(_stream, Encoding.ASCII, leaveOpen: true);
            WriteHeader(_writer, 0);
        }

        public void Write(short[] samples)
        {
            foreach (var sample in samples)
            {
                _writer.Write(sample);
            }
            _dataLength += samples.Length * sizeof(short);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            try
            {
                _stream.Position = 0;
                WriteHeader(_writer, checked((int)_dataLength));
                _writer.Flush();
            }
            finally
            {
                _writer.Dispose();
                _stream.Dispose();
            }
        }

        private static void WriteHeader(BinaryWriter writer, int dataLength)
        {
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(checked(36 + dataLength));
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16);
            writer.Write((ushort)1);
            writer.Write((ushort)2);
            writer.Write(SampleRate);
            writer.Write(SampleRate * 4);
            writer.Write((ushort)4);
            writer.Write((ushort)16);
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(dataLength);
        }
    }

    private sealed class PcmWavReader : IDisposable
    {
        private readonly FileStream _stream;
        private readonly BinaryReader _reader;
        private readonly long _dataOffset;
        private readonly int _bytesPerSample;
        private readonly int _channels;

        public int SampleRate { get; }
        public long FrameCount { get; }

        private PcmWavReader(FileStream stream, BinaryReader reader, long dataOffset, uint dataLength, int sampleRate, int channels, int bitsPerSample)
        {
            _stream = stream;
            _reader = reader;
            _dataOffset = dataOffset;
            _bytesPerSample = bitsPerSample / 8;
            _channels = channels;
            SampleRate = sampleRate;
            FrameCount = dataLength / (uint)(_bytesPerSample * channels);
        }

        public static PcmWavReader Open(string path)
        {
            var stream = File.OpenRead(path);
            var reader = new BinaryReader(stream, Encoding.ASCII, leaveOpen: true);
            try
            {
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
                            throw new InvalidDataException("O cabeçalho PCM WAV é inválido.");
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

                if (format != 1 || (bitsPerSample != 8 && bitsPerSample != 16) || channels is < 1 or > 2 || dataOffset < 0 || sampleRate < 8000 || sampleRate > 96000)
                {
                    throw new InvalidDataException("Use WAV PCM mono/estéreo, 8/16 bits e taxa de amostragem entre 8 e 96 kHz.");
                }
                if (dataLength % (uint)(bitsPerSample / 8 * channels) != 0)
                {
                    throw new InvalidDataException("Os dados PCM do arquivo WAV estão incompletos.");
                }
                return new PcmWavReader(stream, reader, dataOffset, dataLength, sampleRate, channels, bitsPerSample);
            }
            catch
            {
                reader.Dispose();
                stream.Dispose();
                throw;
            }
        }

        public void ReadResampledStereo(int outputOffset, int sampleCount, float[] left, float[] right, CancellationToken cancellationToken)
        {
            var sourceSamplesPerOutput = SampleRate / (double)DemucsSeparationService.SampleRate;
            var sourceStart = Math.Min(FrameCount - 1, (long)Math.Floor(outputOffset * sourceSamplesPerOutput));
            var sourceEndPosition = (outputOffset + sampleCount - 1d) * sourceSamplesPerOutput;
            var sourceEnd = Math.Min(FrameCount - 1, (long)Math.Floor(sourceEndPosition) + 1);
            var frameCount = checked((int)(sourceEnd - sourceStart + 1));
            var byteCount = checked(frameCount * _bytesPerSample * _channels);
            var bytes = new byte[byteCount];
            _stream.Position = _dataOffset + sourceStart * _bytesPerSample * _channels;
            _stream.ReadExactly(bytes);

            for (var index = 0; index < sampleCount; index++)
            {
                if ((index & 0x3fff) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }
                var sourcePosition = (outputOffset + index) * sourceSamplesPerOutput;
                var lower = Math.Min((long)Math.Floor(sourcePosition), FrameCount - 1);
                var upper = Math.Min(lower + 1, FrameCount - 1);
                var fraction = (float)(sourcePosition - lower);
                var l0 = ReadSample(bytes, checked((int)(lower - sourceStart)), 0);
                var l1 = ReadSample(bytes, checked((int)(upper - sourceStart)), 0);
                var r0 = _channels == 1 ? l0 : ReadSample(bytes, checked((int)(lower - sourceStart)), 1);
                var r1 = _channels == 1 ? l1 : ReadSample(bytes, checked((int)(upper - sourceStart)), 1);
                left[index] = l0 + (l1 - l0) * fraction;
                right[index] = r0 + (r1 - r0) * fraction;
            }
        }

        private float ReadSample(byte[] bytes, int frame, int channel)
        {
            var index = (frame * _channels + channel) * _bytesPerSample;
            return _bytesPerSample == 2
                ? BitConverter.ToInt16(bytes, index) / 32768f
                : (bytes[index] - 128) / 128f;
        }

        public void Dispose()
        {
            _reader.Dispose();
            _stream.Dispose();
        }
    }

    private sealed class Fft4096
    {
        private readonly int[] _bitReversal = CreateBitReversal();
        private readonly float[][] _cosines = CreateCosineTwiddles();
        private readonly float[][] _sines = CreateSineTwiddles();

        public static float[] CreatePeriodicHann() => PeriodicHannInternal();

        public void Transform(float[] real, float[] imaginary, bool inverse)
        {
            for (var index = 0; index < FftLength; index++)
            {
                var reversed = _bitReversal[index];
                if (index < reversed)
                {
                    (real[index], real[reversed]) = (real[reversed], real[index]);
                    (imaginary[index], imaginary[reversed]) = (imaginary[reversed], imaginary[index]);
                }
            }

            var stage = 0;
            for (var length = 2; length <= FftLength; length <<= 1, stage++)
            {
                var half = length / 2;
                var cosines = _cosines[stage];
                var sines = _sines[stage];
                for (var start = 0; start < FftLength; start += length)
                {
                    for (var offset = 0; offset < half; offset++)
                    {
                        var twiddleImaginary = inverse ? -sines[offset] : sines[offset];
                        var even = start + offset;
                        var odd = even + half;
                        var oddReal = real[odd] * cosines[offset] - imaginary[odd] * twiddleImaginary;
                        var oddImaginary = real[odd] * twiddleImaginary + imaginary[odd] * cosines[offset];
                        real[odd] = real[even] - oddReal;
                        imaginary[odd] = imaginary[even] - oddImaginary;
                        real[even] += oddReal;
                        imaginary[even] += oddImaginary;
                    }
                }
            }

            if (inverse)
            {
                const float scale = 1f / FftLength;
                for (var index = 0; index < FftLength; index++)
                {
                    real[index] *= scale;
                    imaginary[index] *= scale;
                }
            }
        }

        private static float[] PeriodicHannInternal()
        {
            var window = new float[FftLength];
            for (var index = 0; index < FftLength; index++)
            {
                window[index] = 0.5f - 0.5f * MathF.Cos(2f * MathF.PI * index / FftLength);
            }
            return window;
        }

        private static int[] CreateBitReversal()
        {
            var indices = new int[FftLength];
            for (var index = 1; index < FftLength; index++)
            {
                var reversed = 0;
                for (int bit = FftLength >> 1, value = index; bit > 0; bit >>= 1, value >>= 1)
                {
                    reversed = (reversed << 1) | (value & 1);
                }
                indices[index] = reversed;
            }
            return indices;
        }

        private static float[][] CreateCosineTwiddles()
        {
            var stages = new List<float[]>();
            for (var length = 2; length <= FftLength; length <<= 1)
            {
                var half = length / 2;
                var values = new float[half];
                var angle = -2f * MathF.PI / length;
                for (var index = 0; index < half; index++)
                {
                    values[index] = MathF.Cos(angle * index);
                }
                stages.Add(values);
            }
            return stages.ToArray();
        }

        private static float[][] CreateSineTwiddles()
        {
            var stages = new List<float[]>();
            for (var length = 2; length <= FftLength; length <<= 1)
            {
                var half = length / 2;
                var values = new float[half];
                var angle = -2f * MathF.PI / length;
                for (var index = 0; index < half; index++)
                {
                    values[index] = MathF.Sin(angle * index);
                }
                stages.Add(values);
            }
            return stages.ToArray();
        }
    }
}
