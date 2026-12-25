namespace AudioSeparatorApp.Models;

public sealed class AudioAppSettings
{
    public string LyricsProvider { get; set; } = "cifraclub";
    public bool FastSeparation { get; set; } = true;
}
