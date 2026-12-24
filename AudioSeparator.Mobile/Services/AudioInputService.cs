using Android.Media;

namespace AudioSeparator.Mobile.Services;

public static class AudioInputService
{
    public static FilePickerFileType SupportedFileTypes { get; } = new(new Dictionary<DevicePlatform, IEnumerable<string>>
    {
        [DevicePlatform.Android] = ["audio/mpeg", "audio/mp3", "audio/wav", "audio/x-wav"]
    });

    public static async Task<string> CopyToWavAsync(FileResult selectedFile, CancellationToken cancellationToken)
    {
        var extension = Path.GetExtension(selectedFile.FileName);
        if (!extension.Equals(".wav", StringComparison.OrdinalIgnoreCase) &&
            !extension.Equals(".mp3", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Selecione um arquivo WAV ou MP3.");
        }

        var inputPath = Path.Combine(FileSystem.CacheDirectory, $"audio-input-{Guid.NewGuid():N}{extension}");
        var wavPath = extension.Equals(".mp3", StringComparison.OrdinalIgnoreCase)
            ? Path.ChangeExtension(inputPath, ".wav")
            : inputPath;

        try
        {
            await using (var source = await selectedFile.OpenReadAsync())
            await using (var destination = File.Create(inputPath))
            {
                await source.CopyToAsync(destination, cancellationToken);
            }

            if (extension.Equals(".mp3", StringComparison.OrdinalIgnoreCase))
            {
                await Task.Run(() => ConvertMp3ToWav(inputPath, wavPath, cancellationToken), cancellationToken);
                File.Delete(inputPath);
            }

            return wavPath;
        }
        catch
        {
            if (File.Exists(inputPath))
            {
                File.Delete(inputPath);
            }
            if (wavPath != inputPath && File.Exists(wavPath))
            {
                File.Delete(wavPath);
            }
            throw;
        }
    }

    private static void ConvertMp3ToWav(string inputPath, string outputPath, CancellationToken cancellationToken)
    {
        using var extractor = new MediaExtractor();
        extractor.SetDataSource(inputPath);

        var audioTrack = -1;
        string? mimeType = null;
        MediaFormat? inputFormat = null;
        for (var index = 0; index < extractor.TrackCount; index++)
        {
            var candidate = extractor.GetTrackFormat(index);
            var candidateMime = candidate.GetString(MediaFormat.KeyMime);
            if (candidateMime?.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) == true)
            {
                audioTrack = index;
                mimeType = candidateMime;
                inputFormat = candidate;
                break;
            }
            candidate.Dispose();
        }

        if (audioTrack < 0 || mimeType is null || inputFormat is null)
        {
            throw new InvalidDataException("O MP3 não contém uma faixa de áudio compatível.");
        }

        extractor.SelectTrack(audioTrack);
        inputFormat.SetInteger(MediaFormat.KeyPcmEncoding, (int)Encoding.Pcm16bit);
        using var decoder = MediaCodec.CreateDecoderByType(mimeType);
        decoder.Configure(inputFormat, null, null, MediaCodecConfigFlags.None);
        decoder.Start();

        var outputFormat = inputFormat;
        var sampleRate = outputFormat.GetInteger(MediaFormat.KeySampleRate);
        var channels = outputFormat.GetInteger(MediaFormat.KeyChannelCount);
        ValidatePcmFormat(sampleRate, channels);

        using var outputStream = File.Create(outputPath);
        using var writer = new BinaryWriter(outputStream, System.Text.Encoding.ASCII, leaveOpen: true);
        WriteWaveHeader(writer, sampleRate, channels, 0);
        outputStream.Position = 44;

        var bufferInfo = new MediaCodec.BufferInfo();
        var inputEnded = false;
        var outputEnded = false;
        long dataLength = 0;
        while (!outputEnded)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!inputEnded)
            {
                var inputIndex = decoder.DequeueInputBuffer(10_000);
                if (inputIndex >= 0)
                {
                    var inputBuffer = decoder.GetInputBuffer(inputIndex)
                        ?? throw new InvalidOperationException("O decodificador não disponibilizou um buffer de entrada.");
                    inputBuffer.Clear();
                    var sampleSize = extractor.ReadSampleData(inputBuffer, 0);
                    if (sampleSize < 0)
                    {
                        decoder.QueueInputBuffer(inputIndex, 0, 0, 0, MediaCodecBufferFlags.EndOfStream);
                        inputEnded = true;
                    }
                    else
                    {
                        decoder.QueueInputBuffer(inputIndex, 0, sampleSize, extractor.SampleTime, MediaCodecBufferFlags.None);
                        extractor.Advance();
                    }
                }
            }

            var outputIndex = decoder.DequeueOutputBuffer(bufferInfo, 10_000);
            if (outputIndex == (int)MediaCodecInfoState.OutputFormatChanged)
            {
                outputFormat = decoder.OutputFormat;
                sampleRate = outputFormat.GetInteger(MediaFormat.KeySampleRate);
                channels = outputFormat.GetInteger(MediaFormat.KeyChannelCount);
                ValidatePcmFormat(sampleRate, channels);
            }
            else if (outputIndex >= 0)
            {
                if (bufferInfo.Size > 0)
                {
                    var outputBuffer = decoder.GetOutputBuffer(outputIndex)
                        ?? throw new InvalidOperationException("O decodificador não disponibilizou um buffer de áudio.");
                    outputBuffer.Position(bufferInfo.Offset);
                    var pcm = new byte[bufferInfo.Size];
                    outputBuffer.Get(pcm, 0, pcm.Length);
                    if (pcm.Length % (channels * sizeof(short)) != 0)
                    {
                        throw new InvalidDataException("O MP3 foi decodificado em um formato PCM incompleto.");
                    }
                    var maximumDataLength = (long)sampleRate * channels * sizeof(short) * 60 * 120;
                    if (dataLength + pcm.Length > maximumDataLength || dataLength + pcm.Length > uint.MaxValue - 36L)
                    {
                        throw new InvalidDataException("O aplicativo aceita MP3 de até 2 horas que caibam em um WAV padrão.");
                    }
                    outputStream.Write(pcm);
                    dataLength = checked(dataLength + pcm.Length);
                }

                outputEnded = (bufferInfo.Flags & MediaCodecBufferFlags.EndOfStream) != 0;
                decoder.ReleaseOutputBuffer(outputIndex, false);
            }
        }

        if (dataLength == 0)
        {
            throw new InvalidDataException("Não foi possível decodificar o áudio do MP3.");
        }

        outputStream.Position = 0;
        WriteWaveHeader(writer, sampleRate, channels, dataLength);
        writer.Flush();
    }

    private static void ValidatePcmFormat(int sampleRate, int channels)
    {
        if (sampleRate is < 8000 or > 96000 || channels is < 1 or > 2)
        {
            throw new InvalidDataException("O MP3 precisa ser mono ou estéreo, com taxa de amostragem entre 8 e 96 kHz.");
        }
    }

    private static void WriteWaveHeader(BinaryWriter writer, int sampleRate, int channels, long dataLength)
    {
        writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(checked((uint)(36 + dataLength)));
        writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
        writer.Write(16);
        writer.Write((ushort)1);
        writer.Write((ushort)channels);
        writer.Write(sampleRate);
        writer.Write(sampleRate * channels * sizeof(short));
        writer.Write((ushort)(channels * sizeof(short)));
        writer.Write((ushort)16);
        writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));
        writer.Write(checked((uint)dataLength));
    }
}
