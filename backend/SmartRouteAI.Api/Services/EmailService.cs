using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.AspNetCore.SignalR;
using MimeKit;
using SmartRouteAI.Api.Data;
using SmartRouteAI.Api.Hubs;
using SmartRouteAI.Api.Models;

namespace SmartRouteAI.Api.Services;

public interface IEmailService
{
    Task SendNotificationEmailAsync(int userId, string toEmail, int? shipmentId, string eventType, string subject, string htmlBody);
    Task SendDelayPredictionEmailAsync(
        int userId,
        string toEmail,
        int? shipmentId,
        string trackingId,
        string carrierCallsign,
        string headline,
        DelayPredictionDto prediction);
}

public class EmailService : IEmailService
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _config;
    private readonly IHubContext<TrackingHub> _hubContext;
    private readonly ILogger<EmailService> _logger;

    public EmailService(
        AppDbContext db,
        IConfiguration config,
        IHubContext<TrackingHub> hubContext,
        ILogger<EmailService> logger)
    {
        _db = db;
        _config = config;
        _hubContext = hubContext;
        _logger = logger;
    }

    public async Task SendNotificationEmailAsync(
        int userId,
        string toEmail,
        int? shipmentId,
        string eventType,
        string subject,
        string htmlBody)
    {
        var log = new NotificationLog
        {
            UserId = userId,
            ShipmentId = shipmentId,
            Channel = "Email",
            EventType = eventType,
            Message = $"{subject}: {StripTags(htmlBody)}",
            SentAt = DateTime.UtcNow,
            IsRead = false
        };

        _db.NotificationLogs.Add(log);
        await _db.SaveChangesAsync();

        var smtpUser = Environment.GetEnvironmentVariable("GMAIL_SMTP_USER") ?? _config["Smtp:User"];
        var smtpPass = Environment.GetEnvironmentVariable("GMAIL_SMTP_APP_PASSWORD") ?? _config["Smtp:AppPassword"];
        var smtpHost = Environment.GetEnvironmentVariable("GMAIL_SMTP_HOST") ?? _config["Smtp:Host"] ?? "smtp.gmail.com";
        var smtpPort = int.TryParse(Environment.GetEnvironmentVariable("GMAIL_SMTP_PORT"), out var envPort)
            ? envPort
            : _config.GetValue("Smtp:Port", 587);

        if (!string.IsNullOrWhiteSpace(smtpUser) && !string.IsNullOrWhiteSpace(smtpPass))
        {
            try
            {
                var message = new MimeMessage();
                message.From.Add(new MailboxAddress(_config["Smtp:FromName"] ?? "SmartRoute AI", smtpUser));
                message.To.Add(MailboxAddress.Parse(toEmail));
                message.Subject = subject;
                message.Body = new BodyBuilder { HtmlBody = htmlBody }.ToMessageBody();

                using var client = new SmtpClient();
                await client.ConnectAsync(smtpHost, smtpPort, SecureSocketOptions.StartTls);
                await client.AuthenticateAsync(smtpUser, smtpPass);
                await client.SendAsync(message);
                await client.DisconnectAsync(true);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "SMTP delivery failed for {Email}; notification persisted to NotificationLogs.", toEmail);
            }
        }
        else
        {
            _logger.LogInformation("SMTP credentials not configured; recorded Email audit log for {Email} ({EventType}).", toEmail, eventType);
        }

        await _hubContext.Clients.Group($"user:{userId}").SendAsync("ReceiveNotification", log.ToDto());
    }

    public Task SendDelayPredictionEmailAsync(
        int userId,
        string toEmail,
        int? shipmentId,
        string trackingId,
        string carrierCallsign,
        string headline,
        DelayPredictionDto prediction)
    {
        var reasonsHtml = prediction.Reasons.Count > 0
            ? string.Join("", prediction.Reasons.Select(r => $"<li>{System.Net.WebUtility.HtmlEncode(r)}</li>"))
            : "<li>Corridor telemetry advisory</li>";
        var actionsHtml = prediction.RecommendedActions.Count > 0
            ? string.Join("", prediction.RecommendedActions.Select(a => $"<li>{System.Net.WebUtility.HtmlEncode(a)}</li>"))
            : "<li>Dispatch monitoring active</li>";

        var subject = $"SmartRoute AI Delay Alert ({prediction.PredictedStatus} · {prediction.DelayRiskPercent:F1}%) — {trackingId}";
        var htmlBody =
            $"<p><strong>{System.Net.WebUtility.HtmlEncode(headline)}</strong></p>" +
            $"<p>Carrier: <strong>{System.Net.WebUtility.HtmlEncode(carrierCallsign)}</strong> · " +
            $"ML.NET Delay Risk: <strong>{prediction.DelayRiskPercent:F1}% ({System.Net.WebUtility.HtmlEncode(prediction.PredictedStatus)})</strong><br/>" +
            $"Updated ETA: <strong>{prediction.UpdatedEtaUtc:u}</strong></p>" +
            $"<p><strong>Detected Factors:</strong></p><ul>{reasonsHtml}</ul>" +
            $"<p><strong>Recommended Actions:</strong></p><ul>{actionsHtml}</ul>";

        return SendNotificationEmailAsync(userId, toEmail, shipmentId, "Delayed", subject, htmlBody);
    }

    private static string StripTags(string html)
    {
        var plain = System.Text.RegularExpressions.Regex.Replace(html, "<.*?>", " ");
        return plain.Length > 450 ? plain[..450] + "..." : plain.Trim();
    }
}
