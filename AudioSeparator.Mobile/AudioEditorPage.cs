using System.Globalization;
using System.Text;
using AudioSeparator.Mobile.Services;
using Android.Content;
using Android.Provider;

namespace AudioSeparator.Mobile;

public sealed class AudioEditorPage : ContentPage
{
    private readonly MobileAudioEditorService _editorService = new();
    private readonly VerticalStackLayout _segmentsLayout = new() { Spacing = 12 };
    private readonly Button _buildButton;
    private readonly Button _previewButton;
    private readonly Button _exportButton;
    private readonly Label _statusLabel = new() { TextColor = Colors.White, LineBreakMode = LineBreakMode.WordWrap };
    private readonly List<SegmentInput> _segments = [];
    private string? _currentOutputPath;

    public AudioEditorPage()
    {
        Title = "Editor de áudio";
        BackgroundColor = Color.FromArgb("#121212");
        var addButton = new Button { Text = "Adicionar músicas ou gravações" };
        addButton.Clicked += AddFilesAsync;
        _buildButton = new Button { Text = "Cortar e montar repertório", BackgroundColor = Color.FromArgb("#00c4cc"), TextColor = Colors.Black };
        _buildButton.Clicked += BuildRepertoireAsync;
        _previewButton = new Button { Text = "Ouvir repertório", IsVisible = false };
        _previewButton.Clicked += PreviewRepertoireAsync;
        _exportButton = new Button { Text = "Exportar para Downloads", IsVisible = false, IsEnabled = false };
        _exportButton.Clicked += ExportRepertoireAsync;

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(20, 24),
                Spacing = 14,
                Children =
                {
                    new Label { Text = "Editor de áudio e repertório", FontSize = 25, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#00c4cc") },
                    new Label { Text = "Adicione arquivos na ordem desejada, ajuste o início e o fim de cada trecho e monte um único WAV de até 2 horas. Áudios longos exigem bastante espaço livre.", TextColor = Colors.LightGray },
                    addButton,
                    _segmentsLayout,
                    _buildButton,
                    _previewButton,
                    _exportButton,
                    _statusLabel
                }
            }
        };
    }

    private async void AddFilesAsync(object? sender, EventArgs e)
    {
        var selectedFiles = await FilePicker.Default.PickMultipleAsync(new PickOptions
        {
            PickerTitle = "Selecione músicas ou gravações MP3/WAV",
            FileTypes = AudioInputService.SupportedFileTypes
        });
        if (selectedFiles is null)
        {
            return;
        }

        var inputDirectory = Path.Combine(FileSystem.AppDataDirectory, "audio-editor", "inputs");
        Directory.CreateDirectory(inputDirectory);
        foreach (var selectedFile in selectedFiles)
        {
            string? convertedPath = null;
            string? savedPath = null;
            try
            {
                _statusLabel.Text = $"Preparando {selectedFile.FileName}...";
                convertedPath = await AudioInputService.CopyToWavAsync(selectedFile, CancellationToken.None);
                savedPath = Path.Combine(inputDirectory, $"{Guid.NewGuid():N}.wav");
                await using (var source = File.OpenRead(convertedPath))
                await using (var destination = File.Create(savedPath))
                {
                    await source.CopyToAsync(destination);
                }
                var duration = _editorService.GetDuration(savedPath);
                AddSegment(savedPath, selectedFile.FileName, duration);
                _currentOutputPath = null;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or Java.Lang.RuntimeException)
            {
                if (savedPath is not null && File.Exists(savedPath))
                {
                    File.Delete(savedPath);
                }
                await DisplayAlertAsync("Não foi possível adicionar o áudio", $"{selectedFile.FileName}: {ex.Message}", "OK");
            }
            finally
            {
                if (convertedPath is not null && File.Exists(convertedPath))
                {
                    File.Delete(convertedPath);
                }
            }
        }
        _statusLabel.Text = $"{_segments.Count} trecho(s) na lista. Ajuste os tempos e a ordem antes de montar.";
        UpdateExportButtons();
    }

    private void AddSegment(string path, string name, TimeSpan duration)
    {
        var startEntry = new Entry { Text = "00:00:00", Keyboard = Keyboard.Text, Placeholder = "HH:MM:SS", TextColor = Colors.White };
        var endEntry = new Entry { Text = duration.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture), Keyboard = Keyboard.Text, Placeholder = "HH:MM:SS", TextColor = Colors.White };
        startEntry.TextChanged += InvalidateOutput;
        endEntry.TextChanged += InvalidateOutput;
        var segment = new SegmentInput(path, name, startEntry, endEntry);
        var moveUpButton = new Button { Text = "↑" };
        moveUpButton.Clicked += (_, _) => MoveSegment(segment, -1);
        var moveDownButton = new Button { Text = "↓" };
        moveDownButton.Clicked += (_, _) => MoveSegment(segment, 1);
        var removeButton = new Button { Text = "Remover" };
        removeButton.Clicked += (_, _) =>
        {
            _segments.Remove(segment);
            _segmentsLayout.Children.Remove(segment.Card);
            _currentOutputPath = null;
            if (File.Exists(segment.Path))
            {
                File.Delete(segment.Path);
            }
            _statusLabel.Text = $"{_segments.Count} trecho(s) na lista.";
            UpdateExportButtons();
        };
        var card = new Border
        {
            Stroke = Color.FromArgb("#444444"),
            StrokeThickness = 1,
            Padding = 12,
            Content = new VerticalStackLayout
            {
                Spacing = 8,
                Children =
                {
                    new Label { Text = name, TextColor = Colors.White, FontAttributes = FontAttributes.Bold },
                    new Label { Text = $"Duração: {duration:hh\\:mm\\:ss}", TextColor = Colors.LightGray },
                    new HorizontalStackLayout { Spacing = 8, Children = { new Label { Text = "Início", TextColor = Colors.White, VerticalTextAlignment = TextAlignment.Center }, startEntry, new Label { Text = "Fim", TextColor = Colors.White, VerticalTextAlignment = TextAlignment.Center }, endEntry } },
                    new HorizontalStackLayout { Spacing = 8, Children = { moveUpButton, moveDownButton, removeButton } }
                }
            }
        };
        segment.Card = card;
        _segments.Add(segment);
        _segmentsLayout.Children.Add(card);
    }

    private void MoveSegment(SegmentInput segment, int offset)
    {
        var currentIndex = _segments.IndexOf(segment);
        var targetIndex = currentIndex + offset;
        if (currentIndex < 0 || targetIndex < 0 || targetIndex >= _segments.Count)
        {
            return;
        }
        _segments.RemoveAt(currentIndex);
        _segments.Insert(targetIndex, segment);
        _segmentsLayout.Children.Remove(segment.Card);
        _segmentsLayout.Children.Insert(targetIndex, segment.Card);
        _currentOutputPath = null;
        UpdateExportButtons();
    }

    private void InvalidateOutput(object? sender, TextChangedEventArgs e)
    {
        _currentOutputPath = null;
        UpdateExportButtons();
    }

    private async void BuildRepertoireAsync(object? sender, EventArgs e)
    {
        if (_segments.Count == 0)
        {
            await DisplayAlertAsync("Sem áudios", "Adicione pelo menos um arquivo antes de montar o repertório.", "OK");
            return;
        }

        var editSegments = new List<AudioEditSegment>();
        foreach (var segment in _segments)
        {
            if (!TryParseTime(segment.StartEntry.Text, out var start) || !TryParseTime(segment.EndEntry.Text, out var end))
            {
                await DisplayAlertAsync("Tempo inválido", $"Informe início e fim de {segment.Name} no formato HH:MM:SS.", "OK");
                return;
            }
            editSegments.Add(new AudioEditSegment(segment.Path, start, end));
        }

        _buildButton.IsEnabled = false;
        _previewButton.IsEnabled = false;
        _exportButton.IsEnabled = false;
        _segmentsLayout.IsEnabled = false;
        _statusLabel.Text = "Cortando os trechos e montando o repertório...";
        try
        {
            _currentOutputPath = await _editorService.JoinSegmentsAsync(editSegments, CancellationToken.None);
            _statusLabel.Text = "Repertório montado. Ouça a prévia antes de exportar.";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException)
        {
            _currentOutputPath = null;
            _statusLabel.Text = $"Não foi possível montar o repertório: {ex.Message}";
            await DisplayAlertAsync("Falha ao montar repertório", ex.Message, "OK");
        }
        finally
        {
            _segmentsLayout.IsEnabled = true;
            _buildButton.IsEnabled = true;
            _previewButton.IsVisible = _currentOutputPath is not null;
            UpdateExportButtons();
        }
    }

    private async void PreviewRepertoireAsync(object? sender, EventArgs e)
    {
        if (_currentOutputPath is null || !File.Exists(_currentOutputPath))
        {
            return;
        }
        try
        {
            if (!await Launcher.Default.OpenAsync(new OpenFileRequest("Prévia do repertório", new ReadOnlyFile(_currentOutputPath))))
            {
                throw new InvalidOperationException("Não foi encontrado um reprodutor de áudio compatível neste aparelho.");
            }
            _statusLabel.Text = "Prévia aberta no reprodutor. Volte ao app para exportar o arquivo.";
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or Java.Lang.RuntimeException)
        {
            _statusLabel.Text = $"Não foi possível abrir a prévia: {ex.Message}";
            await DisplayAlertAsync("Falha ao abrir prévia", ex.Message, "OK");
        }
    }

    private async void ExportRepertoireAsync(object? sender, EventArgs e)
    {
        if (_currentOutputPath is null || !File.Exists(_currentOutputPath))
        {
            return;
        }
        _exportButton.IsEnabled = false;
        try
        {
            await SaveToDownloadsAsync(_currentOutputPath, "repertorio-editado.wav");
            _statusLabel.Text = "Repertório salvo em Downloads\\repertorio-editado.wav";
            await DisplayAlertAsync("Exportação concluída", "O arquivo repertorio-editado.wav foi salvo na pasta Downloads.", "OK");
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or Java.Lang.RuntimeException)
        {
            _statusLabel.Text = $"Não foi possível salvar em Downloads: {ex.Message}";
            await DisplayAlertAsync("Falha na exportação", ex.Message, "OK");
        }
        finally
        {
            UpdateExportButtons();
        }
    }

    private static async Task SaveToDownloadsAsync(string sourcePath, string fileName)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(29))
        {
            var permission = await Permissions.RequestAsync<Permissions.StorageWrite>();
            if (permission != PermissionStatus.Granted)
            {
                throw new UnauthorizedAccessException("É necessária permissão para gravar na pasta Downloads.");
            }
            var downloadsDirectory = Android.OS.Environment.GetExternalStoragePublicDirectory(Android.OS.Environment.DirectoryDownloads)
                ?? throw new IOException("A pasta Downloads não está disponível.");
            Directory.CreateDirectory(downloadsDirectory.AbsolutePath);
            await using var source = File.OpenRead(sourcePath);
            await using var destination = File.Create(Path.Combine(downloadsDirectory.AbsolutePath, fileName));
            await source.CopyToAsync(destination);
            return;
        }

        var resolver = Android.App.Application.Context.ContentResolver
            ?? throw new InvalidOperationException("O armazenamento Android não está disponível.");
        var downloadsUri = MediaStore.Downloads.ExternalContentUri
            ?? throw new InvalidOperationException("A pasta Downloads do Android não está disponível.");
        var values = new ContentValues();
        values.Put(MediaStore.IMediaColumns.DisplayName, fileName);
        values.Put(MediaStore.IMediaColumns.MimeType, "audio/wav");
        values.Put(MediaStore.IMediaColumns.RelativePath, Android.OS.Environment.DirectoryDownloads);
        values.Put(MediaStore.IMediaColumns.IsPending, 1);
        var outputUri = resolver.Insert(downloadsUri, values)
            ?? throw new IOException("O Android não conseguiu criar o arquivo em Downloads.");
        try
        {
            await using (var source = File.OpenRead(sourcePath))
            using (var destination = resolver.OpenOutputStream(outputUri)
                ?? throw new IOException("O Android não conseguiu abrir o arquivo de destino."))
            {
                await source.CopyToAsync(destination);
            }
            var completed = new ContentValues();
            completed.Put(MediaStore.IMediaColumns.IsPending, 0);
            if (resolver.Update(outputUri, completed, null, null) == 0)
            {
                throw new IOException("O Android não confirmou a gravação do repertório em Downloads.");
            }
        }
        catch
        {
            resolver.Delete(outputUri, null, null);
            throw;
        }
    }

    private static bool TryParseTime(string? value, out TimeSpan result) =>
        TimeSpan.TryParseExact(value, [@"h\:mm\:ss", @"hh\:mm\:ss"], CultureInfo.InvariantCulture, out result);

    private void UpdateExportButtons()
    {
        var hasOutput = _currentOutputPath is not null && File.Exists(_currentOutputPath);
        _previewButton.IsVisible = hasOutput;
        _exportButton.IsVisible = hasOutput;
        _exportButton.IsEnabled = hasOutput;
    }

    private sealed class SegmentInput(string path, string name, Entry startEntry, Entry endEntry)
    {
        public string Path { get; } = path;
        public string Name { get; } = name;
        public Entry StartEntry { get; } = startEntry;
        public Entry EndEntry { get; } = endEntry;
        public Border Card { get; set; } = null!;
    }
}
