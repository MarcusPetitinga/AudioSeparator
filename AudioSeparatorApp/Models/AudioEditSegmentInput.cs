using Microsoft.AspNetCore.Http;

namespace AudioSeparatorApp.Models;

public sealed class AudioEditSegmentInput
{
    public IFormFile? File { get; set; }
    public string ExistingFileName { get; set; } = string.Empty;
    public string StartTime { get; set; } = "00:00:00";
    public string EndTime { get; set; } = "00:05:00";
}
