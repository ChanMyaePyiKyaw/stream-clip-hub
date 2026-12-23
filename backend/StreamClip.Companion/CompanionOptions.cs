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
}
