using System.Text.Json;
using AudioSeparatorApp.Models;

namespace AudioSeparatorApp.Services;

public sealed class AudioSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _settingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AudioSeparatorApp",
        "settings.json");
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<AudioAppSettings> GetAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!File.Exists(_settingsPath))
            {
                return new AudioAppSettings();
            }

            await using var stream = File.OpenRead(_settingsPath);
            var settings = await JsonSerializer.DeserializeAsync<AudioAppSettings>(stream, JsonOptions, cancellationToken);
            return Normalize(settings ?? new AudioAppSettings());
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException("As configurações do aplicativo estão inválidas. Abra Configurações e salve novamente.", ex);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(AudioAppSettings settings, CancellationToken cancellationToken = default)
    {
        var normalized = Normalize(settings);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
            await using var stream = new FileStream(_settingsPath, FileMode.Create, FileAccess.Write, FileShare.None);
            await JsonSerializer.SerializeAsync(stream, normalized, JsonOptions, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    private static AudioAppSettings Normalize(AudioAppSettings settings)
    {
        var provider = settings.LyricsProvider?.Trim().ToLowerInvariant();
        if (provider is not ("cifraclub" or "vagalume"))
        {
            throw new InvalidOperationException("Escolha Cifra Club ou Vagalume como provedor de cifras.");
        }

        return new AudioAppSettings
        {
            LyricsProvider = provider,
            FastSeparation = settings.FastSeparation
        };
    }
}
