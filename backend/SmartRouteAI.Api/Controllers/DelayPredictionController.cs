using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartRouteAI.Api.Data;
using SmartRouteAI.Api.ML;
using SmartRouteAI.Api.Models;
using SmartRouteAI.Api.Services;

namespace SmartRouteAI.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class DelayPredictionController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IDelayPredictionService _predictor;
    private readonly IEmailService _emailService;
    private readonly ISmsService _smsService;

    public DelayPredictionController(
        AppDbContext db,
        IDelayPredictionService predictor,
        IEmailService emailService,
        ISmsService smsService)
    {
        _db = db;
        _predictor = predictor;
        _emailService = emailService;
        _smsService = smsService;
    }

    [HttpGet("shipment/{id:int}")]
    public async Task<ActionResult<DelayPredictionDto>> GetForShipment(int id)
    {
        var existing = await _db.DelayPredictions
            .AsNoTracking()
            .Where(p => p.ShipmentId == id)
            .OrderByDescending(p => p.CalculatedAt)
            .FirstOrDefaultAsync();

        if (existing is not null)
        {
            return Ok(existing.ToDto());
        }

        var shipment = await _db.Shipments
            .AsNoTracking()
            .Include(s => s.Legs).ThenInclude(l => l.Transport).ThenInclude(t => t!.Operator)
            .FirstOrDefaultAsync(s => s.Id == id);

        if (shipment is null) return NotFound();

        var activeLeg = shipment.Legs.FirstOrDefault(l => l.Status != "Completed") ?? shipment.Legs.FirstOrDefault();
        var mode = activeLeg?.Transport?.Type ?? "Truck";
        var dist = activeLeg is not null
            ? GeoMath.HaversineKm(activeLeg.OriginLat, activeLeg.OriginLng, activeLeg.DestLat, activeLeg.DestLng)
            : 450;

        var pred = _predictor.Predict(new PredictDelayRequest(
            ShipmentId: shipment.Id,
            TransportId: activeLeg?.TransportId ?? 0,
            TransportType: mode,
            DistanceKm: Math.Max(20, dist),
            TrafficOrCongestionIndex: 0.25,
            WeatherSeverity: 0.15,
            CargoWeightKg: shipment.WeightKg,
            TimeOfDayHour: DateTime.UtcNow.Hour,
            StopsRemaining: Math.Max(1, shipment.Legs.Count(l => l.Status != "Completed")),
            OperatorExperienceYears: activeLeg?.Transport?.Operator?.ExperienceYears ?? 6));

        return Ok(pred);
    }

    [HttpPost("predict")]
    public async Task<ActionResult<DelayPredictionDto>> Predict([FromBody] PredictDelayRequest request)
    {
        var result = _predictor.Predict(request);

        if (request.ShipmentId.HasValue && request.ShipmentId.Value > 0 && request.TransportId.HasValue && request.TransportId.Value > 0)
        {
            var entity = new DelayPrediction
            {
                ShipmentId = request.ShipmentId.Value,
                TransportId = request.TransportId.Value,
                DelayRiskPercent = result.DelayRiskPercent,
                PredictedStatus = result.PredictedStatus,
                UpdatedEtaUtc = result.UpdatedEtaUtc,
                ReasonsJson = JsonSerializer.Serialize(result.Reasons),
                RecommendedActionsJson = JsonSerializer.Serialize(result.RecommendedActions),
                CalculatedAt = DateTime.UtcNow
            };
            _db.DelayPredictions.Add(entity);
            await _db.SaveChangesAsync();

            var dto = entity.ToDto()!;
            if (dto.PredictedStatus is "AtRisk" or "Delayed")
            {
                var shipment = await _db.Shipments
                    .Include(s => s.Customer)
                    .FirstOrDefaultAsync(s => s.Id == request.ShipmentId.Value);
                var transport = await _db.Transports
                    .AsNoTracking()
                    .FirstOrDefaultAsync(t => t.Id == request.TransportId.Value);

                if (shipment?.Customer is not null && !string.IsNullOrWhiteSpace(shipment.Customer.Email))
                {
                    var callsign = transport?.Callsign ?? $"TR-{request.TransportId.Value}";
                    var headline = $"Delay prediction alert for shipment {shipment.TrackingId} ({shipment.OriginName} → {shipment.DestinationName}).";
                    await _smsService.SendSmsAsync(shipment.CustomerId, shipment.Id, "Delayed", $"{headline} Risk: {dto.DelayRiskPercent:F1}%.");
                    await _emailService.SendDelayPredictionEmailAsync(
                        shipment.CustomerId,
                        shipment.Customer.Email,
                        shipment.Id,
                        shipment.TrackingId,
                        callsign,
                        headline,
                        dto);
                }
            }

            return Ok(dto);
        }

        return Ok(result);
    }
}
