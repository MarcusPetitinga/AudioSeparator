namespace AudioSeparator.Mobile.Models;

public sealed record AudioAnalysisResult(string Lyrics, IReadOnlyList<ChordEstimate> Chords, string ChordSheet);
