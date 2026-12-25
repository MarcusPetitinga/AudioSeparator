using AudioSeparator.Mobile.Models;
using AudioSeparator.Mobile.Services;
using Android.Content;
using Android.Provider;
using Microsoft.ML.OnnxRuntime;

namespace AudioSeparator.Mobile;

public sealed class MainPage : ContentPage
{
    private readonly AudioAnalysisService _analysisService = new();
    private readonly DemucsSeparationService _separationService = new();
    private readonly StemMixService _mixService = new();
    private readonly Button _analyzeButton;
    private readonly Button _separateButton;
    private readonly Button _cancelButton;
    private readonly Button _previewMixButton;
    private readonly Button _exportMixButton;
    private readonly ActivityIndicator _activityIndicator;
    private readonly ProgressBar _separationProgress;
    private readonly Label _statusLabel;
    private readonly Label _lyricsLabel;
    private readonly Label _chordsLabel;
    private readonly Editor _chordSheetEditor;
    private readonly Button _shareChordSheetButton;
    private readonly Entry _cifraSongEntry;
    private readonly Entry _cifraArtistEntry;
    private readonly Picker _lyricsProviderPicker;
    private readonly Switch _fastSeparationSwitch;
    private readonly VerticalStackLayout _stemsLayout;
    private readonly VerticalStackLayout _resultsSection;
    private readonly VerticalStackLayout _analysisResults;
    private readonly Dictionary<string, CheckBox> _removeSelections = new(StringComparer.Ordinal);
    private SeparationResult? _currentSeparation;
    private CancellationTokenSource? _separationCancellation;
    private string? _currentMixPath;
    private string _currentTrackName = "musica";

    public MainPage()
    {
        Title = "Separador de Áudio";
        BackgroundColor = Color.FromArgb("#121212");
        _analyzeButton = new Button
        {
            Text = "Selecionar MP3/WAV e analisar",
            BackgroundColor = Color.FromArgb("#303f9f"),
            TextColor = Colors.White
        };
        _analyzeButton.Clicked += AnalyzeAudioAsync;
        _separateButton = new Button
        {
            Text = "Selecionar MP3/WAV e separar as faixas",
            BackgroundColor = Color.FromArgb("#00c4cc"),
            TextColor = Colors.Black
        };
        _separateButton.Clicked += SeparateAudioAsync;
        _previewMixButton = new Button
        {
            Text = "Ouvir mixagem",
            BackgroundColor = Color.FromArgb("#303f9f"),
            TextColor = Colors.White,
            IsVisible = false
        };
        _previewMixButton.Clicked += PreviewMixAsync;
        _exportMixButton = new Button
        {
            Text = "Exportar mixagem para Downloads",
            BackgroundColor = Color.FromArgb("#00c4cc"),
            TextColor = Colors.Black,
            IsVisible = false,
            IsEnabled = false
        };
        _exportMixButton.Clicked += ExportMixAsync;
        _cancelButton = new Button { Text = "Cancelar separação", IsVisible = false };
        _cancelButton.Clicked += (_, _) => _separationCancellation?.Cancel();
        _activityIndicator = new ActivityIndicator { IsVisible = false, Color = Color.FromArgb("#00c4cc") };
        _separationProgress = new ProgressBar { IsVisible = false, Progress = 0, ProgressColor = Color.FromArgb("#00c4cc") };
        _statusLabel = new Label { TextColor = Colors.White };
        _lyricsLabel = new Label { TextColor = Colors.White, LineBreakMode = LineBreakMode.WordWrap };
        _chordsLabel = new Label { TextColor = Colors.White, LineBreakMode = LineBreakMode.WordWrap };
        _chordSheetEditor = new Editor { TextColor = Colors.White, BackgroundColor = Color.FromArgb("#1e1e1e"), AutoSize = EditorAutoSizeOption.TextChanges, MinimumHeightRequest = 180 };
        _shareChordSheetButton = new Button { Text = "Compartilhar/salvar cifra editada" };
        _shareChordSheetButton.Clicked += ShareChordSheetAsync;
        _cifraSongEntry = new Entry { Placeholder = "Nome da música", TextColor = Colors.White };
        _cifraArtistEntry = new Entry { Placeholder = "Artista", TextColor = Colors.White };
        _lyricsProviderPicker = new Picker
        {
            Title = "Provedor de cifras/letras",
            ItemsSource = new[] { "Cifra Club", "Vagalume" },
            SelectedIndex = Preferences.Default.Get("lyrics-provider", "cifraclub") == "vagalume" ? 1 : 0,
            TextColor = Colors.White
        };
        _lyricsProviderPicker.SelectedIndexChanged += (_, _) =>
            Preferences.Default.Set("lyrics-provider", _lyricsProviderPicker.SelectedIndex == 1 ? "vagalume" : "cifraclub");
        _fastSeparationSwitch = new Switch { IsToggled = Preferences.Default.Get("fast-separation", true) };
        _fastSeparationSwitch.Toggled += (_, args) => Preferences.Default.Set("fast-separation", args.Value);
        _stemsLayout = new VerticalStackLayout { Spacing = 12 };
        _resultsSection = new VerticalStackLayout { Spacing = 12, IsVisible = false };
        _resultsSection.Children.Add(new Label
        {
            Text = "Faixas separadas",
            FontSize = 22,
            TextColor = Color.FromArgb("#00c4cc")
        });
        _resultsSection.Children.Add(new Label
        {
            Text = "Marque Remover nas faixas que não quer ouvir. Gere a mixagem para ouvir; depois, exporte o WAV para Downloads.",
            TextColor = Colors.LightGray
        });
        _resultsSection.Children.Add(_previewMixButton);
        _resultsSection.Children.Add(_exportMixButton);
        _resultsSection.Children.Add(_stemsLayout);

        _analysisResults = new VerticalStackLayout { Spacing = 8, IsVisible = false };
        _analysisResults.Children.Add(new Label { Text = "Letra reconhecida", FontSize = 20, TextColor = Color.FromArgb("#00c4cc") });
        _analysisResults.Children.Add(_lyricsLabel);
        _analysisResults.Children.Add(new Label { Text = "Acordes estimados (aprox. a cada 2 segundos)", FontSize = 20, TextColor = Color.FromArgb("#00c4cc") });
        _analysisResults.Children.Add(_chordsLabel);
        _analysisResults.Children.Add(new Label { Text = "Cifra automática para revisar e editar", FontSize = 20, TextColor = Color.FromArgb("#00c4cc") });
        _analysisResults.Children.Add(new Label { Text = "O reconhecimento de voz pode errar palavras cantadas. Revise o texto; para cifras publicadas, escolha Cifra Club ou Vagalume na busca abaixo.", TextColor = Colors.LightGray });
        _analysisResults.Children.Add(_chordSheetEditor);
        _analysisResults.Children.Add(_shareChordSheetButton);

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(20, 24),
                Spacing = 14,
                Children =
                {
                    new Label
                    {
                        Text = "Separador de Áudio",
                        FontSize = 28,
                        FontAttributes = FontAttributes.Bold,
                        TextColor = Color.FromArgb("#00c4cc"),
                        HorizontalTextAlignment = TextAlignment.Center
                    },
                    new Label
                    {
                        Text = "Tudo é processado neste aparelho. Escolha uma tarefa abaixo.",
                        TextColor = Colors.LightGray,
                        HorizontalTextAlignment = TextAlignment.Center
                    },
                    new Label { Text = "Configurações", FontSize = 21, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                    _lyricsProviderPicker,
                    new HorizontalStackLayout { Spacing = 8, Children = { _fastSeparationSwitch, new Label { Text = "Priorizar rapidez na separação", TextColor = Colors.White, VerticalTextAlignment = TextAlignment.Center } } },
                    new BoxView { HeightRequest = 1, Color = Color.FromArgb("#444444") },
                    new Label { Text = "1. Separar e mixar faixas", FontSize = 21, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                    new Label
                    {
                        Text = "MP3 é convertido automaticamente. Também aceita WAV PCM. Áudios de até 2 horas; a separação exige espaço livre no aparelho.",
                        TextColor = Colors.LightGray
                    },
                    _separateButton,
                    _cancelButton,
                    _activityIndicator,
                    _separationProgress,
                    _statusLabel,
                    _resultsSection,
                    new BoxView { HeightRequest = 1, Color = Color.FromArgb("#444444") },
                    new Label { Text = "2. Gerar letra e acordes estimados", FontSize = 21, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                    new Label
                    {
                        Text = "Selecione um MP3 ou WAV para transcrever a letra e estimar os acordes.",
                        TextColor = Colors.LightGray
                    },
                    _analyzeButton,
                    _analysisResults,
                    new BoxView { HeightRequest = 1, Color = Color.FromArgb("#444444") },
                    new Label { Text = "3. Buscar letra/cifra", FontSize = 21, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                    _cifraSongEntry,
                    _cifraArtistEntry,
                    new Button { Text = "Abrir busca e opções oficiais", Command = new Command(OpenCifraClub) },
                    new BoxView { HeightRequest = 1, Color = Color.FromArgb("#444444") },
                    new Label { Text = "4. Cortar áudio e montar repertório", FontSize = 21, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                    new Label { Text = "Escolha trechos de MP3/WAV, ajuste início e fim e junte-os em um único arquivo.", TextColor = Colors.LightGray },
                    new Button { Text = "Abrir editor de áudio", Command = new Command(async () => await Navigation.PushAsync(new AudioEditorPage())) }
                }
            }
        };
    }

    private async void SeparateAudioAsync(object? sender, EventArgs e)
    {
        var selectedFile = await FilePicker.Default.PickAsync(new PickOptions
        {
            PickerTitle = "Selecione um arquivo MP3 ou WAV",
            FileTypes = AudioInputService.SupportedFileTypes
        });
        if (selectedFile is null)
        {
            return;
        }

        string? inputPath = null;
        _currentTrackName = Path.GetFileNameWithoutExtension(selectedFile.FileName);
        _separationCancellation = new CancellationTokenSource();
        SetBusy(true);
        _statusLabel.Text = Path.GetExtension(selectedFile.FileName).Equals(".mp3", StringComparison.OrdinalIgnoreCase)
            ? "Convertendo MP3 para WAV neste aparelho..."
            : "Copiando o áudio para processamento local...";
        _separationProgress.Progress = 0;
        _stemsLayout.Children.Clear();
        _removeSelections.Clear();
        _currentSeparation = null;
        _currentMixPath = null;
        _resultsSection.IsVisible = false;
        try
        {
            inputPath = await AudioInputService.CopyToWavAsync(selectedFile, _separationCancellation.Token);
            var progress = new Progress<double>(value => MainThread.BeginInvokeOnMainThread(() =>
            {
                _separationProgress.Progress = value;
                _statusLabel.Text = $"Separando faixas localmente: {Math.Round(value * 100)}%";
            }));
            var result = await _separationService.SeparateWavAsync(inputPath, progress, _separationCancellation.Token, _fastSeparationSwitch.IsToggled);
            ShowSeparatedStems(result);
            _statusLabel.Text = "Separação concluída neste aparelho.";
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Separação cancelada.";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or DllNotFoundException or BadImageFormatException or OnnxRuntimeException or Java.Lang.RuntimeException)
        {
            _statusLabel.Text = $"Não foi possível separar o áudio: {ex.Message}";
        }
        finally
        {
            if (inputPath is not null && File.Exists(inputPath))
            {
                File.Delete(inputPath);
            }
            _separationCancellation?.Dispose();
            _separationCancellation = null;
            SetBusy(false);
        }
    }

    private void ShowSeparatedStems(SeparationResult result)
    {
        _currentSeparation = result;
        _currentMixPath = null;
        _resultsSection.IsVisible = true;
        _previewMixButton.IsVisible = true;
        _exportMixButton.IsVisible = true;
        var shareAllButton = new Button { Text = "Exportar as seis faixas" };
        shareAllButton.Clicked += async (_, _) =>
        {
            await Share.Default.RequestAsync(new ShareMultipleFilesRequest
            {
                Title = "Faixas separadas",
                Files = result.Stems.Select(stem => new ShareFile(stem.FilePath)).ToList()
            });
        };
        _stemsLayout.Children.Add(shareAllButton);

        foreach (var stem in result.Stems)
        {
            var stemCard = new VerticalStackLayout { Spacing = 4, Padding = 10 };
            stemCard.Children.Add(new Label
            {
                Text = GetStemDisplayName(stem.Name),
                FontSize = 17,
                FontAttributes = FontAttributes.Bold,
                TextColor = Colors.White
            });

            var removeCheckBox = new CheckBox { VerticalOptions = LayoutOptions.Center };
            removeCheckBox.CheckedChanged += (_, _) =>
            {
                _currentMixPath = null;
                UpdateMixExportButton();
            };
            _removeSelections.Add(stem.Name, removeCheckBox);
            stemCard.Children.Add(new HorizontalStackLayout
            {
                Spacing = 6,
                Children =
                {
                    removeCheckBox,
                    new Label { Text = "Remover da mixagem", TextColor = Colors.LightGray, VerticalTextAlignment = TextAlignment.Center }
                }
            });

            var playButton = new Button { Text = "Ouvir" };
            playButton.Clicked += async (_, _) => await Launcher.Default.OpenAsync(new OpenFileRequest(GetStemDisplayName(stem.Name), new ReadOnlyFile(stem.FilePath)));
            var shareButton = new Button { Text = "Exportar faixa" };
            shareButton.Clicked += async (_, _) => await Share.Default.RequestAsync(new ShareFileRequest(GetStemDisplayName(stem.Name), new ShareFile(stem.FilePath)));
            var actions = new Grid
            {
                ColumnDefinitions = new ColumnDefinitionCollection
                {
                    new ColumnDefinition { Width = GridLength.Star },
                    new ColumnDefinition { Width = GridLength.Star }
                },
                ColumnSpacing = 8,
                Children = { playButton, shareButton }
            };
            Grid.SetColumn(shareButton, 1);
            stemCard.Children.Add(actions);
            _stemsLayout.Children.Add(new Border
            {
                Stroke = Color.FromArgb("#444444"),
                StrokeThickness = 1,
                Padding = 0,
                Content = stemCard
            });
        }
        UpdateMixExportButton();
    }

    private async void PreviewMixAsync(object? sender, EventArgs e)
    {
        if (_currentSeparation is null)
        {
            return;
        }

        var excludedStems = _removeSelections
            .Where(selection => selection.Value.IsChecked)
            .Select(selection => selection.Key)
            .ToHashSet(StringComparer.Ordinal);
        _previewMixButton.IsEnabled = false;
        _exportMixButton.IsEnabled = false;
        _stemsLayout.IsEnabled = false;
        _statusLabel.Text = "Criando a mixagem para ouvir...";
        try
        {
            _currentMixPath = await _mixService.MixAsync(_currentSeparation, excludedStems, CancellationToken.None);
            var playerOpened = await Launcher.Default.OpenAsync(new OpenFileRequest("Prévia da mixagem", new ReadOnlyFile(_currentMixPath)));
            if (!playerOpened)
            {
                throw new InvalidOperationException("Não foi encontrado um reprodutor de áudio compatível neste aparelho.");
            }
            _statusLabel.Text = "Prévia aberta no reprodutor. Se estiver satisfeito, exporte a mixagem para Downloads.";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or Java.Lang.RuntimeException)
        {
            _currentMixPath = null;
            _statusLabel.Text = $"Não foi possível criar ou ouvir a prévia: {ex.Message}";
        }
        finally
        {
            _stemsLayout.IsEnabled = true;
            UpdateMixExportButton();
        }
    }

    private async void ExportMixAsync(object? sender, EventArgs e)
    {
        if (_currentMixPath is null || !File.Exists(_currentMixPath))
        {
            _statusLabel.Text = "Gere e ouça a mixagem antes de exportá-la.";
            UpdateMixExportButton();
            return;
        }

        var outputFileName = $"{GetSafeFileName(_currentTrackName)}-editado.wav";
        _previewMixButton.IsEnabled = false;
        _exportMixButton.IsEnabled = false;
        _stemsLayout.IsEnabled = false;
        _statusLabel.Text = "Salvando a mixagem na pasta Downloads...";
        try
        {
            await SaveMixToDownloadsAsync(_currentMixPath, outputFileName);
            _statusLabel.Text = $"Mixagem salva em Downloads\\{outputFileName}";
            await DisplayAlertAsync("Exportação concluída", $"Arquivo salvo na pasta Downloads:\n{outputFileName}", "OK");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or Java.Lang.RuntimeException)
        {
            _statusLabel.Text = $"Não foi possível salvar a mixagem em Downloads: {ex.Message}";
            await DisplayAlertAsync("Falha na exportação", ex.Message, "OK");
        }
        finally
        {
            _stemsLayout.IsEnabled = true;
            UpdateMixExportButton();
        }
    }

    private static async Task SaveMixToDownloadsAsync(string mixPath, string outputFileName)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(29))
        {
            var permission = await Permissions.RequestAsync<Permissions.StorageWrite>();
            if (permission != PermissionStatus.Granted)
            {
                throw new UnauthorizedAccessException("É necessária permissão de armazenamento para salvar em Downloads.");
            }

            var downloadsDirectory = Android.OS.Environment.GetExternalStoragePublicDirectory(Android.OS.Environment.DirectoryDownloads)
                ?? throw new IOException("A pasta Downloads não está disponível.");
            Directory.CreateDirectory(downloadsDirectory.AbsolutePath);
            var legacyOutputPath = Path.Combine(downloadsDirectory.AbsolutePath, outputFileName);
            await using var legacyInput = File.OpenRead(mixPath);
            await using var legacyOutput = File.Create(legacyOutputPath);
            await legacyInput.CopyToAsync(legacyOutput);
            return;
        }

        var resolver = Android.App.Application.Context.ContentResolver
            ?? throw new InvalidOperationException("O armazenamento Android não está disponível.");
        var downloadsUri = MediaStore.Downloads.ExternalContentUri
            ?? throw new InvalidOperationException("A pasta Downloads do Android não está disponível.");
        var values = new ContentValues();
        values.Put(MediaStore.IMediaColumns.DisplayName, outputFileName);
        values.Put(MediaStore.IMediaColumns.MimeType, "audio/wav");
        values.Put(MediaStore.IMediaColumns.RelativePath, Android.OS.Environment.DirectoryDownloads);
        values.Put(MediaStore.IMediaColumns.IsPending, 1);

        var outputUri = resolver.Insert(downloadsUri, values)
            ?? throw new IOException("O Android não conseguiu criar o arquivo na pasta Downloads.");

        try
        {
            await using (var input = File.OpenRead(mixPath))
            using (var output = resolver.OpenOutputStream(outputUri)
                ?? throw new IOException("O Android não conseguiu abrir o arquivo de destino."))
            {
                await input.CopyToAsync(output);
            }

            var completedValues = new ContentValues();
            completedValues.Put(MediaStore.IMediaColumns.IsPending, 0);
            if (resolver.Update(outputUri, completedValues, null, null) == 0)
            {
                throw new IOException("O arquivo foi copiado, mas o Android não confirmou a gravação em Downloads.");
            }
        }
        catch
        {
            resolver.Delete(outputUri, null, null);
            throw;
        }
    }

    private static string GetSafeFileName(string name)
    {
        var safeName = new string(name
            .Where(character => !char.IsControl(character) && !"\\/:*?\"<>|".Contains(character))
            .ToArray())
            .Trim()
            .Trim('.');
        return string.IsNullOrWhiteSpace(safeName) ? "musica" : safeName;
    }

    private void UpdateMixExportButton()
    {
        var includedStemCount = _removeSelections.Values.Count(selection => !selection.IsChecked);
        _previewMixButton.IsEnabled = includedStemCount > 0;
        _previewMixButton.Text = includedStemCount > 0
            ? $"Ouvir mixagem ({includedStemCount} faixas)"
            : "Mantenha ao menos uma faixa";
        _exportMixButton.IsEnabled = includedStemCount > 0 && _currentMixPath is not null && File.Exists(_currentMixPath);
        _exportMixButton.Text = _exportMixButton.IsEnabled
            ? $"Exportar mixagem WAV para Downloads ({includedStemCount} faixas)"
            : "Ouça a mixagem antes de exportar";
    }

    private async void ShareChordSheetAsync(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_chordSheetEditor.Text))
        {
            await DisplayAlertAsync("Cifra vazia", "Analise um áudio e confira a cifra antes de salvar.", "OK");
            return;
        }
        var path = Path.Combine(FileSystem.CacheDirectory, $"cifra-editada-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(path, _chordSheetEditor.Text, System.Text.Encoding.UTF8);
        await Share.Default.RequestAsync(new ShareFileRequest("Cifra editada", new ShareFile(path)));
    }

    private async void OpenCifraClub()
    {
        var song = _cifraSongEntry.Text?.Trim();
        var artist = _cifraArtistEntry.Text?.Trim();
        if (string.IsNullOrWhiteSpace(song) || string.IsNullOrWhiteSpace(artist))
        {
            await DisplayAlertAsync("Informe a música", "Preencha o nome da música e do artista para buscar a cifra.", "OK");
            return;
        }
        var provider = Preferences.Default.Get("lyrics-provider", "cifraclub");
        await Navigation.PushAsync(new CifraClubPage(song, artist, provider));
    }

    private static string GetStemDisplayName(string name) => name switch
    {
        "drums" => "Bateria",
        "bass" => "Baixo",
        "other" => "Outros instrumentos",
        "vocals" => "Vocal",
        "guitar" => "Guitarra",
        "piano" => "Piano",
        _ => name
    };

    private void SetBusy(bool busy)
    {
        _separateButton.IsEnabled = !busy;
        _analyzeButton.IsEnabled = !busy;
        _cancelButton.IsVisible = busy;
        _activityIndicator.IsVisible = busy;
        _activityIndicator.IsRunning = busy;
        _separationProgress.IsVisible = busy;
    }

    private async void AnalyzeAudioAsync(object? sender, EventArgs e)
    {
        var selectedFile = await FilePicker.Default.PickAsync(new PickOptions
        {
            PickerTitle = "Selecione um arquivo MP3 ou WAV",
            FileTypes = AudioInputService.SupportedFileTypes
        });
        if (selectedFile is null)
        {
            return;
        }

        string? inputPath = null;
        _analyzeButton.IsEnabled = false;
        _separateButton.IsEnabled = false;
        _activityIndicator.IsVisible = true;
        _activityIndicator.IsRunning = true;
        _statusLabel.Text = Path.GetExtension(selectedFile.FileName).Equals(".mp3", StringComparison.OrdinalIgnoreCase)
            ? "Convertendo MP3 para WAV neste aparelho..."
            : "Copiando o arquivo para análise local...";
        _lyricsLabel.Text = string.Empty;
        _chordsLabel.Text = string.Empty;
        _analysisResults.IsVisible = false;
        try
        {
            inputPath = await AudioInputService.CopyToWavAsync(selectedFile, CancellationToken.None);
            var result = await Task.Run(() => _analysisService.AnalyzeWavAsync(inputPath, CancellationToken.None));
            _lyricsLabel.Text = string.IsNullOrWhiteSpace(result.Lyrics) ? "Não foi possível reconhecer palavras neste áudio." : result.Lyrics;
            _chordsLabel.Text = result.Chords.Count == 0
                ? "Nenhum acorde pôde ser estimado."
                : string.Join(Environment.NewLine, result.Chords.Select(chord => $"{chord.Time:mm\\:ss}  {chord.Chord}"));
            _chordSheetEditor.Text = result.ChordSheet;
            _analysisResults.IsVisible = true;
            _statusLabel.Text = "Análise concluída localmente.";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or DllNotFoundException or BadImageFormatException or Java.Lang.RuntimeException)
        {
            _statusLabel.Text = $"Não foi possível analisar o áudio: {ex.Message}";
        }
        finally
        {
            if (inputPath is not null && File.Exists(inputPath))
            {
                File.Delete(inputPath);
            }
            _activityIndicator.IsRunning = false;
            _activityIndicator.IsVisible = false;
            _analyzeButton.IsEnabled = true;
            _separateButton.IsEnabled = true;
        }
    }
}
