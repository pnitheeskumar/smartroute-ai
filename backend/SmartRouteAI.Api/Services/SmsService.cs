using Microsoft.AspNetCore.SignalR;
using SmartRouteAI.Api.Data;
using SmartRouteAI.Api.Hubs;
using SmartRouteAI.Api.Models;

namespace SmartRouteAI.Api.Services;

public interface ISmsService
{
    Task SendSmsAsync(int userId, int? shipmentId, string eventType, string message);
}

public class SmsService : ISmsService
{
    private readonly AppDbContext _db;
    private readonly IHubContext<TrackingHub> _hubContext;

    public SmsService(AppDbContext db, IHubContext<TrackingHub> hubContext)
    {
        _db = db;
        _hubContext = hubContext;
    }

    public async Task SendSmsAsync(int userId, int? shipmentId, string eventType, string message)
    {
        var smsLog = new NotificationLog
        {
            UserId = userId,
            ShipmentId = shipmentId,
            Channel = "SMS",
            EventType = eventType,
            Message = message,
            SentAt = DateTime.UtcNow,
            IsRead = false
        };

        var inAppLog = new NotificationLog
        {
            UserId = userId,
            ShipmentId = shipmentId,
            Channel = "InApp",
            EventType = eventType,
            Message = message,
            SentAt = DateTime.UtcNow,
            IsRead = false
        };

        _db.NotificationLogs.AddRange(smsLog, inAppLog);
        await _db.SaveChangesAsync();

        await _hubContext.Clients.Group($"user:{userId}").SendAsync("ReceiveNotification", inAppLog.ToDto());
        await _hubContext.Clients.Group("role:Admin").SendAsync("ReceiveNotification", inAppLog.ToDto());
    }
}
