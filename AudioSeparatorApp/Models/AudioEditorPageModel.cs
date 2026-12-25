
using System.Linq;

namespace AudioSeparatorApp.Models;

public sealed class AudioEditorPageModel
{
    public List<AudioEditSegmentInput> Segments { get; set; } = [];

    public List<string> TrackNames { get; set; } =
        Enumerable.Range(1, 20)
            .Select(number => $"Faixa {number}")
            .ToList();
}