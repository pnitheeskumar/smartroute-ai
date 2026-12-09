using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using SmartRouteAI.Api.Models;
using SmartRouteAI.Api.Services;

namespace SmartRouteAI.Api.Hubs;

public class TrackingHub : Hub
{
    private readonly ISimulationCoordinator _simulation;

    public TrackingHub(ISimulationCoordinator simulation)
    {
        _simulation = simulation;
    }

    public override async Task OnConnectedAsync()
    {
        var userId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        var role = Context.User?.FindFirstValue(ClaimTypes.Role);

        if (!string.IsNullOrWhiteSpace(userId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"user:{userId}");
        }

        if (!string.IsNullOrWhiteSpace(role))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"role:{role}");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, "default_view");
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        _simulation.RemoveConnectionViewport(Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }

    public async Task SubscribeViewport(
        double west,
        double south,
        double east,
        double north,
        double zoom,
        string? modeFilter = "All",
        int? selectedId = null)
    {
        var sub = new ViewportSubscription(
            west, south, east, north, zoom,
            string.IsNullOrWhiteSpace(modeFilter) ? "All" : modeFilter,
            selectedId);

        _simulation.SetConnectionViewport(Context.ConnectionId, sub);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, "default_view");
        await Clients.Caller.SendAsync("ReceiveCompactFrame", _simulation.GetCompactTelemetryPayload());
    }
}
