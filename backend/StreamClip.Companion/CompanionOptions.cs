namespace StreamClip.Companion;

public sealed class CompanionOptions
{
    public string ApiBaseUrl { get; set; } = "http://localhost:5244";
    public string CompanionKey { get; set; } = "demo-obs-key-001";
    public string ObsWebSocketUrl { get; set; } = "ws://localhost:4455";
    public string ObsPassword { get; set; } = string.Empty;
    public bool SimulateWhenObsOffline { get; set; }
    public string SampleVideoPath { get; set; } = string.Empty;
    public int ReplaySaveTimeoutSeconds { get; set; } = 20;
    public int DefaultDelaySeconds { get; set; } = 10;
    public int DefaultPreBufferSeconds { get; set; } = 90;
    public int DefaultPostBufferSeconds { get; set; } = 15;
    public bool PreferRecordingSlice { get; set; }
}
