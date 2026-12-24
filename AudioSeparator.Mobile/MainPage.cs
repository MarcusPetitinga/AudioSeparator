using AudioSeparator.Mobile.Models;
using AudioSeparator.Mobile.Services;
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
    private readonly Button _exportMixButton;
    private readonly ActivityIndicator _activityIndicator;
    private readonly ProgressBar _separationProgress;
    private readonly Label _statusLabel;
    private readonly Label _lyricsLabel;
    private readonly Label _chordsLabel;
    private readonly VerticalStackLayout _stemsLayout;
    private readonly VerticalStackLayout _resultsSection;
    private readonly VerticalStackLayout _analysisResults;
    private readonly Dictionary<string, CheckBox> _removeSelections = new(StringComparer.Ordinal);
    private SeparationResult? _currentSeparation;
    private CancellationTokenSource? _separationCancellation;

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
        _exportMixButton = new Button
        {
            Text = "Exportar mixagem WAV",
            BackgroundColor = Color.FromArgb("#00c4cc"),
            TextColor = Colors.Black,
            IsVisible = false
        };
        _exportMixButton.Clicked += ExportMixAsync;
        _cancelButton = new Button { Text = "Cancelar separação", IsVisible = false };
        _cancelButton.Clicked += (_, _) => _separationCancellation?.Cancel();
        _activityIndicator = new ActivityIndicator { IsVisible = false, Color = Color.FromArgb("#00c4cc") };
        _separationProgress = new ProgressBar { IsVisible = false, Progress = 0, ProgressColor = Color.FromArgb("#00c4cc") };
        _statusLabel = new Label { TextColor = Colors.White };
        _lyricsLabel = new Label { TextColor = Colors.White, LineBreakMode = LineBreakMode.WordWrap };
        _chordsLabel = new Label { TextColor = Colors.White, LineBreakMode = LineBreakMode.WordWrap };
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
            Text = "Marque Remover nas faixas que não quer ouvir. A mixagem será exportada em WAV.",
            TextColor = Colors.LightGray
        });
        _resultsSection.Children.Add(_exportMixButton);
        _resultsSection.Children.Add(_stemsLayout);

        _analysisResults = new VerticalStackLayout { Spacing = 8, IsVisible = false };
        _analysisResults.Children.Add(new Label { Text = "Letra reconhecida", FontSize = 20, TextColor = Color.FromArgb("#00c4cc") });
        _analysisResults.Children.Add(_lyricsLabel);
        _analysisResults.Children.Add(new Label { Text = "Acordes estimados (aprox. a cada 2 segundos)", FontSize = 20, TextColor = Color.FromArgb("#00c4cc") });
        _analysisResults.Children.Add(_chordsLabel);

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
                    new BoxView { HeightRequest = 1, Color = Color.FromArgb("#444444") },
                    new Label { Text = "1. Separar e mixar faixas", FontSize = 21, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                    new Label
                    {
                        Text = "MP3 é convertido automaticamente. Também aceita WAV PCM. Áudios de até 10 minutos.",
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
                    _analysisResults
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
        _separationCancellation = new CancellationTokenSource();
        SetBusy(true);
        _statusLabel.Text = Path.GetExtension(selectedFile.FileName).Equals(".mp3", StringComparison.OrdinalIgnoreCase)
            ? "Convertendo MP3 para WAV neste aparelho..."
            : "Copiando o áudio para processamento local...";
        _separationProgress.Progress = 0;
        _stemsLayout.Children.Clear();
        _removeSelections.Clear();
        _currentSeparation = null;
        _resultsSection.IsVisible = false;
        try
        {
            inputPath = await AudioInputService.CopyToWavAsync(selectedFile, _separationCancellation.Token);
            var progress = new Progress<double>(value => MainThread.BeginInvokeOnMainThread(() =>
            {
                _separationProgress.Progress = value;
                _statusLabel.Text = $"Separando faixas localmente: {Math.Round(value * 100)}%";
            }));
            var result = await _separationService.SeparateWavAsync(inputPath, progress, _separationCancellation.Token);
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
        _resultsSection.IsVisible = true;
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
            removeCheckBox.CheckedChanged += (_, _) => UpdateMixExportButton();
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

    private async void ExportMixAsync(object? sender, EventArgs e)
    {
        if (_currentSeparation is null)
        {
            return;
        }

        var excludedStems = _removeSelections
            .Where(selection => selection.Value.IsChecked)
            .Select(selection => selection.Key)
            .ToHashSet(StringComparer.Ordinal);
        _exportMixButton.IsEnabled = false;
        _statusLabel.Text = "Criando a mixagem WAV...";
        try
        {
            var mixPath = await _mixService.MixAsync(_currentSeparation, excludedStems, CancellationToken.None);
            await Share.Default.RequestAsync(new ShareFileRequest("Mixagem personalizada (um arquivo WAV)", new ShareFile(mixPath)));
            _statusLabel.Text = "Mixagem criada em um único WAV. Escolha onde salvar ou compartilhar o arquivo.";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException)
        {
            _statusLabel.Text = $"Não foi possível exportar a mixagem: {ex.Message}";
        }
        finally
        {
            UpdateMixExportButton();
        }
    }

    private void UpdateMixExportButton()
    {
        var includedStemCount = _removeSelections.Values.Count(selection => !selection.IsChecked);
        _exportMixButton.IsEnabled = includedStemCount > 0;
        _exportMixButton.Text = includedStemCount > 0
            ? $"Salvar mixagem WAV ({includedStemCount} faixas, 1 arquivo)"
            : "Mantenha ao menos uma faixa";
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
                : string.Join(Environment.NewLine, result.Chords.Select((chord, index) => $"{TimeSpan.FromSeconds(index * 2):mm\\:ss}  {chord}"));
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
