
using Microsoft.AspNetCore.Http;

namespace AudioSeparatorApp.Models;

public sealed class AudioEditSegmentInput
{
    public IFormFile? File { get; set; }

    public string ExistingFileName { get; set; } = string.Empty;

    public string SegmentName { get; set; } = string.Empty;

    public string StartTime { get; set; } = "00:00:00";

    public string EndTime { get; set; } = "00:05:00";

    public string TimelineStartTime { get; set; } = "00:00:00";

    public int TrackNumber { get; set; } = 1;

    public int VolumePercent { get; set; } = 100;

    public bool IsSilenced { get; set; }
}
