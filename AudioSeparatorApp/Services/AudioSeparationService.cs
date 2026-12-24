using System.Diagnostics;

namespace AudioSeparatorApp.Services
{
    public class AudioSeparationService
    {
        private readonly IWebHostEnvironment _environment;
        private readonly IConfiguration _configuration;

        public AudioSeparationService(IWebHostEnvironment environment, IConfiguration configuration)
        {
            _environment = environment;
            _configuration = configuration;
        }

        public async Task<string> SeparateAudioAsync(string inputPath)
        {
            if (!File.Exists(inputPath))
            {
                throw new FileNotFoundException("O arquivo de áudio não foi encontrado.", inputPath);
            }

            var outputDir = Path.Combine(_environment.WebRootPath, "outputs", "separated", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(outputDir);

            var scriptPath = Path.Combine(AppContext.BaseDirectory, "Python", "separate.py");
            if (!File.Exists(scriptPath))
            {
                throw new FileNotFoundException("O script de separação não foi incluído na instalação.", scriptPath);
            }

            var startInfo = CreateProcessStartInfo(GetPythonExecutable());
            startInfo.WorkingDirectory = AppContext.BaseDirectory;
            startInfo.Environment["TORCH_HOME"] = Path.Combine(AppContext.BaseDirectory, "models");
            startInfo.ArgumentList.Add(scriptPath);
            startInfo.ArgumentList.Add(inputPath);
            startInfo.ArgumentList.Add(outputDir);
            await RunProcessAsync(startInfo, "A separação de faixas falhou.");

            if (!Directory.EnumerateFiles(outputDir, "*.wav").Any())
            {
                throw new InvalidOperationException("O Demucs terminou sem gerar faixas WAV.");
            }

            return outputDir;
        }

        public async Task<string> ConvertToMp3Async(string inputPath)
        {
            if (!File.Exists(inputPath))
            {
                throw new FileNotFoundException("O arquivo de áudio não foi encontrado.", inputPath);
            }

            var outputPath = Path.ChangeExtension(inputPath, ".mp3");
            var startInfo = CreateProcessStartInfo(GetFfmpegExecutable());
            startInfo.ArgumentList.Add("-y");
            startInfo.ArgumentList.Add("-i");
            startInfo.ArgumentList.Add(inputPath);
            startInfo.ArgumentList.Add(outputPath);
            await RunProcessAsync(startInfo, "A conversão para MP3 falhou.");
            return outputPath;
        }

        public async Task<string> MixTracksAsync(string inputDir, List<string> tracksToRemove)
        {
            if (!Directory.Exists(inputDir))
            {
                throw new DirectoryNotFoundException("A pasta das faixas não foi encontrada.");
            }

            var removedTracks = new HashSet<string>(tracksToRemove, StringComparer.OrdinalIgnoreCase);
            var keepTracks = Directory.GetFiles(inputDir, "*.wav")
                .Where(path => !string.Equals(Path.GetFileName(path), "final_output.wav", StringComparison.OrdinalIgnoreCase))
                .Where(path => !removedTracks.Contains(Path.GetFileName(path)))
                .ToList();

            if (keepTracks.Count == 0)
            {
                throw new InvalidOperationException("Selecione pelo menos uma faixa para manter.");
            }

            var wavOutput = Path.Combine(inputDir, "final_output.wav");
            var mp3Output = Path.Combine(inputDir, "final_output.mp3");
            var wavStartInfo = CreateProcessStartInfo(GetFfmpegExecutable());
            wavStartInfo.ArgumentList.Add("-y");
            foreach (var track in keepTracks)
            {
                wavStartInfo.ArgumentList.Add("-i");
                wavStartInfo.ArgumentList.Add(track);
            }
            wavStartInfo.ArgumentList.Add("-filter_complex");
            wavStartInfo.ArgumentList.Add($"amix=inputs={keepTracks.Count}:duration=longest");
            wavStartInfo.ArgumentList.Add(wavOutput);
            await RunProcessAsync(wavStartInfo, "A mixagem das faixas falhou.");

            var mp3StartInfo = CreateProcessStartInfo(GetFfmpegExecutable());
            mp3StartInfo.ArgumentList.Add("-y");
            mp3StartInfo.ArgumentList.Add("-i");
            mp3StartInfo.ArgumentList.Add(wavOutput);
            mp3StartInfo.ArgumentList.Add("-codec:a");
            mp3StartInfo.ArgumentList.Add("libmp3lame");
            mp3StartInfo.ArgumentList.Add("-qscale:a");
            mp3StartInfo.ArgumentList.Add("2");
            mp3StartInfo.ArgumentList.Add(mp3Output);
            await RunProcessAsync(mp3StartInfo, "A exportação para MP3 falhou.");
            return mp3Output;
        }

        private string GetPythonExecutable()
        {
            var configuredPath = _configuration["Audio:PythonExecutable"];
            if (!string.IsNullOrWhiteSpace(configuredPath))
            {
                return configuredPath;
            }

            var bundledPath = Path.Combine(AppContext.BaseDirectory, "python", "python.exe");
            return OperatingSystem.IsWindows() && File.Exists(bundledPath)
                ? bundledPath
                : OperatingSystem.IsWindows() ? "python" : "python3";
        }

        private string GetFfmpegExecutable()
        {
            var configuredPath = _configuration["Audio:FfmpegExecutable"];
            if (!string.IsNullOrWhiteSpace(configuredPath))
            {
                return configuredPath;
            }

            var fileName = OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";
            var bundledPath = Path.Combine(AppContext.BaseDirectory, "ffmpeg", "bin", fileName);
            return File.Exists(bundledPath) ? bundledPath : "ffmpeg";
        }

        private ProcessStartInfo CreateProcessStartInfo(string executable)
        {
            var startInfo = new ProcessStartInfo(executable)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            var ffmpegDirectory = Path.GetDirectoryName(GetFfmpegExecutable());
            if (!string.IsNullOrEmpty(ffmpegDirectory))
            {
                startInfo.Environment["PATH"] = ffmpegDirectory + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
            }
            return startInfo;
        }

        private static async Task RunProcessAsync(ProcessStartInfo startInfo, string failureMessage)
        {
            using var process = new Process { StartInfo = startInfo };
            process.Start();
            var outputTask = process.StandardOutput.ReadToEndAsync();
            var errorTask = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            var output = await outputTask;
            var error = await errorTask;
            if (process.ExitCode != 0)
            {
                var details = string.IsNullOrWhiteSpace(error) ? output : error;
                throw new InvalidOperationException($"{failureMessage} {details.Trim()}");
            }
        }
    }
}
