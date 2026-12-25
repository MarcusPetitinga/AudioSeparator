using System.Text;

namespace AudioSeparatorApp.Services;

public sealed record TranscriptSegment(TimeSpan Start, TimeSpan End, string Text);

public static class ChordSheetFormatter
{
    public static string Format(
        IReadOnlyList<TranscriptSegment> transcript,
        IReadOnlyList<ChordEstimate> chords)
    {
        if (transcript.Count == 0)
        {
            return string.Join(
                Environment.NewLine,
                chords.Select(chord =>
                    $"[{chord.Time:mm\\:ss}] {chord.Chord}"));
        }

        var result = new StringBuilder();

        foreach (var segment in transcript)
        {
            var lyricLine = segment.Text.Trim();

            if (lyricLine.Length == 0)
            {
                continue;
            }

            var segmentChords = chords
                .Where(chord =>
                    chord.Time >= segment.Start &&
                    chord.Time < segment.End)
                .ToArray();

            if (segmentChords.Length == 0)
            {
                var previousChord = chords.LastOrDefault(
                    chord => chord.Time <= segment.Start);

                if (previousChord is not null)
                {
                    segmentChords = [previousChord];
                }
            }

            AppendChordLine(
                result,
                lyricLine,
                segmentChords,
                segment.Start,
                segment.End);

            result.AppendLine(lyricLine);
            result.AppendLine();
        }

        return result.ToString().TrimEnd();
    }

    public static string FormatReferenceLyrics(
        string referenceLyrics,
        IReadOnlyList<ChordEstimate> chords,
        TimeSpan duration)
    {
        if (string.IsNullOrWhiteSpace(referenceLyrics))
        {
            return string.Empty;
        }

        var lines = referenceLyrics
            .Replace("\r\n", "\n")
            .Replace('\r', '\n')
            .Split('\n')
            .Select(line => line.Trim())
            .ToArray();

        var nonEmptyLineCount = lines.Count(
            line => !string.IsNullOrWhiteSpace(line));

        if (nonEmptyLineCount == 0)
        {
            return string.Empty;
        }

        if (duration <= TimeSpan.Zero)
        {
            duration = chords.Count > 0
                ? chords[^1].Time + TimeSpan.FromSeconds(2)
                : TimeSpan.FromSeconds(nonEmptyLineCount * 5);
        }

        var result = new StringBuilder();
        var currentLineIndex = 0;

        foreach (var lyricLine in lines)
        {
            if (string.IsNullOrWhiteSpace(lyricLine))
            {
                result.AppendLine();
                continue;
            }

            var lineStart = TimeSpan.FromTicks(
                duration.Ticks * currentLineIndex / nonEmptyLineCount);

            var lineEnd = TimeSpan.FromTicks(
                duration.Ticks * (currentLineIndex + 1) / nonEmptyLineCount);

            var lineChords = chords
                .Where(chord =>
                    chord.Time >= lineStart &&
                    chord.Time < lineEnd)
                .ToArray();

            if (lineChords.Length == 0)
            {
                var previousChord = chords.LastOrDefault(
                    chord => chord.Time <= lineStart);

                if (previousChord is not null)
                {
                    lineChords = [previousChord];
                }
            }

            AppendChordLine(
                result,
                lyricLine,
                lineChords,
                lineStart,
                lineEnd);

            result.AppendLine(lyricLine);
            result.AppendLine();

            currentLineIndex++;
        }

        return result.ToString().TrimEnd();
    }

    private static void AppendChordLine(
        StringBuilder result,
        string lyricLine,
        IReadOnlyList<ChordEstimate> chords,
        TimeSpan segmentStart,
        TimeSpan segmentEnd)
    {
        if (chords.Count == 0 || lyricLine.Length == 0)
        {
            return;
        }

        var chordLine = new StringBuilder();

        foreach (var chord in chords)
        {
            var duration = Math.Max(
                0.001,
                (segmentEnd - segmentStart).TotalSeconds);

            var elapsed = (chord.Time - segmentStart).TotalSeconds;

            var target = Math.Clamp(
                (int)Math.Round(elapsed / duration * lyricLine.Length),
                0,
                lyricLine.Length - 1);

            while (target > 0 &&
                   !char.IsWhiteSpace(lyricLine[target - 1]))
            {
                target--;
            }

            while (target < lyricLine.Length &&
                   char.IsWhiteSpace(lyricLine[target]))
            {
                target++;
            }

            target = Math.Max(
                target,
                chordLine.Length);

            chordLine.Append(
                ' ',
                target - chordLine.Length);

            chordLine.Append(chord.Chord);
        }

        result.AppendLine(chordLine.ToString());
    }
}