//using Microsoft.AspNetCore.Mvc;
//using AudioSeparatorApp.Services;
//using AudioSeparatorApp.Models;
//using System.IO;
//using System.Linq;
//using System.Threading.Tasks;
//using System.Diagnostics;
//using Microsoft.AspNetCore.Http;
//using System.Text;
//using System.Globalization;
//using System.Text.RegularExpressions;
//using System.Collections.Generic;

//namespace AudioSeparatorApp.Controllers
//{
//    public class AudioController : Controller
//    {
//        private readonly AudioSeparationService _audioService;
//        private readonly AudioAnalysisService _analysisService;
//        private readonly AudioSettingsStore _settingsStore;
//        private readonly IWebHostEnvironment _env;

//        public AudioController(AudioSeparationService audioService, AudioAnalysisService analysisService, AudioSettingsStore settingsStore, IWebHostEnvironment env)
//        {
//            _audioService = audioService;
//            _analysisService = analysisService;
//            _settingsStore = settingsStore;
//            _env = env;
//        }

//        [HttpGet]
//        public async Task<IActionResult> Settings() => View(await _settingsStore.GetAsync(HttpContext.RequestAborted));

//        [HttpPost]
//        [ValidateAntiForgeryToken]
//        public async Task<IActionResult> Settings(string lyricsProvider, bool fastSeparation)
//        {
//            try
//            {
//                var settings = new AudioAppSettings { LyricsProvider = lyricsProvider, FastSeparation = fastSeparation };
//                await _settingsStore.SaveAsync(settings, HttpContext.RequestAborted);
//                TempData["Success"] = "Configurações salvas.";
//                return RedirectToAction(nameof(Settings));
//            }
//            catch (InvalidOperationException ex)
//            {
//                TempData["Error"] = ex.Message;
//                return View(await _settingsStore.GetAsync(HttpContext.RequestAborted));
//            }
//        }

//        [HttpGet]
//        public IActionResult Biblioteca() => View();

//        [HttpGet]
//        public IActionResult AudioLibrary()
//        {
//            var entries = new List<(string FileName, string Name, string Kind, DateTime ModifiedUtc)>();
//            var knownNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
//            foreach (var directory in new[]
//            {
//                GetAudioLibraryDirectory(),
//                Path.Combine(_env.WebRootPath, "uploads")
//            }.Distinct(StringComparer.OrdinalIgnoreCase))
//            {
//                if (!Directory.Exists(directory)) continue;
//                foreach (var path in Directory.GetFiles(directory).Where(path => SupportedAudioExtensions.Contains(Path.GetExtension(path))))
//                {
//                    var fileName = Path.GetFileName(path);
//                    if (!knownNames.Add(fileName)) continue;
//                    var modified = System.IO.File.GetLastWriteTimeUtc(path);
//                    var kind = fileName.StartsWith("pesquisa-", StringComparison.OrdinalIgnoreCase)
//                        ? "Pesquisa"
//                        : fileName.StartsWith("repertorio-editado-", StringComparison.OrdinalIgnoreCase) ? "Mixagem editada" : "Áudio salvo";
//                    entries.Add((fileName, GetAudioDisplayName(fileName, modified), kind, modified));
//                }
//            }

//            var editedRoot = Path.Combine(_env.WebRootPath, "outputs", "edited");
//            if (Directory.Exists(editedRoot))
//            {
//                foreach (var directory in Directory.GetDirectories(editedRoot))
//                {
//                    var id = Path.GetFileName(directory);
//                    var outputPath = Path.Combine(directory, "repertorio.mp3");
//                    if (!Guid.TryParseExact(id, "N", out _) || !System.IO.File.Exists(outputPath)) continue;
//                    var modified = System.IO.File.GetLastWriteTimeUtc(outputPath);
//                    entries.Add(($"edited-{id}.mp3", $"Mixagem editada — {modified.ToLocalTime():g}", "Edição salva", modified));
//                }
//            }

//            return Json(entries.OrderByDescending(entry => entry.ModifiedUtc).Select(entry => new
//            {
//                fileName = entry.FileName,
//                name = entry.Name,
//                kind = entry.Kind,
//                modifiedUtc = entry.ModifiedUtc,
//                url = Url.Action(nameof(LibraryAudio), "Audio", new { fileName = entry.FileName })
//            }));
//        }

//        [HttpGet]
//        public IActionResult LibraryAudio(string fileName)
//        {
//            var filePath = ResolveOriginalAudio(fileName);
//            if (filePath is null) return NotFound();
//            return PhysicalFile(filePath, GetAudioContentType(filePath), enableRangeProcessing: true);
//        }

//        [HttpPost]
//        [ValidateAntiForgeryToken]
//        public IActionResult DeleteLibraryAudio(string fileName)
//        {
//            var filePath = ResolveOriginalAudio(fileName);
//            if (filePath is null) return NotFound();

//            try
//            {
//                if (TryParseEditedAudioKey(fileName, out var editedId))
//                {
//                    var editedDirectory = Path.GetFullPath(Path.Combine(_env.WebRootPath, "outputs", "edited", editedId));
//                    var editedRoot = Path.GetFullPath(Path.Combine(_env.WebRootPath, "outputs", "edited"));
//                    if (!editedDirectory.StartsWith(editedRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return BadRequest();
//                    Directory.Delete(editedDirectory, recursive: true);
//                    return NoContent();
//                }

//                var libraryRoot = Path.GetFullPath(GetAudioLibraryDirectory());
//                var legacyUploadsRoot = Path.GetFullPath(Path.Combine(_env.WebRootPath, "uploads"));
//                if (!IsFileInDirectory(filePath, libraryRoot) && !IsFileInDirectory(filePath, legacyUploadsRoot)) return BadRequest();
//                System.IO.File.Delete(filePath);
//                return NoContent();
//            }
//            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
//            {
//                return Problem(title: "Não foi possível excluir o áudio salvo.", detail: ex.Message, statusCode: StatusCodes.Status409Conflict);
//            }
//        }

//        // GET: /Audio/Index
//        public IActionResult Index() => View();

//        [HttpGet]
//        public async Task<IActionResult> GerarCifra(string? source)
//        {
//            await PopulateLyricsLookupAsync(source, null, null);
//            if (string.IsNullOrWhiteSpace(source)) return View();

//            var sourcePath = ResolveOriginalAudio(source);
//            if (sourcePath is null)
//            {
//                TempData["Error"] = "O áudio pesquisado não está mais disponível para análise. Selecione outro áudio salvo ou carregue um arquivo local.";
//                return View();
//            }

//            ViewBag.SourceFileName = source;
//            ViewBag.SourceUrl = Url.Action(nameof(LibraryAudio), "Audio", new { fileName = source });
//            try
//            {
//                var result = await _analysisService.AnalyzeAsync(sourcePath, HttpContext.RequestAborted);
//                return View("GerarCifra", result);
//            }
//            catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or OperationCanceledException)
//            {
//                TempData["Error"] = $"Não foi possível gerar a letra e os acordes: {ex.Message}";
//                return View();
//            }
//        }

//        [HttpPost]
//        [RequestSizeLimit(2_000_000_000)]
//        [RequestFormLimits(MultipartBodyLengthLimit = 2_000_000_000)]
//        public async Task<IActionResult> GerarCifra(IFormFile? file, string? source, string? musica, string? artista)
//        {
//            ViewBag.SourceFileName = source;
//            if (!string.IsNullOrWhiteSpace(source) && ResolveOriginalAudio(source) is not null)
//            {
//                ViewBag.SourceUrl = Url.Action(nameof(LibraryAudio), "Audio", new { fileName = source });
//            }
//            await PopulateLyricsLookupAsync(source, musica, artista);
//            var supportedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
//                { ".mp3", ".wav", ".flac", ".m4a", ".aac", ".ogg", ".opus", ".wma", ".mp4", ".mkv", ".webm" };
//            var hasUpload = file is { Length: > 0 };
//            var existingPath = hasUpload ? null : ResolveOriginalAudio(source);
//            if (!hasUpload && existingPath is null)
//            {
//                TempData["Error"] = "Selecione um arquivo de áudio ou analise o áudio original pesquisado.";
//                ViewBag.SourceFileName = source;
//                return View();
//            }

//            var extension = hasUpload
//                ? Path.GetExtension(Path.GetFileName(file!.FileName))
//                : Path.GetExtension(existingPath!);
//            if (!supportedExtensions.Contains(extension))
//            {
//                TempData["Error"] = "Selecione um arquivo de áudio válido (MP3, WAV, FLAC, M4A, AAC, OGG, OPUS ou WMA).";
//                ViewBag.SourceFileName = source;
//                return View();
//            }

//            var tempDirectory = Path.Combine(Path.GetTempPath(), "AudioSeparatorApp", Guid.NewGuid().ToString("N"));
//            Directory.CreateDirectory(tempDirectory);
//            var audioPath = existingPath ?? Path.Combine(tempDirectory, $"audio{extension}");
//            try
//            {
//                if (hasUpload)
//                {
//                    await using var stream = new FileStream(audioPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
//                    await file!.CopyToAsync(stream, HttpContext.RequestAborted);
//                }

//                var result = await _analysisService.AnalyzeAsync(audioPath, HttpContext.RequestAborted);
//                return View("GerarCifra", result);
//            }
//            catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or OperationCanceledException)
//            {
//                TempData["Error"] = $"Não foi possível gerar a letra e os acordes: {ex.Message}";
//                ViewBag.SourceFileName = source;
//                if (!string.IsNullOrWhiteSpace(source) && ResolveOriginalAudio(source) is not null)
//                {
//                    ViewBag.SourceUrl = Url.Action(nameof(LibraryAudio), "Audio", new { fileName = source });
//                }
//                return View();
//            }
//            finally
//            {
//                if (Directory.Exists(tempDirectory))
//                {
//                    Directory.Delete(tempDirectory, recursive: true);
//                }
//            }
//        }

//        // GET: /Audio/BuscarMusica
//        [HttpGet]
//        public IActionResult BuscarMusica() => View();

//        // POST: /Audio/BuscarMusica
//        [HttpPost]
//        public async Task<IActionResult> BuscarMusica(string musica, string artista)
//        {
//            if (string.IsNullOrWhiteSpace(musica) || string.IsNullOrWhiteSpace(artista))
//            {
//                TempData["Error"] = "Informe o nome da música e do artista.";
//                return View();
//            }

//            var downloaderCandidates = new[]
//            {
//                Path.Combine(AppContext.BaseDirectory, "YPT", "yt-dlp.exe"),
//                Path.Combine(_env.ContentRootPath, "YPT", "yt-dlp.exe")
//            };
//            var downloader = downloaderCandidates.FirstOrDefault(System.IO.File.Exists);
//            if (downloader is null)
//            {
//                TempData["Error"] = $"yt-dlp não foi encontrado. Caminhos verificados: {string.Join("; ", downloaderCandidates)}";
//                return View();
//            }

//            var tempPath = Path.Combine(_env.ContentRootPath, "TempUploads", Guid.NewGuid().ToString("N"));
//            Directory.CreateDirectory(tempPath);
//            try
//            {
//                var startInfo = new ProcessStartInfo(downloader)
//                {
//                    RedirectStandardOutput = true,
//                    RedirectStandardError = true,
//                    UseShellExecute = false,
//                    CreateNoWindow = true
//                };
//                startInfo.ArgumentList.Add("-x");
//                startInfo.ArgumentList.Add("--audio-format");
//                startInfo.ArgumentList.Add("mp3");
//                startInfo.ArgumentList.Add("--no-playlist");
//                var nodePath = Environment.GetEnvironmentVariable("PATH")?
//                    .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
//                    .Select(directory => Path.Combine(directory.Trim('"'), "node.exe"))
//                    .FirstOrDefault(System.IO.File.Exists);
//                if (nodePath is not null)
//                {
//                    startInfo.ArgumentList.Add("--js-runtimes");
//                    startInfo.ArgumentList.Add($"node:{nodePath}");
//                }
//                var ffmpegPath = _audioService.GetFfmpegExecutablePath();
//                if (System.IO.File.Exists(ffmpegPath))
//                {
//                    var ffmpegDirectory = Path.GetDirectoryName(ffmpegPath)!;
//                    startInfo.ArgumentList.Add("--ffmpeg-location");
//                    startInfo.ArgumentList.Add(ffmpegDirectory);
//                    startInfo.Environment["PATH"] = ffmpegDirectory + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
//                }
//                startInfo.ArgumentList.Add("-o");
//                startInfo.ArgumentList.Add(Path.Combine(tempPath, "audio.%(ext)s"));
//                startInfo.ArgumentList.Add($"ytsearch1:{musica} {artista}");

//                using var process = Process.Start(startInfo)
//                    ?? throw new InvalidOperationException("Não foi possível iniciar yt-dlp.");
//                var errorTask = process.StandardError.ReadToEndAsync();
//                await process.WaitForExitAsync(HttpContext.RequestAborted);
//                var error = await errorTask;
//                if (process.ExitCode != 0)
//                {
//                    throw new InvalidOperationException($"A busca/download falhou: {error.Trim()}");
//                }

//                var downloadedFile = Directory.GetFiles(tempPath)
//                    .FirstOrDefault(path => !path.EndsWith(".part", StringComparison.OrdinalIgnoreCase));
//                if (downloadedFile is null)
//                {
//                    throw new FileNotFoundException("yt-dlp não gerou um arquivo de áudio.");
//                }

//                var libraryPath = GetAudioLibraryDirectory();
//                Directory.CreateDirectory(libraryPath);
//                var extension = Path.GetExtension(downloadedFile);
//                var safeTitle = MakeSafeAudioTitle($"{musica} - {artista}");
//                var originalName = $"pesquisa-{safeTitle}-{Guid.NewGuid():N}{extension}";
//                var originalPath = Path.Combine(libraryPath, originalName);
//                System.IO.File.Move(downloadedFile, originalPath);

//                var outputPath = await _audioService.SeparateAudioAsync(originalPath);
//                return await ShowTrackSelectionAsync(outputPath, originalName, musica, artista);
//            }
//            catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or OperationCanceledException)
//            {
//                TempData["Error"] = $"Não foi possível buscar/processar o áudio: {ex.Message}";
//                return View();
//            }
//            finally
//            {
//                if (Directory.Exists(tempPath))
//                {
//                    Directory.Delete(tempPath, recursive: true);
//                }
//            }
//        }

//        private async Task<IActionResult> ShowTrackSelectionAsync(string outputPath, string originalName, string? musica = null, string? artista = null)
//        {
//            ViewBag.Folder = Path.GetRelativePath(_env.WebRootPath, outputPath).Replace('\\', '/');
//            ViewBag.AudioOriginal = originalName;
//            ViewBag.Musica = musica;
//            ViewBag.Artista = artista;
//            var settings = await _settingsStore.GetAsync(HttpContext.RequestAborted);
//            ViewBag.LyricsProvider = settings.LyricsProvider;
//            ViewBag.CifraUrl = string.IsNullOrWhiteSpace(musica) || string.IsNullOrWhiteSpace(artista)
//                ? null
//                : settings.LyricsProvider == "vagalume"
//                    ? $"https://www.vagalume.com.br/search.php?q={Uri.EscapeDataString($"{musica} {artista}")}"
//                    : BuildCifraClubUrl(musica, artista);
//            return View("SelectTracks", GetTrackNames(outputPath));
//        }

//        private List<string> GetTrackNames(string outputPath) =>
//            Directory.GetFiles(outputPath, "*.wav")
//                .Where(path => !string.Equals(Path.GetFileName(path), "final_output.wav", StringComparison.OrdinalIgnoreCase))
//                .Select(Path.GetFileName)
//                .Where(name => name is not null)
//                .Cast<string>()
//                .OrderBy(name => name)
//                .ToList();

//        [HttpPost]
//        [ValidateAntiForgeryToken]
//        public async Task<IActionResult> ReprocessLibraryAudio(string fileName)
//        {
//            if (string.IsNullOrWhiteSpace(fileName) || !fileName.StartsWith("pesquisa-", StringComparison.OrdinalIgnoreCase))
//            {
//                return BadRequest("Selecione uma pesquisa de áudio salva.");
//            }

//            var audioPath = ResolveOriginalAudio(fileName);
//            if (audioPath is null)
//            {
//                TempData["Error"] = "O áudio desta pesquisa não está mais disponível na biblioteca.";
//                return RedirectToAction(nameof(BuscarMusica));
//            }

//            try
//            {
//                var (musica, artista) = GetSavedSearchMetadata(fileName);
//                var outputPath = await _audioService.SeparateAudioAsync(audioPath);
//                return await ShowTrackSelectionAsync(outputPath, fileName, musica, artista);
//            }
//            catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or OperationCanceledException)
//            {
//                TempData["Error"] = $"Não foi possível separar novamente o áudio salvo: {ex.Message}";
//                return RedirectToAction(nameof(BuscarMusica));
//            }
//        }

//        private async Task PopulateLyricsLookupAsync(string? source, string? musica, string? artista)
//        {
//            if ((!string.IsNullOrWhiteSpace(source)) && (string.IsNullOrWhiteSpace(musica) || string.IsNullOrWhiteSpace(artista)))
//            {
//                var metadata = GetSavedSearchMetadata(source);
//                musica = string.IsNullOrWhiteSpace(musica) ? metadata.Music : musica;
//                artista = string.IsNullOrWhiteSpace(artista) ? metadata.Artist : artista;
//            }

//            var settings = await _settingsStore.GetAsync(HttpContext.RequestAborted);
//            ViewBag.Musica = musica;
//            ViewBag.Artista = artista;
//            ViewBag.LyricsProvider = settings.LyricsProvider;
//            ViewBag.LyricsSearchUrl = string.IsNullOrWhiteSpace(musica) || string.IsNullOrWhiteSpace(artista)
//                ? null
//                : settings.LyricsProvider == "vagalume"
//                    ? $"https://www.vagalume.com.br/search.php?q={Uri.EscapeDataString($"{musica} {artista}")}"
//                    : BuildCifraClubUrl(musica, artista);
//        }

//        private static (string Music, string Artist) GetSavedSearchMetadata(string fileName)
//        {
//            var name = Path.GetFileNameWithoutExtension(fileName);
//            if (!name.StartsWith("pesquisa-", StringComparison.OrdinalIgnoreCase)) return (string.Empty, string.Empty);
//            var title = name["pesquisa-".Length..];
//            var suffix = title.LastIndexOf('-');
//            if (suffix > 0 && Guid.TryParseExact(title[(suffix + 1)..], "N", out _)) title = title[..suffix];
//            var separator = title.LastIndexOf(" - ", StringComparison.Ordinal);
//            return separator > 0
//                ? (title[..separator].Replace('-', ' '), title[(separator + 3)..].Replace('-', ' '))
//                : (title.Replace('-', ' '), string.Empty);
//        }

//        private string? ResolveOutputDirectory(string relativePath)
//        {
//            if (string.IsNullOrWhiteSpace(relativePath))
//            {
//                return null;
//            }

//            var outputRoot = Path.GetFullPath(Path.Combine(_env.WebRootPath, "outputs", "separated"));
//            var fullPath = Path.GetFullPath(Path.Combine(_env.WebRootPath, relativePath));
//            return fullPath.StartsWith(outputRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
//                && Directory.Exists(fullPath) ? fullPath : null;
//        }

//        [HttpGet]
//        public IActionResult AudioEditor(string? source)
//        {
//            var model = new AudioEditorPageModel();
//            if (!string.IsNullOrWhiteSpace(source))
//            {
//                var sourcePath = ResolveOriginalAudio(source);
//                if (sourcePath is null)
//                {
//                    TempData["Error"] = "O áudio original não está disponível para edição. Carregue o arquivo novamente.";
//                    return View(model);
//                }

//                model.Segments.Add(new AudioEditSegmentInput
//                {
//                    ExistingFileName = source,
//                    StartTime = "00:00:00",
//                    EndTime = "00:05:00"
//                });
//                ViewBag.SourceUrl = Url.Action(nameof(LibraryAudio), "Audio", new { fileName = source });
//            }
//            return View(model);
//        }

//        [HttpPost]
//        [RequestSizeLimit(2_000_000_000)]
//        [RequestFormLimits(MultipartBodyLengthLimit = 2_000_000_000)]
//        public async Task<IActionResult> AudioEditor(AudioEditorPageModel model)
//        {
//            ViewBag.Segments = model.Segments;
//            var existingSource = model.Segments.FirstOrDefault(segment => !string.IsNullOrWhiteSpace(segment.ExistingFileName))?.ExistingFileName;
//            if (ResolveOriginalAudio(existingSource) is not null)
//            {
//                ViewBag.SourceUrl = Url.Action(nameof(LibraryAudio), "Audio", new { fileName = existingSource });
//            }
//            if (model.Segments.Count is < 1 or > 30)
//            {
//                TempData["Error"] = "Adicione de 1 a 30 trechos para montar o repertório.";
//                return View(model);
//            }

//            var tempDirectory = Path.Combine(Path.GetTempPath(), "AudioSeparatorApp", "editor", Guid.NewGuid().ToString("N"));
//            var outputId = Guid.NewGuid().ToString("N");
//            var outputFileName = $"repertorio-editado-{outputId}.mp3";
//            var outputPath = Path.Combine(GetAudioLibraryDirectory(), outputFileName);
//            Directory.CreateDirectory(tempDirectory);
//            Directory.CreateDirectory(GetAudioLibraryDirectory());
//            var inputPaths = new List<string>();
//            var startTimes = new List<TimeSpan>();
//            var endTimes = new List<TimeSpan>();
//            var timelineStarts = new List<TimeSpan>();
//            var trackNumbers = new List<int>();
//            var volumePercentages = new List<int>();
//            var silencedSegments = new List<bool>();
//            try
//            {
//                var supportedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
//                    { ".mp3", ".wav", ".flac", ".m4a", ".aac", ".ogg", ".opus", ".wma", ".mp4", ".mkv", ".webm" };
//                foreach (var (segment, index) in model.Segments.Select((segment, index) => (segment, index)))
//                {
//                    var hasUpload = segment.File is { Length: > 0 };
//                    var extension = hasUpload
//                        ? Path.GetExtension(Path.GetFileName(segment.File!.FileName))
//                        : Path.GetExtension(segment.ExistingFileName);
//                    if (!supportedExtensions.Contains(extension))
//                    {
//                        throw new InvalidOperationException($"Selecione um arquivo de áudio válido para o trecho {index + 1}.");
//                    }

//                    var existingPath = hasUpload ? null : ResolveOriginalAudio(segment.ExistingFileName);
//                    if (!hasUpload && existingPath is null)
//                    {
//                        throw new InvalidOperationException($"O arquivo original do trecho {index + 1} não está mais disponível. Selecione-o novamente.");
//                    }
//                    if (!TryParseEditorTime(segment.StartTime, out var start) || !TryParseEditorTime(segment.EndTime, out var end))
//                    {
//                        throw new InvalidOperationException($"Informe início e fim do trecho {index + 1} no formato HH:MM:SS.");
//                    }
//                    if (start < TimeSpan.Zero || end <= start || end > TimeSpan.FromHours(2))
//                    {
//                        throw new InvalidOperationException($"Os tempos do trecho {index + 1} são inválidos ou ultrapassam 2 horas.");
//                    }
//                    if (!TryParseEditorTime(segment.TimelineStartTime, out var timelineStart) || timelineStart < TimeSpan.Zero
//                        || segment.TrackNumber is < 1 or > 4 || segment.VolumePercent is < 0 or > 100)
//                    {
//                        throw new InvalidOperationException($"Confira a posição, faixa (1 a 4) e volume (0 a 100%) do trecho {index + 1}.");
//                    }

//                    var inputPath = existingPath ?? Path.Combine(tempDirectory, $"segment-{index:D2}{extension}");
//                    if (hasUpload)
//                    {
//                        await using var stream = new FileStream(inputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
//                        await segment.File!.CopyToAsync(stream, HttpContext.RequestAborted);
//                    }
//                    inputPaths.Add(inputPath);
//                    startTimes.Add(start);
//                    endTimes.Add(end);
//                    timelineStarts.Add(timelineStart);
//                    trackNumbers.Add(segment.TrackNumber);
//                    volumePercentages.Add(segment.VolumePercent);
//                    silencedSegments.Add(segment.IsSilenced);
//                }

//                await _audioService.BuildRepertoireAsync(inputPaths, startTimes, endTimes, timelineStarts, trackNumbers, volumePercentages, silencedSegments, outputPath);
//                ViewBag.ResultUrl = Url.Action(nameof(LibraryAudio), "Audio", new { fileName = outputFileName });
//                ViewBag.ResultId = outputId;
//                return View(model);
//            }
//            catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or OperationCanceledException)
//            {
//                if (System.IO.File.Exists(outputPath))
//                {
//                    System.IO.File.Delete(outputPath);
//                }
//                TempData["Error"] = $"Não foi possível montar o repertório: {ex.Message}";
//                return View(model);
//            }
//            finally
//            {
//                if (Directory.Exists(tempDirectory))
//                {
//                    Directory.Delete(tempDirectory, recursive: true);
//                }
//            }
//        }

//        [HttpGet]
//        public IActionResult DownloadEdited(string id)
//        {
//            if (!Guid.TryParseExact(id, "N", out _))
//            {
//                return BadRequest();
//            }
//            var libraryFileName = $"repertorio-editado-{id}.mp3";
//            var libraryPath = Path.GetFullPath(Path.Combine(GetAudioLibraryDirectory(), libraryFileName));
//            if (IsFileInDirectory(libraryPath, Path.GetFullPath(GetAudioLibraryDirectory())) && System.IO.File.Exists(libraryPath))
//            {
//                return PhysicalFile(libraryPath, "audio/mpeg", "repertorio-editado.mp3");
//            }

//            var editedRoot = Path.GetFullPath(Path.Combine(_env.WebRootPath, "outputs", "edited"));
//            var legacyPath = Path.GetFullPath(Path.Combine(editedRoot, id, "repertorio.mp3"));
//            if (!IsFileInDirectory(legacyPath, editedRoot) || !System.IO.File.Exists(legacyPath)) return NotFound();
//            return PhysicalFile(legacyPath, "audio/mpeg", "repertorio-editado.mp3");
//        }

//        private string? ResolveOriginalAudio(string? fileName)
//        {
//            if (string.IsNullOrWhiteSpace(fileName) || Path.GetFileName(fileName) != fileName)
//            {
//                return null;
//            }

//            if (TryParseEditedAudioKey(fileName, out var editedId))
//            {
//                var editedRoot = Path.GetFullPath(Path.Combine(_env.WebRootPath, "outputs", "edited"));
//                var editedPath = Path.GetFullPath(Path.Combine(editedRoot, editedId, "repertorio.mp3"));
//                return IsFileInDirectory(editedPath, editedRoot) && System.IO.File.Exists(editedPath) ? editedPath : null;
//            }

//            if (!SupportedAudioExtensions.Contains(Path.GetExtension(fileName))) return null;
//            foreach (var root in new[] { GetAudioLibraryDirectory(), Path.Combine(_env.WebRootPath, "uploads") })
//            {
//                var fullRoot = Path.GetFullPath(root);
//                var filePath = Path.GetFullPath(Path.Combine(fullRoot, fileName));
//                if (IsFileInDirectory(filePath, fullRoot) && System.IO.File.Exists(filePath)) return filePath;
//            }
//            return null;
//        }

//        private string GetAudioLibraryDirectory()
//        {
//            var baseDirectory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
//            if (string.IsNullOrWhiteSpace(baseDirectory)) baseDirectory = _env.ContentRootPath;
//            return Path.Combine(baseDirectory, "AudioSeparatorApp", "AudioLibrary");
//        }

//        private static bool IsFileInDirectory(string filePath, string directory) =>
//            filePath.StartsWith(Path.GetFullPath(directory) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

//        private static bool TryParseEditedAudioKey(string? fileName, out string id)
//        {
//            id = string.Empty;
//            const string prefix = "edited-";
//            if (fileName is null || !fileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
//                !fileName.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase)) return false;
//            var candidate = fileName[prefix.Length..^4];
//            if (!Guid.TryParseExact(candidate, "N", out _)) return false;
//            id = candidate;
//            return true;
//        }

//        private static string GetAudioDisplayName(string fileName, DateTime modifiedUtc)
//        {
//            var name = Path.GetFileNameWithoutExtension(fileName);
//            if (name.StartsWith("pesquisa-", StringComparison.OrdinalIgnoreCase))
//            {
//                var suffix = name.LastIndexOf('-');
//                var title = suffix > 9 && Guid.TryParseExact(name[(suffix + 1)..], "N", out _) ? name[9..suffix] : name[9..];
//                return $"Pesquisa — {title.Replace('-', ' ')}";
//            }
//            if (Guid.TryParseExact(name, "N", out _)) return $"Áudio salvo — {modifiedUtc.ToLocalTime():g}";
//            if (name.StartsWith("repertorio-editado-", StringComparison.OrdinalIgnoreCase)) return $"Mixagem editada — {modifiedUtc.ToLocalTime():g}";
//            return name;
//        }

//        private static string MakeSafeAudioTitle(string title)
//        {
//            var safeTitle = Regex.Replace(title, @"[^\p{L}\p{N} _-]+", " ");
//            safeTitle = Regex.Replace(safeTitle, @"\s+", " ").Trim(' ', '.', '-');
//            if (safeTitle.Length > 80) safeTitle = safeTitle[..80].TrimEnd(' ', '.', '-');
//            return string.IsNullOrWhiteSpace(safeTitle) ? "audio" : safeTitle;
//        }

//        private static string GetAudioContentType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
//        {
//            ".mp3" => "audio/mpeg",
//            ".wav" => "audio/wav",
//            ".m4a" => "audio/mp4",
//            ".mp4" => "video/mp4",
//            ".webm" => "audio/webm",
//            _ => "application/octet-stream"
//        };

//        private static readonly HashSet<string> SupportedAudioExtensions = new(StringComparer.OrdinalIgnoreCase)
//            { ".mp3", ".wav", ".flac", ".m4a", ".aac", ".ogg", ".opus", ".wma", ".mp4", ".mkv", ".webm" };

//        private static bool TryParseEditorTime(string value, out TimeSpan result) =>
//            TimeSpan.TryParseExact(value, [@"h\:mm\:ss", @"hh\:mm\:ss"], CultureInfo.InvariantCulture, out result);

//        // GET: /Audio/Upload
//        [HttpGet]
//        public IActionResult Upload() => View();

//        // POST: /Audio/Upload
//        [HttpPost]
//        [RequestSizeLimit(2_000_000_000)]
//        [RequestFormLimits(MultipartBodyLengthLimit = 2_000_000_000)]
//        public async Task<IActionResult> Upload(IFormFile file)
//        {
//            if (file == null || file.Length == 0)
//            {
//                TempData["Error"] = "Selecione um arquivo de áudio válido.";
//                return RedirectToAction("Upload");
//            }

//            var extension = Path.GetExtension(Path.GetFileName(file.FileName));
//            var audioExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
//                { ".mp3", ".wav", ".flac", ".m4a", ".aac", ".ogg", ".opus", ".wma", ".mp4", ".mkv", ".webm" };
//            if (!audioExtensions.Contains(extension))
//            {
//                TempData["Error"] = "O formato do arquivo não é suportado.";
//                return RedirectToAction("Upload");
//            }

//            var uploadsPath = GetAudioLibraryDirectory();
//            Directory.CreateDirectory(uploadsPath);
//            var savedName = $"{Guid.NewGuid():N}{extension}";
//            var savedPath = Path.Combine(uploadsPath, savedName);
//            try
//            {
//                await using (var stream = new FileStream(savedPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
//                {
//                    await file.CopyToAsync(stream, HttpContext.RequestAborted);
//                }

//                var outputDir = await _audioService.SeparateAudioAsync(savedPath);
//                ViewBag.Folder = Path.GetRelativePath(_env.WebRootPath, outputDir).Replace('\\', '/');
//                ViewBag.AudioOriginal = savedName;
//                TempData["Success"] = "Áudio separado com sucesso!";
//                return View("SelectTracks", GetTrackNames(outputDir));
//            }
//            catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or OperationCanceledException)
//            {
//                TempData["Error"] = $"Erro ao processar o áudio: {ex.Message}";
//                return RedirectToAction("Upload");
//            }
//        }

//        [HttpPost]
//        public async Task<IActionResult> ExportSelected(string folder, List<string>? tracksToRemove)
//        {
//            var outputDir = ResolveOutputDirectory(folder);
//            if (outputDir is null)
//            {
//                TempData["Error"] = "A pasta de faixas não é válida.";
//                return RedirectToAction("Upload");
//            }

//            try
//            {
//                var finalFile = await _audioService.MixTracksAsync(outputDir, tracksToRemove ?? new List<string>());
//                TempData["Success"] = $"Mixagem exportada para {Path.GetFileName(finalFile)}.";
//                ViewBag.Folder = folder;
//                ViewBag.AudioOriginal = null;
//                return View("SelectTracks", GetTrackNames(outputDir));
//            }
//            catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
//            {
//                TempData["Error"] = $"Erro ao exportar as faixas: {ex.Message}";
//                ViewBag.Folder = folder;
//                return View("SelectTracks", GetTrackNames(outputDir));
//            }
//        }

//        [HttpGet]
//        public IActionResult Resultado(string outputDir)
//        {
//            var resolvedPath = ResolveOutputDirectory(outputDir);
//            if (resolvedPath is null)
//            {
//                TempData["Error"] = "Diretório de saída inválido.";
//                return RedirectToAction("Upload");
//            }

//            ViewBag.OutputDir = outputDir;
//            ViewBag.Files = GetTrackNames(resolvedPath);
//            return View();
//        }

//        [HttpPost]
//        public async Task<IActionResult> Mix(string outputDir, List<string>? tracksToRemove)
//        {
//            var resolvedPath = ResolveOutputDirectory(outputDir);
//            if (resolvedPath is null)
//            {
//                TempData["Error"] = "Diretório inválido para mixagem.";
//                return RedirectToAction("Upload");
//            }

//            try
//            {
//                var finalFile = await _audioService.MixTracksAsync(resolvedPath, tracksToRemove ?? new List<string>());
//                TempData["Success"] = $"Mixagem concluída! Arquivo final: {Path.GetFileName(finalFile)}";
//            }
//            catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
//            {
//                TempData["Error"] = $"Erro na mixagem: {ex.Message}";
//            }
//            return RedirectToAction("Resultado", new { outputDir });
//        }

//        [HttpGet]
//        public IActionResult Download(string folder, string fileName)
//        {
//            if (string.IsNullOrWhiteSpace(fileName) || Path.GetFileName(fileName) != fileName)
//            {
//                return BadRequest();
//            }

//            var outputDir = ResolveOutputDirectory(folder);
//            if (outputDir is null)
//            {
//                return NotFound();
//            }

//            var filePath = Path.Combine(outputDir, fileName);
//            if (!System.IO.File.Exists(filePath))
//            {
//                return NotFound();
//            }

//            return PhysicalFile(filePath, "application/octet-stream", fileName);
//        }

//        private string? BuildCifraClubUrl(string musica, string artista)
//        {
//            var artistSlug = GerarSlug(artista);
//            var songSlug = GerarSlug(musica);
//            return string.IsNullOrEmpty(artistSlug) || string.IsNullOrEmpty(songSlug)
//                ? null
//                : $"https://www.cifraclub.com.br/{artistSlug}/{songSlug}/";
//        }

//        // Método utilitário para gerar slug
//        private string GerarSlug(string texto)
//        {
//            if (string.IsNullOrWhiteSpace(texto)) return "";

//            string normalized = texto.ToLowerInvariant().Trim();
//            normalized = normalized.Normalize(NormalizationForm.FormD);

//            var sb = new StringBuilder();
//            foreach (char c in normalized)
//            {
//                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
//                    sb.Append(c);
//            }

//            normalized = sb.ToString();
//            normalized = Regex.Replace(normalized, @"[\(\[].*?[\)\]]", "");
//            normalized = Regex.Replace(normalized, @"[^a-z0-9]+", "-");
//            normalized = Regex.Replace(normalized, @"-+", "-").Trim('-');

//            return normalized;
//        }
//    }
//}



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
        private readonly AudioSettingsStore _settingsStore;
        private readonly IWebHostEnvironment _env;

        public AudioController(
            AudioSeparationService audioService,
            AudioAnalysisService analysisService,
            AudioSettingsStore settingsStore,
            IWebHostEnvironment env)
        {
            _audioService = audioService;
            _analysisService = analysisService;
            _settingsStore = settingsStore;
            _env = env;
        }

        [HttpGet]
        public async Task<IActionResult> Settings() =>
            View(await _settingsStore.GetAsync(HttpContext.RequestAborted));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Settings(string lyricsProvider, bool fastSeparation)
        {
            try
            {
                var settings = new AudioAppSettings
                {
                    LyricsProvider = lyricsProvider,
                    FastSeparation = fastSeparation
                };

                await _settingsStore.SaveAsync(settings, HttpContext.RequestAborted);

                TempData["Success"] = "Configurações salvas.";

                return RedirectToAction(nameof(Settings));
            }
            catch (InvalidOperationException ex)
            {
                TempData["Error"] = ex.Message;

                return View(await _settingsStore.GetAsync(HttpContext.RequestAborted));
            }
        }

        [HttpGet]
        public IActionResult Biblioteca() => View();

        [HttpGet]
        public IActionResult AudioLibrary()
        {
            var entries = new List<(string FileName, string Name, string Kind, DateTime ModifiedUtc)>();

            var knownNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var directory in new[]
            {
                GetAudioLibraryDirectory(),
                Path.Combine(_env.WebRootPath, "uploads")
            }.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!Directory.Exists(directory))
                    continue;

                foreach (var path in Directory.GetFiles(directory)
                    .Where(path => SupportedAudioExtensions.Contains(Path.GetExtension(path))))
                {
                    var fileName = Path.GetFileName(path);

                    if (!knownNames.Add(fileName))
                        continue;

                    var modified = System.IO.File.GetLastWriteTimeUtc(path);

                    var kind = fileName.StartsWith("pesquisa-", StringComparison.OrdinalIgnoreCase)
                        ? "Pesquisa"
                        : fileName.StartsWith("repertorio-editado-", StringComparison.OrdinalIgnoreCase)
                            ? "Mixagem editada"
                            : "Áudio salvo";

                    entries.Add((
                        fileName,
                        GetAudioDisplayName(fileName, modified),
                        kind,
                        modified
                    ));
                }
            }

            var editedRoot = Path.Combine(_env.WebRootPath, "outputs", "edited");

            if (Directory.Exists(editedRoot))
            {
                foreach (var directory in Directory.GetDirectories(editedRoot))
                {
                    var id = Path.GetFileName(directory);

                    var outputPath = Path.Combine(directory, "repertorio.mp3");

                    if (!Guid.TryParseExact(id, "N", out _) ||
                        !System.IO.File.Exists(outputPath))
                        continue;

                    var modified = System.IO.File.GetLastWriteTimeUtc(outputPath);

                    entries.Add((
                        $"edited-{id}.mp3",
                        $"Mixagem editada — {modified.ToLocalTime():g}",
                        "Edição salva",
                        modified
                    ));
                }
            }

            return Json(entries
                .OrderByDescending(entry => entry.ModifiedUtc)
                .Select(entry => new
                {
                    fileName = entry.FileName,
                    name = entry.Name,
                    kind = entry.Kind,
                    modifiedUtc = entry.ModifiedUtc,
                    url = Url.Action(
                        nameof(LibraryAudio),
                        "Audio",
                        new { fileName = entry.FileName })
                }));
        }

        [HttpGet]
        public IActionResult LibraryAudio(string fileName)
        {
            var filePath = ResolveOriginalAudio(fileName);

            if (filePath is null)
                return NotFound();

            return PhysicalFile(
                filePath,
                GetAudioContentType(filePath),
                enableRangeProcessing: true);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult DeleteLibraryAudio(string fileName)
        {
            var filePath = ResolveOriginalAudio(fileName);

            if (filePath is null)
                return NotFound();

            try
            {
                if (TryParseEditedAudioKey(fileName, out var editedId))
                {
                    var editedDirectory = Path.GetFullPath(
                        Path.Combine(_env.WebRootPath, "outputs", "edited", editedId));

                    var editedRoot = Path.GetFullPath(
                        Path.Combine(_env.WebRootPath, "outputs", "edited"));

                    if (!editedDirectory.StartsWith(
                        editedRoot + Path.DirectorySeparatorChar,
                        StringComparison.OrdinalIgnoreCase))
                    {
                        return BadRequest();
                    }

                    Directory.Delete(editedDirectory, recursive: true);

                    return NoContent();
                }

                var libraryRoot = Path.GetFullPath(GetAudioLibraryDirectory());

                var legacyUploadsRoot = Path.GetFullPath(
                    Path.Combine(_env.WebRootPath, "uploads"));

                if (!IsFileInDirectory(filePath, libraryRoot) &&
                    !IsFileInDirectory(filePath, legacyUploadsRoot))
                {
                    return BadRequest();
                }

                System.IO.File.Delete(filePath);

                return NoContent();
            }
            catch (Exception ex) when (
                ex is IOException or UnauthorizedAccessException)
            {
                return Problem(
                    title: "Não foi possível excluir o áudio salvo.",
                    detail: ex.Message,
                    statusCode: StatusCodes.Status409Conflict);
            }
        }

        // GET: /Audio/Index
        public IActionResult Index() => View();

        [HttpGet]
        public async Task<IActionResult> GerarCifra(string? source)
        {
            await PopulateLyricsLookupAsync(source, null, null);

            if (string.IsNullOrWhiteSpace(source))
                return View();

            var sourcePath = ResolveOriginalAudio(source);

            if (sourcePath is null)
            {
                TempData["Error"] =
                    "O áudio pesquisado não está mais disponível para análise. Selecione outro áudio salvo ou carregue um arquivo local.";

                return View();
            }

            ViewBag.SourceFileName = source;

            ViewBag.SourceUrl = Url.Action(
                nameof(LibraryAudio),
                "Audio",
                new { fileName = source });

            try
            {
                var result = await _analysisService.AnalyzeAsync(
                    sourcePath,
                    HttpContext.RequestAborted);

                return View("GerarCifra", result);
            }
            catch (Exception ex) when (
                ex is IOException or
                InvalidOperationException or
                System.ComponentModel.Win32Exception or
                OperationCanceledException)
            {
                TempData["Error"] =
                    $"Não foi possível gerar a letra e os acordes: {ex.Message}";

                return View();
            }
        }

        [HttpPost]
        [RequestSizeLimit(2_000_000_000)]
        [RequestFormLimits(MultipartBodyLengthLimit = 2_000_000_000)]
        public async Task<IActionResult> GerarCifra(
            IFormFile? file,
            string? source,
            string? musica,
            string? artista)
        {
            ViewBag.SourceFileName = source;

            if (!string.IsNullOrWhiteSpace(source) &&
                ResolveOriginalAudio(source) is not null)
            {
                ViewBag.SourceUrl = Url.Action(
                    nameof(LibraryAudio),
                    "Audio",
                    new { fileName = source });
            }

            await PopulateLyricsLookupAsync(source, musica, artista);

            var supportedExtensions = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase)
            {
                ".mp3", ".wav", ".flac", ".m4a", ".aac",
                ".ogg", ".opus", ".wma", ".mp4", ".mkv", ".webm"
            };

            var hasUpload = file is { Length: > 0 };

            var existingPath = hasUpload
                ? null
                : ResolveOriginalAudio(source);

            if (!hasUpload && existingPath is null)
            {
                TempData["Error"] =
                    "Selecione um arquivo de áudio ou analise o áudio original pesquisado.";

                ViewBag.SourceFileName = source;

                return View();
            }

            var extension = hasUpload
                ? Path.GetExtension(Path.GetFileName(file!.FileName))
                : Path.GetExtension(existingPath!);

            if (!supportedExtensions.Contains(extension))
            {
                TempData["Error"] =
                    "Selecione um arquivo de áudio válido (MP3, WAV, FLAC, M4A, AAC, OGG, OPUS ou WMA).";

                ViewBag.SourceFileName = source;

                return View();
            }

            var tempDirectory = Path.Combine(
                Path.GetTempPath(),
                "AudioSeparatorApp",
                Guid.NewGuid().ToString("N"));

            Directory.CreateDirectory(tempDirectory);

            var audioPath = existingPath ??
                Path.Combine(tempDirectory, $"audio{extension}");

            try
            {
                if (hasUpload)
                {
                    await using var stream = new FileStream(
                        audioPath,
                        FileMode.CreateNew,
                        FileAccess.Write,
                        FileShare.None);

                    await file!.CopyToAsync(
                        stream,
                        HttpContext.RequestAborted);
                }

                var result = await _analysisService.AnalyzeAsync(
                    audioPath,
                    HttpContext.RequestAborted);

                return View("GerarCifra", result);
            }
            catch (Exception ex) when (
                ex is IOException or
                InvalidOperationException or
                System.ComponentModel.Win32Exception or
                OperationCanceledException)
            {
                TempData["Error"] =
                    $"Não foi possível gerar a letra e os acordes: {ex.Message}";

                ViewBag.SourceFileName = source;

                if (!string.IsNullOrWhiteSpace(source) &&
                    ResolveOriginalAudio(source) is not null)
                {
                    ViewBag.SourceUrl = Url.Action(
                        nameof(LibraryAudio),
                        "Audio",
                        new { fileName = source });
                }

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
        public async Task<IActionResult> BuscarMusica(
            string musica,
            string artista)
        {
            if (string.IsNullOrWhiteSpace(musica) ||
                string.IsNullOrWhiteSpace(artista))
            {
                TempData["Error"] =
                    "Informe o nome da música e do artista.";

                return View();
            }

            var downloaderCandidates = new[]
            {
                Path.Combine(AppContext.BaseDirectory, "YPT", "yt-dlp.exe"),
                Path.Combine(_env.ContentRootPath, "YPT", "yt-dlp.exe")
            };

            var downloader = downloaderCandidates.FirstOrDefault(
                System.IO.File.Exists);

            if (downloader is null)
            {
                TempData["Error"] =
                    $"yt-dlp não foi encontrado. Caminhos verificados: {string.Join("; ", downloaderCandidates)}";

                return View();
            }

            var tempPath = Path.Combine(
                _env.ContentRootPath,
                "TempUploads",
                Guid.NewGuid().ToString("N"));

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
                    .Split(
                        Path.PathSeparator,
                        StringSplitOptions.RemoveEmptyEntries)
                    .Select(directory =>
                        Path.Combine(directory.Trim('"'), "node.exe"))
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

                    startInfo.Environment["PATH"] =
                        ffmpegDirectory +
                        Path.PathSeparator +
                        Environment.GetEnvironmentVariable("PATH");
                }

                startInfo.ArgumentList.Add("-o");

                startInfo.ArgumentList.Add(
                    Path.Combine(tempPath, "audio.%(ext)s"));

                startInfo.ArgumentList.Add(
                    $"ytsearch1:{musica} {artista}");

                using var process = Process.Start(startInfo)
                    ?? throw new InvalidOperationException(
                        "Não foi possível iniciar yt-dlp.");

                var errorTask = process.StandardError.ReadToEndAsync();

                await process.WaitForExitAsync(
                    HttpContext.RequestAborted);

                var error = await errorTask;

                if (process.ExitCode != 0)
                {
                    throw new InvalidOperationException(
                        $"A busca/download falhou: {error.Trim()}");
                }

                var downloadedFile = Directory.GetFiles(tempPath)
                    .FirstOrDefault(path =>
                        !path.EndsWith(
                            ".part",
                            StringComparison.OrdinalIgnoreCase));

                if (downloadedFile is null)
                {
                    throw new FileNotFoundException(
                        "yt-dlp não gerou um arquivo de áudio.");
                }

                var libraryPath = GetAudioLibraryDirectory();

                Directory.CreateDirectory(libraryPath);

                var extension = Path.GetExtension(downloadedFile);

                var safeTitle = MakeSafeAudioTitle(
                    $"{musica} - {artista}");

                var originalName =
                    $"pesquisa-{safeTitle}-{Guid.NewGuid():N}{extension}";

                var originalPath = Path.Combine(
                    libraryPath,
                    originalName);

                System.IO.File.Move(downloadedFile, originalPath);

                var outputPath = await _audioService.SeparateAudioAsync(
                    originalPath);

                return await ShowTrackSelectionAsync(
                    outputPath,
                    originalName,
                    musica,
                    artista);
            }
            catch (Exception ex) when (
                ex is IOException or
                InvalidOperationException or
                System.ComponentModel.Win32Exception or
                OperationCanceledException)
            {
                TempData["Error"] =
                    $"Não foi possível buscar/processar o áudio: {ex.Message}";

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

        private async Task<IActionResult> ShowTrackSelectionAsync(
            string outputPath,
            string originalName,
            string? musica = null,
            string? artista = null)
        {
            ViewBag.Folder = Path.GetRelativePath(
                _env.WebRootPath,
                outputPath).Replace('\\', '/');

            ViewBag.AudioOriginal = originalName;
            ViewBag.Musica = musica;
            ViewBag.Artista = artista;

            var settings = await _settingsStore.GetAsync(
                HttpContext.RequestAborted);

            ViewBag.LyricsProvider = settings.LyricsProvider;

            ViewBag.CifraUrl =
                string.IsNullOrWhiteSpace(musica) ||
                string.IsNullOrWhiteSpace(artista)
                    ? null
                    : settings.LyricsProvider == "vagalume"
                        ? $"https://www.vagalume.com.br/search.php?q={Uri.EscapeDataString($"{musica} {artista}")}"
                        : BuildCifraClubUrl(musica, artista);

            return View("SelectTracks", GetTrackNames(outputPath));
        }

        private List<string> GetTrackNames(string outputPath) =>
            Directory.GetFiles(outputPath, "*.wav")
                .Where(path =>
                    !string.Equals(
                        Path.GetFileName(path),
                        "final_output.wav",
                        StringComparison.OrdinalIgnoreCase))
                .Select(Path.GetFileName)
                .Where(name => name is not null)
                .Cast<string>()
                .OrderBy(name => name)
                .ToList();

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReprocessLibraryAudio(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName) ||
                !fileName.StartsWith(
                    "pesquisa-",
                    StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest("Selecione uma pesquisa de áudio salva.");
            }

            var audioPath = ResolveOriginalAudio(fileName);

            if (audioPath is null)
            {
                TempData["Error"] =
                    "O áudio desta pesquisa não está mais disponível na biblioteca.";

                return RedirectToAction(nameof(BuscarMusica));
            }

            try
            {
                var (musica, artista) = GetSavedSearchMetadata(fileName);

                var outputPath = await _audioService.SeparateAudioAsync(
                    audioPath);

                return await ShowTrackSelectionAsync(
                    outputPath,
                    fileName,
                    musica,
                    artista);
            }
            catch (Exception ex) when (
                ex is IOException or
                InvalidOperationException or
                System.ComponentModel.Win32Exception or
                OperationCanceledException)
            {
                TempData["Error"] =
                    $"Não foi possível separar novamente o áudio salvo: {ex.Message}";

                return RedirectToAction(nameof(BuscarMusica));
            }
        }

        private async Task PopulateLyricsLookupAsync(
            string? source,
            string? musica,
            string? artista)
        {
            if (!string.IsNullOrWhiteSpace(source) &&
                (string.IsNullOrWhiteSpace(musica) ||
                 string.IsNullOrWhiteSpace(artista)))
            {
                var metadata = GetSavedSearchMetadata(source);

                musica = string.IsNullOrWhiteSpace(musica)
                    ? metadata.Music
                    : musica;

                artista = string.IsNullOrWhiteSpace(artista)
                    ? metadata.Artist
                    : artista;
            }

            var settings = await _settingsStore.GetAsync(
                HttpContext.RequestAborted);

            ViewBag.Musica = musica;
            ViewBag.Artista = artista;
            ViewBag.LyricsProvider = settings.LyricsProvider;

            ViewBag.LyricsSearchUrl =
                string.IsNullOrWhiteSpace(musica) ||
                string.IsNullOrWhiteSpace(artista)
                    ? null
                    : settings.LyricsProvider == "vagalume"
                        ? $"https://www.vagalume.com.br/search.php?q={Uri.EscapeDataString($"{musica} {artista}")}"
                        : BuildCifraClubUrl(musica, artista);
        }

        private static (string Music, string Artist) GetSavedSearchMetadata(
            string fileName)
        {
            var name = Path.GetFileNameWithoutExtension(fileName);

            if (!name.StartsWith(
                "pesquisa-",
                StringComparison.OrdinalIgnoreCase))
            {
                return (string.Empty, string.Empty);
            }

            var title = name["pesquisa-".Length..];

            var suffix = title.LastIndexOf('-');

            if (suffix > 0 &&
                Guid.TryParseExact(title[(suffix + 1)..], "N", out _))
            {
                title = title[..suffix];
            }

            var separator = title.LastIndexOf(
                " - ",
                StringComparison.Ordinal);

            return separator > 0
                ? (
                    title[..separator].Replace('-', ' '),
                    title[(separator + 3)..].Replace('-', ' ')
                  )
                : (title.Replace('-', ' '), string.Empty);
        }

        private string? ResolveOutputDirectory(string relativePath)
        {
            if (string.IsNullOrWhiteSpace(relativePath))
            {
                return null;
            }

            var outputRoot = Path.GetFullPath(
                Path.Combine(_env.WebRootPath, "outputs", "separated"));

            var fullPath = Path.GetFullPath(
                Path.Combine(_env.WebRootPath, relativePath));

            return fullPath.StartsWith(
                    outputRoot + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase) &&
                Directory.Exists(fullPath)
                    ? fullPath
                    : null;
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
                    TempData["Error"] =
                        "O áudio original não está disponível para edição. Carregue o arquivo novamente.";

                    return View(model);
                }

                model.Segments.Add(new AudioEditSegmentInput
                {
                    ExistingFileName = source,
                    StartTime = "00:00:00",
                    EndTime = "00:05:00"
                });

                ViewBag.SourceUrl = Url.Action(
                    nameof(LibraryAudio),
                    "Audio",
                    new { fileName = source });
            }

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(2_000_000_000)]
        [RequestFormLimits(MultipartBodyLengthLimit = 2_000_000_000)]
        public async Task<IActionResult> AudioEditor(
            AudioEditorPageModel model)
        {
            ViewBag.Segments = model.Segments;

            var existingSource = model.Segments
                .FirstOrDefault(segment =>
                    !string.IsNullOrWhiteSpace(segment.ExistingFileName))
                ?.ExistingFileName;

            if (ResolveOriginalAudio(existingSource) is not null)
            {
                ViewBag.SourceUrl = Url.Action(
                    nameof(LibraryAudio),
                    "Audio",
                    new { fileName = existingSource });
            }

            // Limite de até 100 clipes por projeto.
            if (model.Segments.Count is < 1 or > 100)
            {
                TempData["Error"] =
                    "Adicione de 1 a 100 trechos para montar o repertório.";

                return View(model);
            }

            var tempDirectory = Path.Combine(
                Path.GetTempPath(),
                "AudioSeparatorApp",
                "editor",
                Guid.NewGuid().ToString("N"));

            var outputId = Guid.NewGuid().ToString("N");

            var outputFileName = $"repertorio-editado-{outputId}.mp3";

            var outputPath = Path.Combine(
                GetAudioLibraryDirectory(),
                outputFileName);

            Directory.CreateDirectory(tempDirectory);
            Directory.CreateDirectory(GetAudioLibraryDirectory());

            var inputPaths = new List<string>();
            var startTimes = new List<TimeSpan>();
            var endTimes = new List<TimeSpan>();
            var timelineStarts = new List<TimeSpan>();
            var trackNumbers = new List<int>();
            var volumePercentages = new List<int>();
            var silencedSegments = new List<bool>();

            try
            {
                var supportedExtensions = new HashSet<string>(
                    StringComparer.OrdinalIgnoreCase)
                {
                    ".mp3", ".wav", ".flac", ".m4a", ".aac",
                    ".ogg", ".opus", ".wma", ".mp4", ".mkv", ".webm"
                };

                foreach (var (segment, index) in model.Segments.Select(
                    (segment, index) => (segment, index)))
                {
                    var hasUpload = segment.File is { Length: > 0 };

                    var extension = hasUpload
                        ? Path.GetExtension(
                            Path.GetFileName(segment.File!.FileName))
                        : Path.GetExtension(segment.ExistingFileName);

                    if (!supportedExtensions.Contains(extension))
                    {
                        throw new InvalidOperationException(
                            $"Selecione um arquivo de áudio válido para o trecho {index + 1}.");
                    }

                    var existingPath = hasUpload
                        ? null
                        : ResolveOriginalAudio(segment.ExistingFileName);

                    if (!hasUpload && existingPath is null)
                    {
                        throw new InvalidOperationException(
                            $"O arquivo original do trecho {index + 1} não está mais disponível. Selecione-o novamente.");
                    }

                    if (!TryParseEditorTime(segment.StartTime, out var start) ||
                        !TryParseEditorTime(segment.EndTime, out var end))
                    {
                        throw new InvalidOperationException(
                            $"Informe início e fim do trecho {index + 1} no formato HH:MM:SS.");
                    }

                    if (start < TimeSpan.Zero ||
                        end <= start ||
                        end > TimeSpan.FromHours(2))
                    {
                        throw new InvalidOperationException(
                            $"Os tempos do trecho {index + 1} são inválidos ou ultrapassam 2 horas.");
                    }

                    // Limite de 20 faixas independentes.
                    if (!TryParseEditorTime(
                            segment.TimelineStartTime,
                            out var timelineStart) ||
                        timelineStart < TimeSpan.Zero ||
                        segment.TrackNumber is < 1 or > 20 ||
                        segment.VolumePercent is < 0 or > 100)
                    {
                        throw new InvalidOperationException(
                            $"Confira a posição, faixa (1 a 20) e volume (0 a 100%) do trecho {index + 1}.");
                    }

                    var inputPath = existingPath ??
                        Path.Combine(
                            tempDirectory,
                            $"segment-{index:D3}{extension}");

                    if (hasUpload)
                    {
                        await using var stream = new FileStream(
                            inputPath,
                            FileMode.CreateNew,
                            FileAccess.Write,
                            FileShare.None);

                        await segment.File!.CopyToAsync(
                            stream,
                            HttpContext.RequestAborted);
                    }

                    inputPaths.Add(inputPath);
                    startTimes.Add(start);
                    endTimes.Add(end);
                    timelineStarts.Add(timelineStart);
                    trackNumbers.Add(segment.TrackNumber);
                    volumePercentages.Add(segment.VolumePercent);
                    silencedSegments.Add(segment.IsSilenced);
                }

                await _audioService.BuildRepertoireAsync(
                    inputPaths,
                    startTimes,
                    endTimes,
                    timelineStarts,
                    trackNumbers,
                    volumePercentages,
                    silencedSegments,
                    outputPath);

                ViewBag.ResultUrl = Url.Action(
                    nameof(LibraryAudio),
                    "Audio",
                    new { fileName = outputFileName });

                ViewBag.ResultId = outputId;

                return View(model);
            }
            catch (Exception ex) when (
                ex is IOException or
                InvalidOperationException or
                System.ComponentModel.Win32Exception or
                OperationCanceledException)
            {
                if (System.IO.File.Exists(outputPath))
                {
                    System.IO.File.Delete(outputPath);
                }

                TempData["Error"] =
                    $"Não foi possível montar o repertório: {ex.Message}";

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

            var libraryFileName = $"repertorio-editado-{id}.mp3";

            var libraryPath = Path.GetFullPath(
                Path.Combine(
                    GetAudioLibraryDirectory(),
                    libraryFileName));

            if (IsFileInDirectory(
                    libraryPath,
                    Path.GetFullPath(GetAudioLibraryDirectory())) &&
                System.IO.File.Exists(libraryPath))
            {
                return PhysicalFile(
                    libraryPath,
                    "audio/mpeg",
                    "repertorio-editado.mp3");
            }

            var editedRoot = Path.GetFullPath(
                Path.Combine(_env.WebRootPath, "outputs", "edited"));

            var legacyPath = Path.GetFullPath(
                Path.Combine(editedRoot, id, "repertorio.mp3"));

            if (!IsFileInDirectory(legacyPath, editedRoot) ||
                !System.IO.File.Exists(legacyPath))
            {
                return NotFound();
            }

            return PhysicalFile(
                legacyPath,
                "audio/mpeg",
                "repertorio-editado.mp3");
        }

        private string? ResolveOriginalAudio(string? fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName) ||
                Path.GetFileName(fileName) != fileName)
            {
                return null;
            }

            if (TryParseEditedAudioKey(fileName, out var editedId))
            {
                var editedRoot = Path.GetFullPath(
                    Path.Combine(_env.WebRootPath, "outputs", "edited"));

                var editedPath = Path.GetFullPath(
                    Path.Combine(editedRoot, editedId, "repertorio.mp3"));

                return IsFileInDirectory(editedPath, editedRoot) &&
                    System.IO.File.Exists(editedPath)
                        ? editedPath
                        : null;
            }

            if (!SupportedAudioExtensions.Contains(
                Path.GetExtension(fileName)))
            {
                return null;
            }

            foreach (var root in new[]
            {
                GetAudioLibraryDirectory(),
                Path.Combine(_env.WebRootPath, "uploads")
            })
            {
                var fullRoot = Path.GetFullPath(root);

                var filePath = Path.GetFullPath(
                    Path.Combine(fullRoot, fileName));

                if (IsFileInDirectory(filePath, fullRoot) &&
                    System.IO.File.Exists(filePath))
                {
                    return filePath;
                }
            }

            return null;
        }

        private string GetAudioLibraryDirectory()
        {
            var baseDirectory = Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData);

            if (string.IsNullOrWhiteSpace(baseDirectory))
            {
                baseDirectory = _env.ContentRootPath;
            }

            return Path.Combine(
                baseDirectory,
                "AudioSeparatorApp",
                "AudioLibrary");
        }

        private static bool IsFileInDirectory(
            string filePath,
            string directory) =>
            filePath.StartsWith(
                Path.GetFullPath(directory) + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase);

        private static bool TryParseEditedAudioKey(
            string? fileName,
            out string id)
        {
            id = string.Empty;

            const string prefix = "edited-";

            if (fileName is null ||
                !fileName.StartsWith(
                    prefix,
                    StringComparison.OrdinalIgnoreCase) ||
                !fileName.EndsWith(
                    ".mp3",
                    StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var candidate = fileName[prefix.Length..^4];

            if (!Guid.TryParseExact(candidate, "N", out _))
            {
                return false;
            }

            id = candidate;

            return true;
        }

        private static string GetAudioDisplayName(
            string fileName,
            DateTime modifiedUtc)
        {
            var name = Path.GetFileNameWithoutExtension(fileName);

            if (name.StartsWith(
                "pesquisa-",
                StringComparison.OrdinalIgnoreCase))
            {
                var suffix = name.LastIndexOf('-');

                var title =
                    suffix > 9 &&
                    Guid.TryParseExact(name[(suffix + 1)..], "N", out _)
                        ? name[9..suffix]
                        : name[9..];

                return $"Pesquisa — {title.Replace('-', ' ')}";
            }

            if (Guid.TryParseExact(name, "N", out _))
            {
                return $"Áudio salvo — {modifiedUtc.ToLocalTime():g}";
            }

            if (name.StartsWith(
                "repertorio-editado-",
                StringComparison.OrdinalIgnoreCase))
            {
                return $"Mixagem editada — {modifiedUtc.ToLocalTime():g}";
            }

            return name;
        }

        private static string MakeSafeAudioTitle(string title)
        {
            var safeTitle = Regex.Replace(
                title,
                @"[^\p{L}\p{N} _-]+",
                " ");

            safeTitle = Regex.Replace(
                safeTitle,
                @"\s+",
                " ").Trim(' ', '.', '-');

            if (safeTitle.Length > 80)
            {
                safeTitle = safeTitle[..80].TrimEnd(' ', '.', '-');
            }

            return string.IsNullOrWhiteSpace(safeTitle)
                ? "audio"
                : safeTitle;
        }

        private static string GetAudioContentType(string path) =>
            Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".mp3" => "audio/mpeg",
                ".wav" => "audio/wav",
                ".m4a" => "audio/mp4",
                ".mp4" => "video/mp4",
                ".webm" => "audio/webm",
                _ => "application/octet-stream"
            };

        private static readonly HashSet<string> SupportedAudioExtensions =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ".mp3", ".wav", ".flac", ".m4a", ".aac",
                ".ogg", ".opus", ".wma", ".mp4", ".mkv", ".webm"
            };

        private static bool TryParseEditorTime(
            string value,
            out TimeSpan result) =>
            TimeSpan.TryParseExact(
                value,
                [@"h\:mm\:ss", @"hh\:mm\:ss"],
                CultureInfo.InvariantCulture,
                out result);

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
                TempData["Error"] =
                    "Selecione um arquivo de áudio válido.";

                return RedirectToAction("Upload");
            }

            var extension = Path.GetExtension(
                Path.GetFileName(file.FileName));

            var audioExtensions = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase)
            {
                ".mp3", ".wav", ".flac", ".m4a", ".aac",
                ".ogg", ".opus", ".wma", ".mp4", ".mkv", ".webm"
            };

            if (!audioExtensions.Contains(extension))
            {
                TempData["Error"] =
                    "O formato do arquivo não é suportado.";

                return RedirectToAction("Upload");
            }

            var uploadsPath = GetAudioLibraryDirectory();

            Directory.CreateDirectory(uploadsPath);

            var savedName = $"{Guid.NewGuid():N}{extension}";

            var savedPath = Path.Combine(uploadsPath, savedName);

            try
            {
                await using (var stream = new FileStream(
                    savedPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None))
                {
                    await file.CopyToAsync(
                        stream,
                        HttpContext.RequestAborted);
                }

                var outputDir = await _audioService.SeparateAudioAsync(
                    savedPath);

                ViewBag.Folder = Path.GetRelativePath(
                    _env.WebRootPath,
                    outputDir).Replace('\\', '/');

                ViewBag.AudioOriginal = savedName;

                TempData["Success"] =
                    "Áudio separado com sucesso!";

                return View(
                    "SelectTracks",
                    GetTrackNames(outputDir));
            }
            catch (Exception ex) when (
                ex is IOException or
                InvalidOperationException or
                System.ComponentModel.Win32Exception or
                OperationCanceledException)
            {
                TempData["Error"] =
                    $"Erro ao processar o áudio: {ex.Message}";

                return RedirectToAction("Upload");
            }
        }

        [HttpPost]
        public async Task<IActionResult> ExportSelected(
            string folder,
            List<string>? tracksToRemove)
        {
            var outputDir = ResolveOutputDirectory(folder);

            if (outputDir is null)
            {
                TempData["Error"] =
                    "A pasta de faixas não é válida.";

                return RedirectToAction("Upload");
            }

            try
            {
                var finalFile = await _audioService.MixTracksAsync(
                    outputDir,
                    tracksToRemove ?? new List<string>());

                TempData["Success"] =
                    $"Mixagem exportada para {Path.GetFileName(finalFile)}.";

                ViewBag.Folder = folder;
                ViewBag.AudioOriginal = null;

                return View(
                    "SelectTracks",
                    GetTrackNames(outputDir));
            }
            catch (Exception ex) when (
                ex is IOException or
                InvalidOperationException or
                System.ComponentModel.Win32Exception)
            {
                TempData["Error"] =
                    $"Erro ao exportar as faixas: {ex.Message}";

                ViewBag.Folder = folder;

                return View(
                    "SelectTracks",
                    GetTrackNames(outputDir));
            }
        }

        [HttpGet]
        public IActionResult Resultado(string outputDir)
        {
            var resolvedPath = ResolveOutputDirectory(outputDir);

            if (resolvedPath is null)
            {
                TempData["Error"] =
                    "Diretório de saída inválido.";

                return RedirectToAction("Upload");
            }

            ViewBag.OutputDir = outputDir;
            ViewBag.Files = GetTrackNames(resolvedPath);

            return View();
        }

        [HttpPost]
        public async Task<IActionResult> Mix(
            string outputDir,
            List<string>? tracksToRemove)
        {
            var resolvedPath = ResolveOutputDirectory(outputDir);

            if (resolvedPath is null)
            {
                TempData["Error"] =
                    "Diretório inválido para mixagem.";

                return RedirectToAction("Upload");
            }

            try
            {
                var finalFile = await _audioService.MixTracksAsync(
                    resolvedPath,
                    tracksToRemove ?? new List<string>());

                TempData["Success"] =
                    $"Mixagem concluída! Arquivo final: {Path.GetFileName(finalFile)}";
            }
            catch (Exception ex) when (
                ex is IOException or
                InvalidOperationException or
                System.ComponentModel.Win32Exception)
            {
                TempData["Error"] =
                    $"Erro na mixagem: {ex.Message}";
            }

            return RedirectToAction("Resultado", new { outputDir });
        }

        [HttpGet]
        public IActionResult Download(string folder, string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName) ||
                Path.GetFileName(fileName) != fileName)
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

            return PhysicalFile(
                filePath,
                "application/octet-stream",
                fileName);
        }

        private string? BuildCifraClubUrl(
            string musica,
            string artista)
        {
            var artistSlug = GerarSlug(artista);
            var songSlug = GerarSlug(musica);

            return string.IsNullOrEmpty(artistSlug) ||
                   string.IsNullOrEmpty(songSlug)
                ? null
                : $"https://www.cifraclub.com.br/{artistSlug}/{songSlug}/";
        }

        // Método utilitário para gerar slug
        private string GerarSlug(string texto)
        {
            if (string.IsNullOrWhiteSpace(texto))
            {
                return "";
            }

            string normalized = texto.ToLowerInvariant().Trim();

            normalized = normalized.Normalize(
                NormalizationForm.FormD);

            var sb = new StringBuilder();

            foreach (char c in normalized)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) !=
                    UnicodeCategory.NonSpacingMark)
                {
                    sb.Append(c);
                }
            }

            normalized = sb.ToString();

            normalized = Regex.Replace(
                normalized,
                @"[\(\[].*?[\)\]]",
                "");

            normalized = Regex.Replace(
                normalized,
                @"[^a-z0-9]+",
                "-");

            normalized = Regex.Replace(
                normalized,
                @"-+",
                "-").Trim('-');

            return normalized;
        }
    }
}
