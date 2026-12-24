using System.Text;

namespace AudioSeparatorApp.Services;

public sealed record TranscriptSegment(TimeSpan Start, TimeSpan End, string Text);

public static class ChordSheetFormatter
{
    public static string Format(IReadOnlyList<TranscriptSegment> transcript, IReadOnlyList<ChordEstimate> chords)
    {
        if (transcript.Count == 0)
        {
            return string.Join(Environment.NewLine, chords.Select(chord => $"[{chord.Time:mm\\:ss}] {chord.Chord}"));
        }

        var result = new StringBuilder();
        foreach (var segment in transcript)
        {
            var lyricLine = segment.Text.Trim();
            if (lyricLine.Length == 0)
            {
                continue;
            }

            var segmentChords = chords.Where(chord => chord.Time >= segment.Start && chord.Time < segment.End).ToArray();
            if (segmentChords.Length == 0)
            {
                var previousChord = chords.LastOrDefault(chord => chord.Time <= segment.Start);
                if (previousChord is not null)
                {
                    segmentChords = [previousChord];
                }
            }

            if (segmentChords.Length > 0)
            {
                var chordLine = new StringBuilder();
                foreach (var chord in segmentChords)
                {
                    var duration = Math.Max(0.001, (segment.End - segment.Start).TotalSeconds);
                    var target = Math.Clamp((int)Math.Round((chord.Time - segment.Start).TotalSeconds / duration * lyricLine.Length), 0, lyricLine.Length - 1);
                    while (target > 0 && !char.IsWhiteSpace(lyricLine[target - 1]))
                    {
                        target--;
                    }
                    while (target < lyricLine.Length && char.IsWhiteSpace(lyricLine[target]))
                    {
                        target++;
                    }
                    target = Math.Max(target, chordLine.Length);
                    chordLine.Append(' ', target - chordLine.Length);
                    chordLine.Append(chord.Chord);
                }
                result.AppendLine(chordLine.ToString());
            }
            result.AppendLine(lyricLine);
            result.AppendLine();
        }
        return result.ToString().TrimEnd();
    }
}
