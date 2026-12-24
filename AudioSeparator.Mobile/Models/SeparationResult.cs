namespace AudioSeparator.Mobile.Models;

public sealed record SeparatedStem(string Name, string FilePath);

public sealed record SeparationResult(IReadOnlyList<SeparatedStem> Stems, int SampleRate, int SampleCount);
