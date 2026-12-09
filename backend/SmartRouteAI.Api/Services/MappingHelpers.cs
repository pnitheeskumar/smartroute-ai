using System.Text.Json;
using SmartRouteAI.Api.Models;

namespace SmartRouteAI.Api.Services;

public static class MappingHelpers
{
    public static List<double[]> ParsePolyline(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<double[]>>(json) ?? [];
        }
        catch
        {
            return [];
        }
    }

    public static List<string> ParseStringList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<string>>(json) ?? [];
        }
        catch
        {
            return [];
        }
    }

    public static OperatorSummaryDto? ToDto(this Operator? op) => op is null
        ? null
        : new OperatorSummaryDto(
            op.Id,
            op.FullName,
            op.RoleTitle,
            op.LicenseNumber,
            op.ExperienceYears,
            op.Rating,
            op.AvatarSeed,
            op.Status);

    public static DelayPredictionDto? ToDto(this DelayPrediction? pred) => pred is null
        ? null
        : new DelayPredictionDto(
            pred.Id,
            pred.ShipmentId,
            pred.TransportId,
            Math.Round(pred.DelayRiskPercent, 1),
            pred.PredictedStatus,
            pred.UpdatedEtaUtc,
            ParseStringList(pred.ReasonsJson),
            ParseStringList(pred.RecommendedActionsJson),
            pred.CalculatedAt);

    public static ShipmentDto ToDto(this Shipment s)
    {
        var latestPrediction = s.DelayPredictions
            .OrderByDescending(p => p.CalculatedAt)
            .FirstOrDefault()
            .ToDto();

        var legDtos = s.Legs
            .OrderBy(l => l.LegOrder)
            .Select(l => new ShipmentLegDto(
                l.Id,
                l.LegOrder,
                l.TransportId,
                l.Transport?.Callsign ?? $"TR-{l.TransportId}",
                l.Transport?.Type ?? "Truck",
                l.OriginName,
                l.OriginLat,
                l.OriginLng,
                l.DestName,
                l.DestLat,
                l.DestLng,
                ParsePolyline(l.RoutePolylineJson),
                string.IsNullOrWhiteSpace(l.AlternativeRouteJson) ? null : ParsePolyline(l.AlternativeRouteJson),
                l.Status,
                l.StartedAt,
                l.CompletedAt))
            .ToList();

        return new ShipmentDto(
            s.Id,
            s.TrackingId,
            s.CustomerId,
            s.Customer?.FullName ?? "Unknown",
            s.Customer?.Email ?? string.Empty,
            s.OriginName,
            s.DestinationName,
            s.WeightKg,
            s.Status,
            s.EstimatedDeliveryUtc,
            s.CustomerAvailability,
            s.RescheduleRequestedUtc,
            s.CreatedAt,
            legDtos,
            latestPrediction);
    }

    public static NotificationDto ToDto(this NotificationLog n) => new(
        n.Id,
        n.UserId,
        n.ShipmentId,
        n.Channel,
        n.EventType,
        n.Message,
        n.SentAt,
        n.IsRead);
}
