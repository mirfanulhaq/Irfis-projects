using System.Text.Json;
using System.Text.Json.Serialization;
using ShortGuard.Core.Detection;
using ShortGuard.Core.Policy;

namespace ShortGuard.Core.Ipc;

/// <summary>Operations the monitor can ask the service for.</summary>
public static class Ops
{
    public const string Ping = "ping";
    /// <summary>May the user watch this platform right now?</summary>
    public const string Status = "status";
    /// <summary>The user watched this platform for Ms milliseconds.</summary>
    public const string Report = "report";
    /// <summary>The monitor sent the browser back to the home page.</summary>
    public const string Redirected = "redirected";
    /// <summary>Is this user monitored, and how much time is left on each platform?</summary>
    public const string Summary = "summary";
}

/// <summary>A message from the monitor to the service. One JSON object per line.</summary>
public sealed record MonitorRequest(string Op, Platform Platform = Platform.None, long Ms = 0, string? Browser = null);

public sealed record PlatformStatus(Platform Platform, AccessState State, long? RemainingMs);

/// <summary>The service's answer. One JSON object per line.</summary>
public sealed record MonitorResponse(
    bool Ok,
    string? Error = null,
    bool Monitored = false,
    AccessState State = AccessState.Unlimited,
    long? RemainingMs = null,
    int? Warning = null,
    IReadOnlyList<PlatformStatus>? Platforms = null,
    bool? ShowTray = null)
{
    [JsonIgnore]
    public bool IsBlocked => State == AccessState.Blocked;
}

public static class PipeProtocol
{
    /// <summary>Name of the pipe the service listens on.</summary>
    public const string PipeName = "ShortGuard.v1";

    /// <summary>Longest message accepted, to stop a misbehaving client using up memory.</summary>
    public const int MaxMessageLength = 4096;

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}
