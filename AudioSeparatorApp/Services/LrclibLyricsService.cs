using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace AudioSeparatorApp.Services;

public sealed record LyricsWordDifference(
    string RecognizedWord,
    string ReferenceWord);

public sealed record LyricsComparisonResult(
    bool HasMatch,
    string StatusMessage,
    string? TrackName,
    string? ArtistName,
    double? ReferenceDuration,
    double? SimilarityPercent,
    IReadOnlyList<LyricsWordDifference> Differences,
    string? ReferenceLyrics = null);

public sealed class LrclibLyricsService
{
    private readonly HttpClient _httpClient;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public LrclibLyricsService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<LyricsComparisonResult> CompareAsync(
        string? whisperLyrics,
        string? trackName,
        string? artistName,
        TimeSpan duration,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(trackName) ||
            string.IsNullOrWhiteSpace(artistName))
        {
            return NoMatch(
                "Informe o nome da música e do artista para comparar a transcrição.");
        }

        if (string.IsNullOrWhiteSpace(whisperLyrics))
        {
            return NoMatch(
                "O Whisper não identificou palavras suficientes para realizar a comparação.");
        }

        try
        {
            var reference = await FindReferenceAsync(
                trackName,
                artistName,
                duration,
                cancellationToken);

            if (reference is null)
            {
                return NoMatch(
                    "Não foi encontrada uma letra de referência compatível no LRCLIB.");
            }

            if (reference.Instrumental)
            {
                return NoMatch(
                    "A referência encontrada está identificada como instrumental.");
            }

            var referenceLyrics = !string.IsNullOrWhiteSpace(
                reference.PlainLyrics)
                ? NormalizeLyricsLines(reference.PlainLyrics)
                : ExtractSynchronizedLyrics(reference.SyncedLyrics);

            if (string.IsNullOrWhiteSpace(referenceLyrics))
            {
                return NoMatch(
                    "A música foi encontrada, mas não há letra disponível para comparação.");
            }

            var recognizedWords = GetWords(whisperLyrics);
            var referenceWords = GetWords(referenceLyrics);

            if (recognizedWords.Count == 0 ||
                referenceWords.Count == 0)
            {
                return NoMatch(
                    "Não foi possível extrair palavras suficientes para a comparação.");
            }

            var similarity = CalculateSimilarity(
                recognizedWords,
                referenceWords);

            var differences = FindDifferences(
                recognizedWords,
                referenceWords,
                maximumDifferences: 10,
                maximumReferenceWords: 20);

            return new LyricsComparisonResult(
                true,
                "Comparação concluída. As diferenças são sugestões e precisam ser revisadas.",
                reference.TrackName,
                reference.ArtistName,
                reference.Duration,
                Math.Round(similarity, 1),
                differences,
                referenceLyrics);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (
            ex is HttpRequestException or
            JsonException or
            TaskCanceledException or
            InvalidOperationException)
        {
            return NoMatch(
                "O serviço de consulta de letras está temporariamente indisponível. A transcrição local foi preservada.");
        }
    }

    private async Task<LrclibTrack?> FindReferenceAsync(
        string trackName,
        string artistName,
        TimeSpan duration,
        CancellationToken cancellationToken)
    {
        var seconds = Math.Max(
            0,
            (int)Math.Round(duration.TotalSeconds));

        if (seconds > 0)
        {
            var exactUrl =
                "api/get" +
                $"?track_name={Uri.EscapeDataString(trackName)}" +
                $"&artist_name={Uri.EscapeDataString(artistName)}" +
                $"&duration={seconds}";

            var exact = await GetTrackAsync(
                exactUrl,
                cancellationToken);

            if (IsCompatible(
                exact,
                trackName,
                artistName,
                duration,
                maximumDurationDifference: 2))
            {
                return exact;
            }
        }

        var searchUrl =
            "api/search" +
            $"?track_name={Uri.EscapeDataString(trackName)}" +
            $"&artist_name={Uri.EscapeDataString(artistName)}";

        var results = await GetSearchResultsAsync(
            searchUrl,
            cancellationToken);

        return results
            .Where(track => IsCompatible(
                track,
                trackName,
                artistName,
                duration,
                maximumDurationDifference: 10))
            .OrderBy(track => Math.Abs(
                (track.Duration ?? 0) - duration.TotalSeconds))
            .FirstOrDefault();
    }

    private async Task<LrclibTrack?> GetTrackAsync(
        string url,
        CancellationToken cancellationToken)
    {
        using var response = await _httpClient.GetAsync(
            url,
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound ||
            !response.IsSuccessStatusCode)
        {
            return null;
        }

        var contentType = response.Content.Headers.ContentType?.MediaType;

        if (contentType is null ||
            !contentType.Contains(
                "json",
                StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        await using var stream = await response.Content.ReadAsStreamAsync(
            cancellationToken);

        return await JsonSerializer.DeserializeAsync<LrclibTrack>(
            stream,
            JsonOptions,
            cancellationToken);
    }

    private async Task<List<LrclibTrack>> GetSearchResultsAsync(
        string url,
        CancellationToken cancellationToken)
    {
        using var response = await _httpClient.GetAsync(
            url,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            return [];
        }

        var contentType = response.Content.Headers.ContentType?.MediaType;

        if (contentType is null ||
            !contentType.Contains(
                "json",
                StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        await using var stream = await response.Content.ReadAsStreamAsync(
            cancellationToken);

        return await JsonSerializer.DeserializeAsync<List<LrclibTrack>>(
            stream,
            JsonOptions,
            cancellationToken) ?? [];
    }

    private static bool IsCompatible(
        LrclibTrack? track,
        string requestedTrack,
        string requestedArtist,
        TimeSpan requestedDuration,
        double maximumDurationDifference)
    {
        if (track is null ||
            string.IsNullOrWhiteSpace(track.TrackName) ||
            string.IsNullOrWhiteSpace(track.ArtistName))
        {
            return false;
        }

        if (!string.Equals(
            Normalize(track.TrackName),
            Normalize(requestedTrack),
            StringComparison.Ordinal))
        {
            return false;
        }

        if (!string.Equals(
            Normalize(track.ArtistName),
            Normalize(requestedArtist),
            StringComparison.Ordinal))
        {
            return false;
        }

        if (requestedDuration <= TimeSpan.Zero)
        {
            return true;
        }

        if (track.Duration is null)
        {
            return false;
        }

        return Math.Abs(
            track.Duration.Value - requestedDuration.TotalSeconds)
            <= maximumDurationDifference;
    }

    private static string Normalize(string value)
    {
        var normalized = value
            .Trim()
            .ToLowerInvariant()
            .Normalize(NormalizationForm.FormD);

        var builder = new StringBuilder();

        foreach (var character in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) !=
                UnicodeCategory.NonSpacingMark)
            {
                builder.Append(character);
            }
        }

        return Regex.Replace(
            builder.ToString(),
            @"[^a-z0-9]",
            "");
    }

    private static List<string> GetWords(string lyrics)
    {
        return Regex.Matches(
                lyrics.ToLowerInvariant(),
                @"[\p{L}\p{N}]+")
            .Select(match => match.Value)
            .ToList();
    }

    private static double CalculateSimilarity(
        IReadOnlyList<string> recognized,
        IReadOnlyList<string> reference)
    {
        var distance = LevenshteinDistance(
            recognized,
            reference);

        var maximumLength = Math.Max(
            recognized.Count,
            reference.Count);

        if (maximumLength == 0)
        {
            return 100;
        }

        return Math.Max(
            0,
            100.0 * (1.0 - (double)distance / maximumLength));
    }

    private static int LevenshteinDistance(
        IReadOnlyList<string> first,
        IReadOnlyList<string> second)
    {
        var previous = new int[second.Count + 1];
        var current = new int[second.Count + 1];

        for (var j = 0; j <= second.Count; j++)
        {
            previous[j] = j;
        }

        for (var i = 1; i <= first.Count; i++)
        {
            current[0] = i;

            for (var j = 1; j <= second.Count; j++)
            {
                var cost = first[i - 1] == second[j - 1]
                    ? 0
                    : 1;

                current[j] = Math.Min(
                    Math.Min(
                        current[j - 1] + 1,
                        previous[j] + 1),
                    previous[j - 1] + cost);
            }

            (previous, current) = (current, previous);
        }

        return previous[second.Count];
    }

    private static IReadOnlyList<LyricsWordDifference> FindDifferences(
        IReadOnlyList<string> recognized,
        IReadOnlyList<string> reference,
        int maximumDifferences,
        int maximumReferenceWords)
    {
        var n = recognized.Count;
        var m = reference.Count;

        const int maximumWordsForAlignment = 2500;

        if (n > maximumWordsForAlignment ||
            m > maximumWordsForAlignment)
        {
            recognized = recognized
                .Take(maximumWordsForAlignment)
                .ToList();

            reference = reference
                .Take(maximumWordsForAlignment)
                .ToList();

            n = recognized.Count;
            m = reference.Count;
        }

        var lcs = new int[n + 1, m + 1];

        for (var i = n - 1; i >= 0; i--)
        {
            for (var j = m - 1; j >= 0; j--)
            {
                lcs[i, j] = recognized[i] == reference[j]
                    ? 1 + lcs[i + 1, j + 1]
                    : Math.Max(
                        lcs[i + 1, j],
                        lcs[i, j + 1]);
            }
        }

        var differences = new List<LyricsWordDifference>();
        var referenceWordsUsed = 0;

        var x = 0;
        var y = 0;

        while (x < n &&
               y < m &&
               differences.Count < maximumDifferences &&
               referenceWordsUsed < maximumReferenceWords)
        {
            if (recognized[x] == reference[y])
            {
                x++;
                y++;
                continue;
            }

            if (lcs[x + 1, y] >= lcs[x, y + 1])
            {
                differences.Add(new LyricsWordDifference(
                    recognized[x],
                    "—"));

                x++;
            }
            else
            {
                differences.Add(new LyricsWordDifference(
                    "—",
                    reference[y]));

                referenceWordsUsed++;
                y++;
            }
        }

        while (x < n &&
               differences.Count < maximumDifferences &&
               referenceWordsUsed < maximumReferenceWords)
        {
            differences.Add(new LyricsWordDifference(
                recognized[x],
                "—"));

            x++;
        }

        while (y < m &&
               differences.Count < maximumDifferences &&
               referenceWordsUsed < maximumReferenceWords)
        {
            differences.Add(new LyricsWordDifference(
                "—",
                reference[y]));

            referenceWordsUsed++;
            y++;
        }

        return differences;
    }

    private static string NormalizeLyricsLines(string lyrics)
    {
        return string.Join(
            Environment.NewLine,
            lyrics
                .Replace("\r\n", "\n")
                .Replace('\r', '\n')
                .Split('\n')
                .Select(line => line.Trim())
                .Where(line => line.Length > 0));
    }

    private static string ExtractSynchronizedLyrics(string? lyrics)
    {
        if (string.IsNullOrWhiteSpace(lyrics))
        {
            return string.Empty;
        }

        var withoutTimestamps = Regex.Replace(
            lyrics,
            @"\[[^\]]*\]",
            "");

        return NormalizeLyricsLines(withoutTimestamps);
    }

    private static LyricsComparisonResult NoMatch(string message)
    {
        return new LyricsComparisonResult(
            false,
            message,
            null,
            null,
            null,
            null,
            [],
            null);
    }

    private sealed class LrclibTrack
    {
        [JsonPropertyName("id")]
        public int Id { get; set; }

        [JsonPropertyName("trackName")]
        public string? TrackName { get; set; }

        [JsonPropertyName("artistName")]
        public string? ArtistName { get; set; }

        [JsonPropertyName("albumName")]
        public string? AlbumName { get; set; }

        [JsonPropertyName("duration")]
        public double? Duration { get; set; }

        [JsonPropertyName("instrumental")]
        public bool Instrumental { get; set; }

        [JsonPropertyName("plainLyrics")]
        public string? PlainLyrics { get; set; }

        [JsonPropertyName("syncedLyrics")]
        public string? SyncedLyrics { get; set; }
    }
}