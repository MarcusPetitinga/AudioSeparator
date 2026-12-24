using Microsoft.AspNetCore.Mvc;
using AudioSeparatorApp.Services;
using AudioSeparatorApp.Models;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using System.Text;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Collections.Generic;

namespace AudioSeparatorApp.Controllers
{
    public class AudioController : Controller
    {
        private readonly AudioSeparationService _audioService;
        private readonly AudioAnalysisService _analysisService;
        private readonly IWebHostEnvironment _env;

        public AudioController(AudioSeparationService audioService, AudioAnalysisService analysisService, IWebHostEnvironment env)
        {
            _audioService = audioService;
            _analysisService = analysisService;
            _env = env;
        }

        // GET: /Audio/Index
        public IActionResult Index() => View();

        [HttpGet]
        public IActionResult GerarCifra() => View();

        [HttpPost]
        [RequestSizeLimit(2_000_000_000)]
        [RequestFormLimits(MultipartBodyLengthLimit = 2_000_000_000)]
        public async Task<IActionResult> GerarCifra(IFormFile file)
        {
            var supportedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                { ".mp3", ".wav", ".flac", ".m4a", ".aac", ".ogg", ".opus", ".wma", ".mp4", ".mkv", ".webm" };
            if (file is null || file.Length == 0)
            {
                TempData["Error"] = "Selecione um arquivo de áudio válido.";
                return View();
            }

            var extension = Path.GetExtension(Path.GetFileName(file.FileName));
            if (!supportedExtensions.Contains(extension))
            {
                TempData["Error"] = "Selecione um arquivo de áudio válido (MP3, WAV, FLAC, M4A, AAC, OGG, OPUS ou WMA).";
                return View();
            }

            var tempDirectory = Path.Combine(Path.GetTempPath(), "AudioSeparatorApp", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDirectory);
            var audioPath = Path.Combine(tempDirectory, $"audio{extension}");
            try
            {
                await using (var stream = new FileStream(audioPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    await file.CopyToAsync(stream, HttpContext.RequestAborted);
                }

                var result = await _analysisService.AnalyzeAsync(audioPath, HttpContext.RequestAborted);
                return View("GerarCifra", result);
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or OperationCanceledException)
            {
                TempData["Error"] = $"Não foi possível gerar a letra e os acordes: {ex.Message}";
                return View();
            }
            finally
            {
                if (Directory.Exists(tempDirectory))
                {
                    Directory.Delete(tempDirectory, recursive: true);
                }
            }
        }

        // GET: /Audio/BuscarMusica
        [HttpGet]
        public IActionResult BuscarMusica() => View();

        // POST: /Audio/BuscarMusica
        [HttpPost]
        public async Task<IActionResult> BuscarMusica(string musica, string artista)
        {
            if (string.IsNullOrWhiteSpace(musica) || string.IsNullOrWhiteSpace(artista))
            {
                TempData["Error"] = "Informe o nome da música e do artista.";
                return View();
            }

            var downloaderCandidates = new[]
            {
                Path.Combine(AppContext.BaseDirectory, "YPT", "yt-dlp.exe"),
                Path.Combine(_env.ContentRootPath, "YPT", "yt-dlp.exe")
            };
            var downloader = downloaderCandidates.FirstOrDefault(System.IO.File.Exists);
            if (downloader is null)
            {
                TempData["Error"] = $"yt-dlp não foi encontrado. Caminhos verificados: {string.Join("; ", downloaderCandidates)}";
                return View();
            }

            var tempPath = Path.Combine(_env.ContentRootPath, "TempUploads", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempPath);
            try
            {
                var startInfo = new ProcessStartInfo(downloader)
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                startInfo.ArgumentList.Add("-x");
                startInfo.ArgumentList.Add("--audio-format");
                startInfo.ArgumentList.Add("mp3");
                startInfo.ArgumentList.Add("--no-playlist");
                var nodePath = Environment.GetEnvironmentVariable("PATH")?
                    .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
                    .Select(directory => Path.Combine(directory.Trim('"'), "node.exe"))
                    .FirstOrDefault(System.IO.File.Exists);
                if (nodePath is not null)
                {
                    startInfo.ArgumentList.Add("--js-runtimes");
                    startInfo.ArgumentList.Add($"node:{nodePath}");
                }
                var ffmpegPath = _audioService.GetFfmpegExecutablePath();
                if (System.IO.File.Exists(ffmpegPath))
                {
                    var ffmpegDirectory = Path.GetDirectoryName(ffmpegPath)!;
                    startInfo.ArgumentList.Add("--ffmpeg-location");
                    startInfo.ArgumentList.Add(ffmpegDirectory);
                    startInfo.Environment["PATH"] = ffmpegDirectory + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
                }
                startInfo.ArgumentList.Add("-o");
                startInfo.ArgumentList.Add(Path.Combine(tempPath, "audio.%(ext)s"));
                startInfo.ArgumentList.Add($"ytsearch1:{musica} {artista}");

                using var process = Process.Start(startInfo)
                    ?? throw new InvalidOperationException("Não foi possível iniciar yt-dlp.");
                var errorTask = process.StandardError.ReadToEndAsync();
                await process.WaitForExitAsync(HttpContext.RequestAborted);
                var error = await errorTask;
                if (process.ExitCode != 0)
                {
                    throw new InvalidOperationException($"A busca/download falhou: {error.Trim()}");
                }

                var downloadedFile = Directory.GetFiles(tempPath)
                    .FirstOrDefault(path => !path.EndsWith(".part", StringComparison.OrdinalIgnoreCase));
                if (downloadedFile is null)
                {
                    throw new FileNotFoundException("yt-dlp não gerou um arquivo de áudio.");
                }

                var uploadsPath = Path.Combine(_env.WebRootPath, "uploads");
                Directory.CreateDirectory(uploadsPath);
                var extension = Path.GetExtension(downloadedFile);
                var originalName = $"{Guid.NewGuid():N}{extension}";
                var originalPath = Path.Combine(uploadsPath, originalName);
                System.IO.File.Move(downloadedFile, originalPath);

                var outputPath = await _audioService.SeparateAudioAsync(originalPath);
                ViewBag.Folder = Path.GetRelativePath(_env.WebRootPath, outputPath).Replace('\\', '/');
                ViewBag.AudioOriginal = originalName;
                ViewBag.Musica = musica;
                ViewBag.Artista = artista;
                ViewBag.CifraUrl = BuildCifraClubUrl(musica, artista);
                return View("SelectTracks", GetTrackNames(outputPath));
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or OperationCanceledException)
            {
                TempData["Error"] = $"Não foi possível buscar/processar o áudio: {ex.Message}";
                return View();
            }
            finally
            {
                if (Directory.Exists(tempPath))
                {
                    Directory.Delete(tempPath, recursive: true);
                }
            }
        }

        private List<string> GetTrackNames(string outputPath) =>
            Directory.GetFiles(outputPath, "*.wav")
                .Where(path => !string.Equals(Path.GetFileName(path), "final_output.wav", StringComparison.OrdinalIgnoreCase))
                .Select(Path.GetFileName)
                .Where(name => name is not null)
                .Cast<string>()
                .OrderBy(name => name)
                .ToList();

        private string? ResolveOutputDirectory(string relativePath)
        {
            if (string.IsNullOrWhiteSpace(relativePath))
            {
                return null;
            }

            var outputRoot = Path.GetFullPath(Path.Combine(_env.WebRootPath, "outputs", "separated"));
            var fullPath = Path.GetFullPath(Path.Combine(_env.WebRootPath, relativePath));
            return fullPath.StartsWith(outputRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                && Directory.Exists(fullPath) ? fullPath : null;
        }

        [HttpGet]
        public IActionResult AudioEditor(string? source)
        {
            var model = new AudioEditorPageModel();
            if (!string.IsNullOrWhiteSpace(source))
            {
                var sourcePath = ResolveOriginalAudio(source);
                if (sourcePath is null)
                {
                    TempData["Error"] = "O áudio original não está disponível para edição. Carregue o arquivo novamente.";
                    return View(model);
                }

                model.Segments.Add(new AudioEditSegmentInput
                {
                    ExistingFileName = source,
                    StartTime = "00:00:00",
                    EndTime = "00:05:00"
                });
                ViewBag.SourceUrl = $"/uploads/{Uri.EscapeDataString(source)}";
            }
            return View(model);
        }

        [HttpPost]
        [RequestSizeLimit(2_000_000_000)]
        [RequestFormLimits(MultipartBodyLengthLimit = 2_000_000_000)]
        public async Task<IActionResult> AudioEditor(AudioEditorPageModel model)
        {
            ViewBag.Segments = model.Segments;
            var existingSource = model.Segments.FirstOrDefault(segment => !string.IsNullOrWhiteSpace(segment.ExistingFileName))?.ExistingFileName;
            if (ResolveOriginalAudio(existingSource) is not null)
            {
                ViewBag.SourceUrl = $"/uploads/{Uri.EscapeDataString(existingSource!)}";
            }
            if (model.Segments.Count is < 1 or > 30)
            {
                TempData["Error"] = "Adicione de 1 a 30 trechos para montar o repertório.";
                return View(model);
            }

            var tempDirectory = Path.Combine(Path.GetTempPath(), "AudioSeparatorApp", "editor", Guid.NewGuid().ToString("N"));
            var outputId = Guid.NewGuid().ToString("N");
            var outputDirectory = Path.Combine(_env.WebRootPath, "outputs", "edited", outputId);
            Directory.CreateDirectory(tempDirectory);
            var inputPaths = new List<string>();
            var startTimes = new List<TimeSpan>();
            var endTimes = new List<TimeSpan>();
            try
            {
                var supportedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                    { ".mp3", ".wav", ".flac", ".m4a", ".aac", ".ogg", ".opus", ".wma", ".mp4", ".mkv", ".webm" };
                foreach (var (segment, index) in model.Segments.Select((segment, index) => (segment, index)))
                {
                    var hasUpload = segment.File is { Length: > 0 };
                    var extension = hasUpload
                        ? Path.GetExtension(Path.GetFileName(segment.File!.FileName))
                        : Path.GetExtension(segment.ExistingFileName);
                    if (!supportedExtensions.Contains(extension))
                    {
                        throw new InvalidOperationException($"Selecione um arquivo de áudio válido para o trecho {index + 1}.");
                    }

                    var existingPath = hasUpload ? null : ResolveOriginalAudio(segment.ExistingFileName);
                    if (!hasUpload && existingPath is null)
                    {
                        throw new InvalidOperationException($"O arquivo original do trecho {index + 1} não está mais disponível. Selecione-o novamente.");
                    }
                    if (!TryParseEditorTime(segment.StartTime, out var start) || !TryParseEditorTime(segment.EndTime, out var end))
                    {
                        throw new InvalidOperationException($"Informe início e fim do trecho {index + 1} no formato HH:MM:SS.");
                    }
                    if (start < TimeSpan.Zero || end <= start || end > TimeSpan.FromHours(2))
                    {
                        throw new InvalidOperationException($"Os tempos do trecho {index + 1} são inválidos ou ultrapassam 2 horas.");
                    }

                    var inputPath = existingPath ?? Path.Combine(tempDirectory, $"segment-{index:D2}{extension}");
                    if (hasUpload)
                    {
                        await using var stream = new FileStream(inputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                        await segment.File!.CopyToAsync(stream, HttpContext.RequestAborted);
                    }
                    inputPaths.Add(inputPath);
                    startTimes.Add(start);
                    endTimes.Add(end);
                }

                await _audioService.BuildRepertoireAsync(inputPaths, startTimes, endTimes, Path.Combine(outputDirectory, "repertorio.mp3"));
                ViewBag.ResultUrl = $"/outputs/edited/{outputId}/repertorio.mp3";
                ViewBag.ResultId = outputId;
                return View(model);
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or OperationCanceledException)
            {
                if (Directory.Exists(outputDirectory))
                {
                    Directory.Delete(outputDirectory, recursive: true);
                }
                TempData["Error"] = $"Não foi possível montar o repertório: {ex.Message}";
                return View(model);
            }
            finally
            {
                if (Directory.Exists(tempDirectory))
                {
                    Directory.Delete(tempDirectory, recursive: true);
                }
            }
        }

        [HttpGet]
        public IActionResult DownloadEdited(string id)
        {
            if (!Guid.TryParseExact(id, "N", out _))
            {
                return BadRequest();
            }
            var editedRoot = Path.GetFullPath(Path.Combine(_env.WebRootPath, "outputs", "edited"));
            var filePath = Path.GetFullPath(Path.Combine(editedRoot, id, "repertorio.mp3"));
            if (!filePath.StartsWith(editedRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !System.IO.File.Exists(filePath))
            {
                return NotFound();
            }
            return PhysicalFile(filePath, "audio/mpeg", "repertorio.mp3");
        }

        private string? ResolveOriginalAudio(string? fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName) || Path.GetFileName(fileName) != fileName)
            {
                return null;
            }

            var uploadsRoot = Path.GetFullPath(Path.Combine(_env.WebRootPath, "uploads"));
            var filePath = Path.GetFullPath(Path.Combine(uploadsRoot, fileName));
            var supportedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                { ".mp3", ".wav", ".flac", ".m4a", ".aac", ".ogg", ".opus", ".wma", ".mp4", ".mkv", ".webm" };
            return filePath.StartsWith(uploadsRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                && supportedExtensions.Contains(Path.GetExtension(fileName))
                && System.IO.File.Exists(filePath) ? filePath : null;
        }

        private static bool TryParseEditorTime(string value, out TimeSpan result) =>
            TimeSpan.TryParseExact(value, [@"h\:mm\:ss", @"hh\:mm\:ss"], CultureInfo.InvariantCulture, out result);

        // GET: /Audio/Upload
        [HttpGet]
        public IActionResult Upload() => View();

        // POST: /Audio/Upload
        [HttpPost]
        [RequestSizeLimit(2_000_000_000)]
        [RequestFormLimits(MultipartBodyLengthLimit = 2_000_000_000)]
        public async Task<IActionResult> Upload(IFormFile file)
        {
            if (file == null || file.Length == 0)
            {
                TempData["Error"] = "Selecione um arquivo de áudio válido.";
                return RedirectToAction("Upload");
            }

            var extension = Path.GetExtension(Path.GetFileName(file.FileName));
            var audioExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                { ".mp3", ".wav", ".flac", ".m4a", ".aac", ".ogg", ".opus", ".wma", ".mp4", ".mkv", ".webm" };
            if (!audioExtensions.Contains(extension))
            {
                TempData["Error"] = "O formato do arquivo não é suportado.";
                return RedirectToAction("Upload");
            }

            var uploadsPath = Path.Combine(_env.WebRootPath, "uploads");
            Directory.CreateDirectory(uploadsPath);
            var savedName = $"{Guid.NewGuid():N}{extension}";
            var savedPath = Path.Combine(uploadsPath, savedName);
            try
            {
                await using (var stream = new FileStream(savedPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    await file.CopyToAsync(stream, HttpContext.RequestAborted);
                }

                var outputDir = await _audioService.SeparateAudioAsync(savedPath);
                ViewBag.Folder = Path.GetRelativePath(_env.WebRootPath, outputDir).Replace('\\', '/');
                ViewBag.AudioOriginal = savedName;
                TempData["Success"] = "Áudio separado com sucesso!";
                return View("SelectTracks", GetTrackNames(outputDir));
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or OperationCanceledException)
            {
                TempData["Error"] = $"Erro ao processar o áudio: {ex.Message}";
                return RedirectToAction("Upload");
            }
        }

        [HttpPost]
        public async Task<IActionResult> ExportSelected(string folder, List<string>? tracksToRemove)
        {
            var outputDir = ResolveOutputDirectory(folder);
            if (outputDir is null)
            {
                TempData["Error"] = "A pasta de faixas não é válida.";
                return RedirectToAction("Upload");
            }

            try
            {
                var finalFile = await _audioService.MixTracksAsync(outputDir, tracksToRemove ?? new List<string>());
                TempData["Success"] = $"Mixagem exportada para {Path.GetFileName(finalFile)}.";
                ViewBag.Folder = folder;
                ViewBag.AudioOriginal = null;
                return View("SelectTracks", GetTrackNames(outputDir));
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                TempData["Error"] = $"Erro ao exportar as faixas: {ex.Message}";
                ViewBag.Folder = folder;
                return View("SelectTracks", GetTrackNames(outputDir));
            }
        }

        [HttpGet]
        public IActionResult Resultado(string outputDir)
        {
            var resolvedPath = ResolveOutputDirectory(outputDir);
            if (resolvedPath is null)
            {
                TempData["Error"] = "Diretório de saída inválido.";
                return RedirectToAction("Upload");
            }

            ViewBag.OutputDir = outputDir;
            ViewBag.Files = GetTrackNames(resolvedPath);
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> Mix(string outputDir, List<string>? tracksToRemove)
        {
            var resolvedPath = ResolveOutputDirectory(outputDir);
            if (resolvedPath is null)
            {
                TempData["Error"] = "Diretório inválido para mixagem.";
                return RedirectToAction("Upload");
            }

            try
            {
                var finalFile = await _audioService.MixTracksAsync(resolvedPath, tracksToRemove ?? new List<string>());
                TempData["Success"] = $"Mixagem concluída! Arquivo final: {Path.GetFileName(finalFile)}";
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                TempData["Error"] = $"Erro na mixagem: {ex.Message}";
            }
            return RedirectToAction("Resultado", new { outputDir });
        }

        [HttpGet]
        public IActionResult Download(string folder, string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName) || Path.GetFileName(fileName) != fileName)
            {
                return BadRequest();
            }

            var outputDir = ResolveOutputDirectory(folder);
            if (outputDir is null)
            {
                return NotFound();
            }

            var filePath = Path.Combine(outputDir, fileName);
            if (!System.IO.File.Exists(filePath))
            {
                return NotFound();
            }

            return PhysicalFile(filePath, "application/octet-stream", fileName);
        }

        private string? BuildCifraClubUrl(string musica, string artista)
        {
            var artistSlug = GerarSlug(artista);
            var songSlug = GerarSlug(musica);
            return string.IsNullOrEmpty(artistSlug) || string.IsNullOrEmpty(songSlug)
                ? null
                : $"https://www.cifraclub.com.br/{artistSlug}/{songSlug}/";
        }

        // Método utilitário para gerar slug
        private string GerarSlug(string texto)
        {
            if (string.IsNullOrWhiteSpace(texto)) return "";

            string normalized = texto.ToLowerInvariant().Trim();
            normalized = normalized.Normalize(NormalizationForm.FormD);

            var sb = new StringBuilder();
            foreach (char c in normalized)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    sb.Append(c);
            }

            normalized = sb.ToString();
            normalized = Regex.Replace(normalized, @"[\(\[].*?[\)\]]", "");
            normalized = Regex.Replace(normalized, @"[^a-z0-9]+", "-");
            normalized = Regex.Replace(normalized, @"-+", "-").Trim('-');

            return normalized;
        }
    }
}
