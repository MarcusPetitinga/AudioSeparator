//using System.Diagnostics;
//using System.Globalization;

//namespace AudioSeparatorApp.Services
//{
//    public class AudioSeparationService
//    {
//        private readonly IWebHostEnvironment _environment;
//        private readonly IConfiguration _configuration;
//        private readonly AudioSettingsStore _settingsStore;

//        public AudioSeparationService(IWebHostEnvironment environment, IConfiguration configuration, AudioSettingsStore settingsStore)
//        {
//            _environment = environment;
//            _configuration = configuration;
//            _settingsStore = settingsStore;
//        }

//        public async Task<string> SeparateAudioAsync(string inputPath)
//        {
//            if (!File.Exists(inputPath))
//            {
//                throw new FileNotFoundException("O arquivo de áudio não foi encontrado.", inputPath);
//            }

//            var outputDir = Path.Combine(_environment.WebRootPath, "outputs", "separated", Guid.NewGuid().ToString("N"));
//            Directory.CreateDirectory(outputDir);

//            var scriptCandidates = new[]
//            {
//                Path.Combine(AppContext.BaseDirectory, "Python", "separate.py"),
//                Path.Combine(_environment.ContentRootPath, "Python", "separate.py")
//            };
//            var scriptPath = scriptCandidates.FirstOrDefault(File.Exists);
//            if (scriptPath is null)
//            {
//                throw new FileNotFoundException($"O script de separação não foi encontrado. Caminhos verificados: {string.Join("; ", scriptCandidates)}");
//            }

//            var startInfo = CreateProcessStartInfo(GetPythonExecutable());
//            startInfo.WorkingDirectory = AppContext.BaseDirectory;
//            startInfo.Environment["TORCH_HOME"] = Path.Combine(AppContext.BaseDirectory, "models");
//            var settings = await _settingsStore.GetAsync();
//            startInfo.Environment["AUDIO_SEPARATOR_FAST"] = settings.FastSeparation ? "1" : "0";
//            startInfo.ArgumentList.Add(scriptPath);
//            startInfo.ArgumentList.Add(inputPath);
//            startInfo.ArgumentList.Add(outputDir);
//            try
//            {
//                await RunProcessAsync(startInfo, "A separação de faixas falhou.");

//                if (!Directory.EnumerateFiles(outputDir, "*.wav").Any())
//                {
//                    throw new InvalidOperationException("O Demucs terminou sem gerar faixas WAV.");
//                }

//                return outputDir;
//            }
//            catch
//            {
//                if (Directory.Exists(outputDir))
//                {
//                    Directory.Delete(outputDir, recursive: true);
//                }
//                throw;
//            }
//        }

//        public async Task<string> ConvertToMp3Async(string inputPath)
//        {
//            if (!File.Exists(inputPath))
//            {
//                throw new FileNotFoundException("O arquivo de áudio não foi encontrado.", inputPath);
//            }

//            var outputPath = Path.ChangeExtension(inputPath, ".mp3");
//            var startInfo = CreateProcessStartInfo(GetFfmpegExecutable());
//            startInfo.ArgumentList.Add("-y");
//            startInfo.ArgumentList.Add("-i");
//            startInfo.ArgumentList.Add(inputPath);
//            startInfo.ArgumentList.Add(outputPath);
//            await RunProcessAsync(startInfo, "A conversão para MP3 falhou.");
//            return outputPath;
//        }

//        public async Task BuildRepertoireAsync(
//            IReadOnlyList<string> inputPaths,
//            IReadOnlyList<TimeSpan> startTimes,
//            IReadOnlyList<TimeSpan> endTimes,
//            IReadOnlyList<TimeSpan> timelineStarts,
//            IReadOnlyList<int> trackNumbers,
//            IReadOnlyList<int> volumePercentages,
//            IReadOnlyList<bool> silencedSegments,
//            string outputPath)
//        {
//            if (inputPaths.Count == 0 || inputPaths.Count != startTimes.Count || inputPaths.Count != endTimes.Count
//                || inputPaths.Count != timelineStarts.Count || inputPaths.Count != trackNumbers.Count
//                || inputPaths.Count != volumePercentages.Count || inputPaths.Count != silencedSegments.Count)
//            {
//                throw new InvalidOperationException("Adicione pelo menos um trecho de áudio válido.");
//            }

//            var totalDuration = TimeSpan.Zero;
//            for (var index = 0; index < inputPaths.Count; index++)
//            {
//                if ((!silencedSegments[index] && !File.Exists(inputPaths[index])) || startTimes[index] < TimeSpan.Zero
//                    || endTimes[index] <= startTimes[index] || timelineStarts[index] < TimeSpan.Zero || trackNumbers[index] is < 1 or > 4
//                    || volumePercentages[index] is < 0 or > 100)
//                {
//                    throw new InvalidOperationException("Confira os arquivos, tempos e faixas dos trechos.");
//                }

//                var segmentEnd = timelineStarts[index] + endTimes[index] - startTimes[index];
//                if (segmentEnd > totalDuration)
//                {
//                    totalDuration = segmentEnd;
//                }
//            }
//            if (totalDuration > TimeSpan.FromHours(2))
//            {
//                throw new InvalidOperationException("A duração total do repertório não pode ultrapassar 2 horas.");
//            }

//            Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
//            var filterParts = new List<string>();
//            var startInfo = CreateProcessStartInfo(GetFfmpegExecutable());
//            startInfo.ArgumentList.Add("-y");
//            var inputIndex = 0;
//            for (var index = 0; index < inputPaths.Count; index++)
//            {
//                var durationSeconds = (endTimes[index] - startTimes[index]).TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture);
//                var delayMilliseconds = (long)timelineStarts[index].TotalMilliseconds;
//                if (silencedSegments[index])
//                {
//                    filterParts.Add($"anullsrc=channel_layout=stereo:sample_rate=44100,atrim=duration={durationSeconds},asetpts=PTS-STARTPTS,adelay={delayMilliseconds}|{delayMilliseconds}[a{index}]");
//                    continue;
//                }

//                startInfo.ArgumentList.Add("-ss");
//                startInfo.ArgumentList.Add(startTimes[index].TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture));
//                startInfo.ArgumentList.Add("-t");
//                startInfo.ArgumentList.Add(durationSeconds);
//                startInfo.ArgumentList.Add("-i");
//                startInfo.ArgumentList.Add(inputPaths[index]);
//                var volume = (volumePercentages[index] / 100d).ToString("0.##", CultureInfo.InvariantCulture);
//                filterParts.Add($"[{inputIndex}:a]asetpts=PTS-STARTPTS,aformat=sample_rates=44100:channel_layouts=stereo,volume={volume},adelay={delayMilliseconds}|{delayMilliseconds}[a{index}]");
//                inputIndex++;
//            }

//            var trackLabels = new List<string>();
//            foreach (var track in trackNumbers.Distinct().OrderBy(track => track))
//            {
//                var clipLabels = string.Concat(Enumerable.Range(0, inputPaths.Count).Where(index => trackNumbers[index] == track).Select(index => $"[a{index}]"));
//                var clipCount = trackNumbers.Count(number => number == track);
//                var label = $"track{track}";
//                filterParts.Add($"{clipLabels}amix=inputs={clipCount}:duration=longest:normalize=0[{label}]");
//                trackLabels.Add($"[{label}]");
//            }
//            filterParts.Add($"{string.Concat(trackLabels)}amix=inputs={trackLabels.Count}:duration=longest:normalize=0[repertoire]");
//            startInfo.ArgumentList.Add("-filter_complex");
//            startInfo.ArgumentList.Add(string.Join(";", filterParts));
//            startInfo.ArgumentList.Add("-map");
//            startInfo.ArgumentList.Add("[repertoire]");
//            startInfo.ArgumentList.Add("-codec:a");
//            startInfo.ArgumentList.Add("libmp3lame");
//            startInfo.ArgumentList.Add("-qscale:a");
//            startInfo.ArgumentList.Add("2");
//            startInfo.ArgumentList.Add(outputPath);
//            await RunProcessAsync(startInfo, "Não foi possível montar o repertório de áudio.");
//        }

//        public async Task<string> MixTracksAsync(string inputDir, List<string> tracksToRemove)
//        {
//            if (!Directory.Exists(inputDir))
//            {
//                throw new DirectoryNotFoundException("A pasta das faixas não foi encontrada.");
//            }

//            var removedTracks = new HashSet<string>(tracksToRemove, StringComparer.OrdinalIgnoreCase);
//            var keepTracks = Directory.GetFiles(inputDir, "*.wav")
//                .Where(path => !string.Equals(Path.GetFileName(path), "final_output.wav", StringComparison.OrdinalIgnoreCase))
//                .Where(path => !removedTracks.Contains(Path.GetFileName(path)))
//                .ToList();

//            if (keepTracks.Count == 0)
//            {
//                throw new InvalidOperationException("Selecione pelo menos uma faixa para manter.");
//            }

//            var wavOutput = Path.Combine(inputDir, "final_output.wav");
//            var mp3Output = Path.Combine(inputDir, "final_output.mp3");
//            var wavStartInfo = CreateProcessStartInfo(GetFfmpegExecutable());
//            wavStartInfo.ArgumentList.Add("-y");
//            foreach (var track in keepTracks)
//            {
//                wavStartInfo.ArgumentList.Add("-i");
//                wavStartInfo.ArgumentList.Add(track);
//            }
//            wavStartInfo.ArgumentList.Add("-filter_complex");
//            wavStartInfo.ArgumentList.Add($"amix=inputs={keepTracks.Count}:duration=longest");
//            wavStartInfo.ArgumentList.Add(wavOutput);
//            await RunProcessAsync(wavStartInfo, "A mixagem das faixas falhou.");

//            var mp3StartInfo = CreateProcessStartInfo(GetFfmpegExecutable());
//            mp3StartInfo.ArgumentList.Add("-y");
//            mp3StartInfo.ArgumentList.Add("-i");
//            mp3StartInfo.ArgumentList.Add(wavOutput);
//            mp3StartInfo.ArgumentList.Add("-codec:a");
//            mp3StartInfo.ArgumentList.Add("libmp3lame");
//            mp3StartInfo.ArgumentList.Add("-qscale:a");
//            mp3StartInfo.ArgumentList.Add("2");
//            mp3StartInfo.ArgumentList.Add(mp3Output);
//            await RunProcessAsync(mp3StartInfo, "A exportação para MP3 falhou.");
//            return mp3Output;
//        }

//        private string GetPythonExecutable()
//        {
//            var configuredPath = _configuration["Audio:PythonExecutable"];
//            if (!string.IsNullOrWhiteSpace(configuredPath))
//            {
//                return configuredPath;
//            }

//            var bundledPath = Path.Combine(AppContext.BaseDirectory, "python", "python.exe");
//            return OperatingSystem.IsWindows() && File.Exists(bundledPath)
//                ? bundledPath
//                : OperatingSystem.IsWindows() ? "python" : "python3";
//        }

//        public string GetFfmpegExecutablePath() => GetFfmpegExecutable();

//        private string GetFfmpegExecutable()
//        {
//            var configuredPath = _configuration["Audio:FfmpegExecutable"];
//            if (!string.IsNullOrWhiteSpace(configuredPath))
//            {
//                return configuredPath;
//            }

//            var fileName = OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";
//            var bundledPath = Path.Combine(AppContext.BaseDirectory, "ffmpeg", "bin", fileName);
//            return File.Exists(bundledPath) ? bundledPath : "ffmpeg";
//        }

//        private ProcessStartInfo CreateProcessStartInfo(string executable)
//        {
//            var startInfo = new ProcessStartInfo(executable)
//            {
//                RedirectStandardOutput = true,
//                RedirectStandardError = true,
//                UseShellExecute = false,
//                CreateNoWindow = true
//            };
//            var ffmpegDirectory = Path.GetDirectoryName(GetFfmpegExecutable());
//            if (!string.IsNullOrEmpty(ffmpegDirectory))
//            {
//                startInfo.Environment["PATH"] = ffmpegDirectory + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
//            }
//            return startInfo;
//        }

//        private static async Task RunProcessAsync(ProcessStartInfo startInfo, string failureMessage)
//        {
//            using var process = new Process { StartInfo = startInfo };
//            process.Start();
//            var outputTask = process.StandardOutput.ReadToEndAsync();
//            var errorTask = process.StandardError.ReadToEndAsync();
//            await process.WaitForExitAsync();
//            var output = await outputTask;
//            var error = await errorTask;
//            if (process.ExitCode != 0)
//            {
//                var details = string.IsNullOrWhiteSpace(error) ? output : error;
//                throw new InvalidOperationException($"{failureMessage} {details.Trim()}");
//            }
//        }
//    }
//}

using System.Diagnostics;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;

namespace AudioSeparatorApp.Services
{
    public class AudioSeparationService
    {
        private const int MaxSegments = 100;
        private const int MaxTracks = 20;
        private const int AudioSampleRate = 44100;

        private readonly IWebHostEnvironment _environment;
        private readonly IConfiguration _configuration;
        private readonly AudioSettingsStore _settingsStore;

        public AudioSeparationService(
            IWebHostEnvironment environment,
            IConfiguration configuration,
            AudioSettingsStore settingsStore)
        {
            _environment = environment;
            _configuration = configuration;
            _settingsStore = settingsStore;
        }

        public async Task<string> SeparateAudioAsync(string inputPath)
        {
            if (!File.Exists(inputPath))
            {
                throw new FileNotFoundException(
                    "O arquivo de áudio não foi encontrado.",
                    inputPath);
            }

            var outputDir = Path.Combine(
                _environment.WebRootPath,
                "outputs",
                "separated",
                Guid.NewGuid().ToString("N"));

            Directory.CreateDirectory(outputDir);

            var scriptCandidates = new[]
            {
                Path.Combine(AppContext.BaseDirectory, "Python", "separate.py"),
                Path.Combine(_environment.ContentRootPath, "Python", "separate.py")
            };

            var scriptPath = scriptCandidates.FirstOrDefault(File.Exists);

            if (scriptPath is null)
            {
                throw new FileNotFoundException(
                    $"O script de separação não foi encontrado. " +
                    $"Caminhos verificados: {string.Join("; ", scriptCandidates)}");
            }

            var startInfo = CreateProcessStartInfo(GetPythonExecutable());

            startInfo.WorkingDirectory = AppContext.BaseDirectory;
            startInfo.Environment["TORCH_HOME"] =
                Path.Combine(AppContext.BaseDirectory, "models");

            var settings = await _settingsStore.GetAsync();

            startInfo.Environment["AUDIO_SEPARATOR_FAST"] =
                settings.FastSeparation ? "1" : "0";

            startInfo.ArgumentList.Add(scriptPath);
            startInfo.ArgumentList.Add(inputPath);
            startInfo.ArgumentList.Add(outputDir);

            try
            {
                await RunProcessAsync(
                    startInfo,
                    "A separação de faixas falhou.");

                if (!Directory.EnumerateFiles(outputDir, "*.wav").Any())
                {
                    throw new InvalidOperationException(
                        "O Demucs terminou sem gerar faixas WAV.");
                }

                return outputDir;
            }
            catch
            {
                if (Directory.Exists(outputDir))
                {
                    Directory.Delete(outputDir, recursive: true);
                }

                throw;
            }
        }

        public async Task<string> ConvertToMp3Async(string inputPath)
        {
            if (!File.Exists(inputPath))
            {
                throw new FileNotFoundException(
                    "O arquivo de áudio não foi encontrado.",
                    inputPath);
            }

            var outputPath = Path.ChangeExtension(inputPath, ".mp3");

            var startInfo = CreateProcessStartInfo(GetFfmpegExecutable());

            startInfo.ArgumentList.Add("-y");
            startInfo.ArgumentList.Add("-i");
            startInfo.ArgumentList.Add(inputPath);
            startInfo.ArgumentList.Add(outputPath);

            await RunProcessAsync(
                startInfo,
                "A conversão para MP3 falhou.");

            return outputPath;
        }

        public async Task BuildRepertoireAsync(
            IReadOnlyList<string> inputPaths,
            IReadOnlyList<TimeSpan> startTimes,
            IReadOnlyList<TimeSpan> endTimes,
            IReadOnlyList<TimeSpan> timelineStarts,
            IReadOnlyList<int> trackNumbers,
            IReadOnlyList<int> volumePercentages,
            IReadOnlyList<bool> silencedSegments,
            string outputPath)
        {
            if (inputPaths == null ||
                startTimes == null ||
                endTimes == null ||
                timelineStarts == null ||
                trackNumbers == null ||
                volumePercentages == null ||
                silencedSegments == null)
            {
                throw new InvalidOperationException(
                    "Os dados dos trechos de áudio são inválidos.");
            }

            var count = inputPaths.Count;

            if (count < 1 || count > MaxSegments)
            {
                throw new InvalidOperationException(
                    $"O repertório deve possuir entre 1 e {MaxSegments} trechos.");
            }

            if (startTimes.Count != count ||
                endTimes.Count != count ||
                timelineStarts.Count != count ||
                trackNumbers.Count != count ||
                volumePercentages.Count != count ||
                silencedSegments.Count != count)
            {
                throw new InvalidOperationException(
                    "Os dados dos trechos de áudio estão inconsistentes.");
            }

            var usedTracks = trackNumbers.Distinct().ToList();

            if (usedTracks.Count > MaxTracks)
            {
                throw new InvalidOperationException(
                    $"O repertório pode utilizar no máximo {MaxTracks} faixas.");
            }

            var totalDuration = TimeSpan.Zero;

            for (var index = 0; index < count; index++)
            {
                if (string.IsNullOrWhiteSpace(inputPaths[index]))
                {
                    throw new InvalidOperationException(
                        $"O arquivo do trecho {index + 1} é inválido.");
                }

                if (!silencedSegments[index] &&
                    !File.Exists(inputPaths[index]))
                {
                    throw new FileNotFoundException(
                        $"O arquivo do trecho {index + 1} não foi encontrado.",
                        inputPaths[index]);
                }

                if (startTimes[index] < TimeSpan.Zero ||
                    endTimes[index] <= startTimes[index] ||
                    endTimes[index] > TimeSpan.FromHours(2))
                {
                    throw new InvalidOperationException(
                        $"Os tempos do trecho {index + 1} são inválidos.");
                }

                if (timelineStarts[index] < TimeSpan.Zero)
                {
                    throw new InvalidOperationException(
                        $"A posição na mixagem do trecho {index + 1} é inválida.");
                }

                if (trackNumbers[index] is < 1 or > MaxTracks)
                {
                    throw new InvalidOperationException(
                        $"O trecho {index + 1} deve estar entre as faixas 1 e {MaxTracks}.");
                }

                if (volumePercentages[index] is < 0 or > 100)
                {
                    throw new InvalidOperationException(
                        $"O volume do trecho {index + 1} deve estar entre 0 e 100%.");
                }

                var segmentDuration =
                    endTimes[index] - startTimes[index];

                var segmentEnd =
                    timelineStarts[index] + segmentDuration;

                if (segmentEnd > totalDuration)
                {
                    totalDuration = segmentEnd;
                }
            }

            if (totalDuration > TimeSpan.FromHours(2))
            {
                throw new InvalidOperationException(
                    "A duração total do repertório não pode ultrapassar 2 horas.");
            }

            var outputDirectory = Path.GetDirectoryName(outputPath);

            if (string.IsNullOrWhiteSpace(outputDirectory))
            {
                throw new InvalidOperationException(
                    "O diretório de saída da mixagem é inválido.");
            }

            Directory.CreateDirectory(outputDirectory);

            var startInfo = CreateProcessStartInfo(GetFfmpegExecutable());

            startInfo.ArgumentList.Add("-y");

            // Reduz o uso de threads durante o processamento
            // de projetos com muitos clipes.
            startInfo.ArgumentList.Add("-filter_complex_threads");
            startInfo.ArgumentList.Add("2");

            var filterParts = new List<string>();

            var inputIndex = 0;

            var clipLabels = new Dictionary<int, string>();

            for (var index = 0; index < count; index++)
            {
                var durationSeconds =
                    (endTimes[index] - startTimes[index])
                    .TotalSeconds
                    .ToString("0.###", CultureInfo.InvariantCulture);

                var delayMilliseconds =
                    (long)timelineStarts[index].TotalMilliseconds;

                var label = $"a{index}";

                if (silencedSegments[index])
                {
                    // Mantém a duração e a posição do trecho,
                    // mas substitui seu conteúdo por silêncio.
                    filterParts.Add(
                        $"anullsrc=channel_layout=stereo:" +
                        $"sample_rate={AudioSampleRate}," +
                        $"atrim=duration={durationSeconds}," +
                        $"asetpts=PTS-STARTPTS," +
                        $"adelay={delayMilliseconds}|{delayMilliseconds}" +
                        $"[{label}]");
                }
                else
                {
                    startInfo.ArgumentList.Add("-ss");
                    startInfo.ArgumentList.Add(
                        startTimes[index].TotalSeconds.ToString(
                            "0.###",
                            CultureInfo.InvariantCulture));

                    startInfo.ArgumentList.Add("-t");
                    startInfo.ArgumentList.Add(durationSeconds);

                    startInfo.ArgumentList.Add("-i");
                    startInfo.ArgumentList.Add(inputPaths[index]);

                    var volume =
                        (volumePercentages[index] / 100d)
                        .ToString("0.##", CultureInfo.InvariantCulture);

                    filterParts.Add(
                        $"[{inputIndex}:a]" +
                        $"asetpts=PTS-STARTPTS," +
                        $"aformat=sample_rates={AudioSampleRate}:" +
                        $"channel_layouts=stereo," +
                        $"volume={volume}," +
                        $"adelay={delayMilliseconds}|{delayMilliseconds}" +
                        $"[{label}]");

                    inputIndex++;
                }

                clipLabels[index] = label;
            }

            // Primeiro, mistura os clipes pertencentes a cada faixa.
            // Os clipes mantêm suas posições na linha do tempo,
            // permitindo sobreposição dentro da mesma faixa.
            var trackLabels = new List<string>();

            foreach (var track in usedTracks.OrderBy(track => track))
            {
                var indexes = Enumerable.Range(0, count)
                    .Where(index => trackNumbers[index] == track)
                    .ToList();

                var labels = string.Concat(
                    indexes.Select(index => $"[{clipLabels[index]}]"));

                var trackLabel = $"track{track}";

                if (indexes.Count == 1)
                {
                    filterParts.Add(
                        $"{labels}anull[{trackLabel}]");
                }
                else
                {
                    filterParts.Add(
                        $"{labels}" +
                        $"amix=inputs={indexes.Count}:" +
                        $"duration=longest:" +
                        $"normalize=0" +
                        $"[{trackLabel}]");
                }

                trackLabels.Add($"[{trackLabel}]");
            }

            // Depois, mistura todas as faixas simultaneamente.
            // Assim, áudios em faixas diferentes também podem se sobrepor.
            if (trackLabels.Count == 1)
            {
                filterParts.Add(
                    $"{trackLabels[0]}" +
                    $"alimiter=limit=0.95" +
                    $"[repertoire]");
            }
            else
            {
                filterParts.Add(
                    $"{string.Concat(trackLabels)}" +
                    $"amix=inputs={trackLabels.Count}:" +
                    $"duration=longest:" +
                    $"normalize=0," +
                    $"alimiter=limit=0.95" +
                    $"[repertoire]");
            }

            startInfo.ArgumentList.Add("-filter_complex");
            startInfo.ArgumentList.Add(
                string.Join(";", filterParts));

            startInfo.ArgumentList.Add("-map");
            startInfo.ArgumentList.Add("[repertoire]");

            startInfo.ArgumentList.Add("-t");
            startInfo.ArgumentList.Add(
                totalDuration.TotalSeconds.ToString(
                    "0.###",
                    CultureInfo.InvariantCulture));

            startInfo.ArgumentList.Add("-ar");
            startInfo.ArgumentList.Add(AudioSampleRate.ToString());

            startInfo.ArgumentList.Add("-ac");
            startInfo.ArgumentList.Add("2");

            startInfo.ArgumentList.Add("-codec:a");
            startInfo.ArgumentList.Add("libmp3lame");

            startInfo.ArgumentList.Add("-qscale:a");
            startInfo.ArgumentList.Add("2");

            startInfo.ArgumentList.Add(outputPath);

            await RunProcessAsync(
                startInfo,
                "Não foi possível montar o repertório de áudio.");
        }

        public async Task<string> MixTracksAsync(
            string inputDir,
            List<string> tracksToRemove)
        {
            if (!Directory.Exists(inputDir))
            {
                throw new DirectoryNotFoundException(
                    "A pasta das faixas não foi encontrada.");
            }

            var removedTracks = new HashSet<string>(
                tracksToRemove ?? new List<string>(),
                StringComparer.OrdinalIgnoreCase);

            var keepTracks = Directory.GetFiles(inputDir, "*.wav")
                .Where(path =>
                    !string.Equals(
                        Path.GetFileName(path),
                        "final_output.wav",
                        StringComparison.OrdinalIgnoreCase))
                .Where(path =>
                    !removedTracks.Contains(Path.GetFileName(path)))
                .ToList();

            if (keepTracks.Count == 0)
            {
                throw new InvalidOperationException(
                    "Selecione pelo menos uma faixa para manter.");
            }

            var wavOutput = Path.Combine(
                inputDir,
                "final_output.wav");

            var mp3Output = Path.Combine(
                inputDir,
                "final_output.mp3");

            var wavStartInfo = CreateProcessStartInfo(
                GetFfmpegExecutable());

            wavStartInfo.ArgumentList.Add("-y");

            foreach (var track in keepTracks)
            {
                wavStartInfo.ArgumentList.Add("-i");
                wavStartInfo.ArgumentList.Add(track);
            }

            wavStartInfo.ArgumentList.Add("-filter_complex");

            wavStartInfo.ArgumentList.Add(
                $"amix=inputs={keepTracks.Count}:" +
                "duration=longest," +
                "alimiter=limit=0.95");

            wavStartInfo.ArgumentList.Add(wavOutput);

            await RunProcessAsync(
                wavStartInfo,
                "A mixagem das faixas falhou.");

            var mp3StartInfo = CreateProcessStartInfo(
                GetFfmpegExecutable());

            mp3StartInfo.ArgumentList.Add("-y");
            mp3StartInfo.ArgumentList.Add("-i");
            mp3StartInfo.ArgumentList.Add(wavOutput);
            mp3StartInfo.ArgumentList.Add("-codec:a");
            mp3StartInfo.ArgumentList.Add("libmp3lame");
            mp3StartInfo.ArgumentList.Add("-qscale:a");
            mp3StartInfo.ArgumentList.Add("2");
            mp3StartInfo.ArgumentList.Add(mp3Output);

            await RunProcessAsync(
                mp3StartInfo,
                "A exportação para MP3 falhou.");

            return mp3Output;
        }

        private string GetPythonExecutable()
        {
            var configuredPath =
                _configuration["Audio:PythonExecutable"];

            if (!string.IsNullOrWhiteSpace(configuredPath))
            {
                return configuredPath;
            }

            var bundledPath = Path.Combine(
                AppContext.BaseDirectory,
                "python",
                "python.exe");

            return OperatingSystem.IsWindows() && File.Exists(bundledPath)
                ? bundledPath
                : OperatingSystem.IsWindows()
                    ? "python"
                    : "python3";
        }

        public string GetFfmpegExecutablePath() =>
            GetFfmpegExecutable();

        private string GetFfmpegExecutable()
        {
            var configuredPath =
                _configuration["Audio:FfmpegExecutable"];

            if (!string.IsNullOrWhiteSpace(configuredPath))
            {
                return configuredPath;
            }

            var fileName = OperatingSystem.IsWindows()
                ? "ffmpeg.exe"
                : "ffmpeg";

            var bundledPath = Path.Combine(
                AppContext.BaseDirectory,
                "ffmpeg",
                "bin",
                fileName);

            return File.Exists(bundledPath)
                ? bundledPath
                : "ffmpeg";
        }

        private ProcessStartInfo CreateProcessStartInfo(
            string executable)
        {
            var startInfo = new ProcessStartInfo(executable)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            var ffmpegDirectory =
                Path.GetDirectoryName(GetFfmpegExecutable());

            if (!string.IsNullOrEmpty(ffmpegDirectory))
            {
                startInfo.Environment["PATH"] =
                    ffmpegDirectory +
                    Path.PathSeparator +
                    Environment.GetEnvironmentVariable("PATH");
            }

            return startInfo;
        }

        private static async Task RunProcessAsync(
            ProcessStartInfo startInfo,
            string failureMessage)
        {
            using var process = new Process
            {
                StartInfo = startInfo
            };

            process.Start();

            var outputTask =
                process.StandardOutput.ReadToEndAsync();

            var errorTask =
                process.StandardError.ReadToEndAsync();

            await process.WaitForExitAsync();

            var output = await outputTask;
            var error = await errorTask;

            if (process.ExitCode != 0)
            {
                var details = string.IsNullOrWhiteSpace(error)
                    ? output
                    : error;

                throw new InvalidOperationException(
                    $"{failureMessage} {details.Trim()}");
            }
        }
    }
}
