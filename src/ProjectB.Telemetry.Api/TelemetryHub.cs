using Microsoft.AspNetCore.SignalR;

namespace ProjectB.Telemetry.Api;

public sealed class TelemetryHub(IConfiguration configuration) : Hub
{
    public const string SnapshotEvent = "snapshot";
    public const string EventsEvent = "events";
    public const string DetectionsEvent = "detections";
    public const string DetectionReviewEvent = "detection_review";

    public static string GroupName(string serverId) => $"server:{serverId}";

    public override async Task OnConnectedAsync()
    {
        var expectedServerId = configuration["PROJECTB_SERVER_ID"];
        var suppliedServerId = Context.GetHttpContext()?
            .Request.Headers["X-ProjectB-ServerId"].ToString();

        if (string.IsNullOrWhiteSpace(expectedServerId) ||
            !string.Equals(suppliedServerId, expectedServerId, StringComparison.Ordinal))
        {
            Context.Abort();
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(expectedServerId));
        await base.OnConnectedAsync();
    }
}
