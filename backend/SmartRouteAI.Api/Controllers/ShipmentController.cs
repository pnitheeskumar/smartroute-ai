using System.Security.Claims;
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
public class ShipmentController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IRouteOptimizationService _routeOptimizer;
    private readonly IDelayPredictionService _delayPredictor;
    private readonly IEmailService _emailService;
    private readonly ISmsService _smsService;
    private readonly ISimulationCoordinator _simulation;

    public ShipmentController(
        AppDbContext db,
        IRouteOptimizationService routeOptimizer,
        IDelayPredictionService delayPredictor,
        IEmailService emailService,
        ISmsService smsService,
        ISimulationCoordinator simulation)
    {
        _db = db;
        _routeOptimizer = routeOptimizer;
        _delayPredictor = delayPredictor;
        _emailService = emailService;
        _smsService = smsService;
        _simulation = simulation;
    }

    [HttpGet]
    public async Task<ActionResult<List<ShipmentDto>>> GetAll()
    {
        var userId = GetCurrentUserId();
        var role = User.FindFirstValue(ClaimTypes.Role);

        IQueryable<Shipment> query = _db.Shipments
            .AsNoTracking()
            .Include(s => s.Customer)
            .Include(s => s.Legs)
                .ThenInclude(l => l.Transport)
                    .ThenInclude(t => t!.Operator)
            .Include(s => s.DelayPredictions);

        if (role == "Customer" && userId.HasValue)
        {
            query = query.Where(s => s.CustomerId == userId.Value);
        }
        else if (role == "Driver" && userId.HasValue)
        {
            var opId = await _db.Operators
                .Where(o => o.UserId == userId.Value)
                .Select(o => (int?)o.Id)
                .FirstOrDefaultAsync();

            if (opId.HasValue)
            {
                query = query.Where(s => s.Legs.Any(l => l.Transport != null && l.Transport.OperatorId == opId.Value));
            }
            else
            {
                return Ok(new List<ShipmentDto>());
            }
        }

        var shipments = await query.OrderByDescending(s => s.CreatedAt).ToListAsync();
        return Ok(shipments.Select(s => EnrichShipmentDto(s.ToDto(), s)).ToList());
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ShipmentDto>> GetById(int id)
    {
        var shipment = await _db.Shipments
            .AsNoTracking()
            .Include(s => s.Customer)
            .Include(s => s.Legs)
                .ThenInclude(l => l.Transport)
                    .ThenInclude(t => t!.Operator)
            .Include(s => s.DelayPredictions)
            .FirstOrDefaultAsync(s => s.Id == id);

        if (shipment is null) return NotFound();

        var role = User.FindFirstValue(ClaimTypes.Role);
        var userId = GetCurrentUserId();
        if (role == "Customer" && shipment.CustomerId != userId)
        {
            return Forbid();
        }

        return Ok(EnrichShipmentDto(shipment.ToDto(), shipment));
    }


    [AllowAnonymous]
    [HttpGet("public/{trackingId}")]
    public async Task<ActionResult<PublicShipmentDto>> GetPublicByTrackingId(string trackingId)
    {
        if (!InputValidation.IsValidTrackingId(trackingId))
        {
            return BadRequest(new { message = "Tracking ID must be 3–32 alphanumeric characters or hyphens (e.g. SR-2026-8841)." });
        }

        var normalized = trackingId.Trim().ToUpperInvariant();
        var shipment = await _db.Shipments
            .AsNoTracking()
            .Include(s => s.Legs)
                .ThenInclude(l => l.Transport)
            .Include(s => s.DelayPredictions)
            .FirstOrDefaultAsync(s => s.TrackingId.ToUpper() == normalized);

        if (shipment is null) return NotFound(new { message = "Tracking ID not found." });

        var dto = shipment.ToDto();
        var activeLeg = dto.Legs.FirstOrDefault(l => l.Status is "EnRoute" or "Delayed")
                        ?? dto.Legs.LastOrDefault();

        TransportTelemetryDto? activeCarrier = null;
        if (activeLeg is not null)
        {
            var live = _simulation.GetByIdTelemetry(activeLeg.TransportId);
            if (live is not null)
            {
                activeCarrier = live with { Operator = null, ActiveRoute = null, AlternativeRoute = null };
            }
        }

        return Ok(new PublicShipmentDto(
            dto.TrackingId,
            dto.OriginName,
            dto.DestinationName,
            dto.WeightKg,
            dto.Status,
            dto.EstimatedDeliveryUtc,
            dto.Legs,
            dto.LatestPrediction,
            activeCarrier));
    }

    [HttpGet("track/{trackingId}")]
    public async Task<ActionResult<ShipmentDto>> GetByTrackingId(string trackingId)
    {
        if (!InputValidation.IsValidTrackingId(trackingId))
        {
            return BadRequest(new { message = "Tracking ID must be 3–32 alphanumeric characters or hyphens (e.g. SR-2026-8841)." });
        }

        var normalized = trackingId.Trim().ToUpperInvariant();
        var shipment = await _db.Shipments
            .AsNoTracking()
            .Include(s => s.Customer)
            .Include(s => s.Legs)
                .ThenInclude(l => l.Transport)
                    .ThenInclude(t => t!.Operator)
            .Include(s => s.DelayPredictions)
            .FirstOrDefaultAsync(s => s.TrackingId.ToUpper() == normalized);

        if (shipment is null) return NotFound(new { message = "Tracking ID not found." });

        var role = User.FindFirstValue(ClaimTypes.Role);
        var userId = GetCurrentUserId();
        if (role == "Customer" && shipment.CustomerId != userId)
        {
            return Forbid();
        }

        return Ok(EnrichShipmentDto(shipment.ToDto(), shipment));
    }


    [HttpPost]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<ShipmentDto>> Create([FromBody] CreateShipmentRequest req, CancellationToken ct)
    {
        if (req.Legs.Count == 0)
        {
            return BadRequest(new { message = "At least one transport leg is required." });
        }

        for (var i = 0; i < req.Legs.Count; i++)
        {
            var l = req.Legs[i];
            if (GeoMath.HaversineKm(l.OriginLat, l.OriginLng, l.DestLat, l.DestLng) < 0.5)
            {
                return BadRequest(new { message = $"Leg {i + 1}: origin and destination must be different locations." });
            }
        }

        var customer = await _db.Users.FirstOrDefaultAsync(u => u.Id == req.CustomerId, ct);
        if (customer is null)
        {
            return BadRequest(new { message = "Customer not found." });
        }

        var trackingId = $"SR-2026-{Random.Shared.Next(1000, 9999)}";
        var shipment = new Shipment
        {
            TrackingId = trackingId,
            CustomerId = customer.Id,
            OriginName = req.OriginName.Trim(),
            DestinationName = req.DestinationName.Trim(),
            WeightKg = Math.Max(1, req.WeightKg),
            Status = "InTransit",
            EstimatedDeliveryUtc = DateTime.UtcNow.AddHours(24 * req.Legs.Count),
            CreatedAt = DateTime.UtcNow
        };

        _db.Shipments.Add(shipment);
        await _db.SaveChangesAsync(ct);

        var order = 1;
        Transport? firstTransport = null;
        double totalDistanceKm = 0;

        foreach (var legInput in req.Legs)
        {
            var transport = await _db.Transports
                .Include(t => t.Operator)
                .FirstOrDefaultAsync(t => t.Id == legInput.TransportId, ct);

            if (transport is null)
            {
                transport = await TryMaterializeSimulatedTransportAsync(legInput.TransportId, ct);
            }

            if (transport is null)
            {
                return BadRequest(new { message = $"Transport {legInput.TransportId} not found." });
            }

            firstTransport ??= transport;

            var (primary, alt, _) = await _routeOptimizer.ComputeSegmentAsync(
                transport.Type,
                legInput.OriginLat,
                legInput.OriginLng,
                legInput.DestLat,
                legInput.DestLng,
                ct);

            totalDistanceKm += GeoMath.HaversineKm(legInput.OriginLat, legInput.OriginLng, legInput.DestLat, legInput.DestLng);

            _db.ShipmentLegs.Add(new ShipmentLeg
            {
                ShipmentId = shipment.Id,
                LegOrder = order,
                TransportId = transport.Id,
                OriginName = legInput.OriginName.Trim(),
                OriginLat = legInput.OriginLat,
                OriginLng = legInput.OriginLng,
                DestName = legInput.DestName.Trim(),
                DestLat = legInput.DestLat,
                DestLng = legInput.DestLng,
                RoutePolylineJson = JsonSerializer.Serialize(primary),
                AlternativeRouteJson = alt is not null ? JsonSerializer.Serialize(alt) : null,
                Status = order == 1 ? "EnRoute" : "Pending",
                StartedAt = order == 1 ? DateTime.UtcNow : null
            });

            order++;
        }

        await _db.SaveChangesAsync(ct);

        if (firstTransport is not null)
        {
            var pred = _delayPredictor.Predict(new PredictDelayRequest(
                ShipmentId: shipment.Id,
                TransportId: firstTransport.Id,
                TransportType: firstTransport.Type,
                DistanceKm: Math.Max(50, totalDistanceKm),
                TrafficOrCongestionIndex: 0.25,
                WeatherSeverity: 0.15,
                CargoWeightKg: shipment.WeightKg,
                TimeOfDayHour: DateTime.UtcNow.Hour,
                StopsRemaining: req.Legs.Count,
                OperatorExperienceYears: firstTransport.Operator?.ExperienceYears ?? 8));

            shipment.EstimatedDeliveryUtc = pred.UpdatedEtaUtc;
            _db.DelayPredictions.Add(new DelayPrediction
            {
                ShipmentId = shipment.Id,
                TransportId = firstTransport.Id,
                DelayRiskPercent = pred.DelayRiskPercent,
                PredictedStatus = pred.PredictedStatus,
                UpdatedEtaUtc = pred.UpdatedEtaUtc,
                ReasonsJson = JsonSerializer.Serialize(pred.Reasons),
                RecommendedActionsJson = JsonSerializer.Serialize(pred.RecommendedActions),
                CalculatedAt = DateTime.UtcNow
            });
            await _db.SaveChangesAsync(ct);
        }

        await _simulation.ReloadFromDatabaseAsync(ct);

        var dispatchMsg = $"Dispatched: Shipment {shipment.TrackingId} ({shipment.OriginName} → {shipment.DestinationName}) is now in transit.";
        await _smsService.SendSmsAsync(customer.Id, shipment.Id, "Dispatched", dispatchMsg);
        await _emailService.SendNotificationEmailAsync(
            customer.Id,
            customer.Email,
            shipment.Id,
            "Dispatched",
            $"SmartRoute AI Shipment Dispatched — {shipment.TrackingId}",
            $"<p>{dispatchMsg}</p><p>Estimated Delivery: {shipment.EstimatedDeliveryUtc:u}</p>");

        return await GetById(shipment.Id);
    }

    [HttpPatch("{id:int}/status")]
    [Authorize(Roles = "Admin,Driver")]
    public async Task<ActionResult<ShipmentDto>> UpdateStatus(int id, [FromBody] UpdateShipmentStatusRequest req, CancellationToken ct)
    {
        var shipment = await _db.Shipments
            .Include(s => s.Customer)
            .Include(s => s.Legs.OrderBy(l => l.LegOrder))
                .ThenInclude(l => l.Transport)
            .Include(s => s.DelayPredictions)
            .FirstOrDefaultAsync(s => s.Id == id, ct);

        if (shipment is null) return NotFound();

        if (req.LegId.HasValue)
        {
            var leg = shipment.Legs.FirstOrDefault(l => l.Id == req.LegId.Value);
            if (leg is null) return NotFound(new { message = "Leg not found." });

            leg.Status = req.Status;
            if (req.Status == "EnRoute" && !leg.StartedAt.HasValue)
            {
                leg.StartedAt = DateTime.UtcNow;
                shipment.Status = "InTransit";
            }
            else if (req.Status == "Delayed")
            {
                shipment.Status = "Delayed";
            }
            else if (req.Status is "Completed" or "Arrived")
            {
                leg.Status = "Completed";
                leg.CompletedAt = DateTime.UtcNow;

                var nextLeg = shipment.Legs.FirstOrDefault(l => l.LegOrder > leg.LegOrder && l.Status == "Pending");
                if (nextLeg is not null)
                {
                    nextLeg.Status = "EnRoute";
                    nextLeg.StartedAt = DateTime.UtcNow;
                    shipment.Status = "InTransit";
                }
                else
                {
                    shipment.Status = "Delivered";
                }
            }
        }
        else
        {
            shipment.Status = req.Status;
        }

        await _db.SaveChangesAsync(ct);
        await _simulation.ReloadFromDatabaseAsync(ct);

        if (shipment.Customer is not null)
        {
            var eventType = shipment.Status == "Delivered" ? "Delivered" : shipment.Status == "Delayed" ? "Delayed" : "Dispatched";
            var msg = $"Shipment {shipment.TrackingId} status updated to {shipment.Status}" +
                      (string.IsNullOrWhiteSpace(req.Reason) ? "." : $": {req.Reason}");
            await _smsService.SendSmsAsync(shipment.CustomerId, shipment.Id, eventType, msg);

            if (shipment.Status is "Delayed" or "Delivered" && !string.IsNullOrWhiteSpace(shipment.Customer.Email))
            {
                await _emailService.SendNotificationEmailAsync(
                    shipment.CustomerId,
                    shipment.Customer.Email,
                    shipment.Id,
                    eventType,
                    $"SmartRoute AI {eventType} Update — {shipment.TrackingId}",
                    $"<p>{System.Net.WebUtility.HtmlEncode(msg)}</p><p>Estimated Delivery: {shipment.EstimatedDeliveryUtc:u}</p>");
            }
        }

        return Ok(shipment.ToDto());
    }


    [HttpPost("{id:int}/availability")]
    [Authorize(Roles = "Customer,Admin")]
    public async Task<ActionResult<ShipmentDto>> UpdateAvailability(int id, [FromBody] AvailabilityRequest req, CancellationToken ct)
    {
        var shipment = await _db.Shipments
            .Include(s => s.Customer)
            .Include(s => s.Legs).ThenInclude(l => l.Transport)
            .Include(s => s.DelayPredictions)
            .FirstOrDefaultAsync(s => s.Id == id, ct);

        if (shipment is null) return NotFound();
        if (User.IsInRole("Customer") && shipment.CustomerId != GetCurrentUserId()) return Forbid();

        shipment.CustomerAvailability = req.AvailabilityWindow.Trim();
        await _db.SaveChangesAsync(ct);

        await _smsService.SendSmsAsync(
            shipment.CustomerId,
            shipment.Id,
            "Dispatched",
            $"Delivery availability updated for {shipment.TrackingId}: {shipment.CustomerAvailability}");

        return Ok(shipment.ToDto());
    }


    [HttpPost("{id:int}/reschedule")]
    [Authorize(Roles = "Customer,Admin")]
    public async Task<ActionResult<ShipmentDto>> RequestReschedule(int id, [FromBody] RescheduleRequest req, CancellationToken ct)
    {
        var shipment = await _db.Shipments
            .Include(s => s.Customer)
            .Include(s => s.Legs).ThenInclude(l => l.Transport)
            .Include(s => s.DelayPredictions)
            .FirstOrDefaultAsync(s => s.Id == id, ct);

        if (shipment is null) return NotFound();
        if (User.IsInRole("Customer") && shipment.CustomerId != GetCurrentUserId()) return Forbid();

        if (req.RequestedDeliveryUtc == default || req.RequestedDeliveryUtc <= DateTime.UtcNow.AddMinutes(-5))
        {
            return BadRequest(new { message = "Requested reschedule date and time must be in the future." });
        }

        if (req.RequestedDeliveryUtc > DateTime.UtcNow.AddDays(180))
        {
            return BadRequest(new { message = "Requested reschedule date cannot be more than 180 days in the future." });
        }

        shipment.RescheduleRequestedUtc = req.RequestedDeliveryUtc;
        if (!string.IsNullOrWhiteSpace(req.Note))
        {
            shipment.CustomerAvailability = req.Note.Trim();
        }
        await _db.SaveChangesAsync(ct);

        await _smsService.SendSmsAsync(
            shipment.CustomerId,
            shipment.Id,
            "Rescheduled",
            $"Reschedule requested for {shipment.TrackingId} to {req.RequestedDeliveryUtc:yyyy-MM-dd HH:mm} UTC.");

        return Ok(shipment.ToDto());
    }


    private ShipmentDto EnrichShipmentDto(ShipmentDto dto, Shipment entity)
    {
        var enrichedLegs = dto.Legs.Select(l =>
        {
            var live = _simulation.GetByIdTelemetry(l.TransportId);
            var dbOp = entity.Legs.FirstOrDefault(el => el.Id == l.Id)?.Transport?.Operator;
            return l with
            {
                OperatorName = live?.Operator?.FullName ?? dbOp?.FullName,
                OperatorLicense = live?.Operator?.LicenseNumber ?? dbOp?.LicenseNumber,
                CurrentSpeedKmh = live?.SpeedKmh ?? entity.Legs.FirstOrDefault(el => el.Id == l.Id)?.Transport?.SpeedKmh,
                ProgressPercent = live?.ProgressPercent,
                ActiveHazardType = live?.ActiveHazardType,
                ActiveHazardReason = live?.ActiveHazardReason
            };
        }).ToList();

        return dto with { Legs = enrichedLegs };
    }

    private async Task<Transport?> TryMaterializeSimulatedTransportAsync(int transportId, CancellationToken ct)
    {
        var live = _simulation.GetByIdTelemetry(transportId);
        if (live is null) return null;

        var existingByCallsign = await _db.Transports
            .Include(t => t.Operator)
            .FirstOrDefaultAsync(t => t.Callsign == live.Callsign, ct);
        if (existingByCallsign is not null) return existingByCallsign;

        int? operatorId = null;
        if (live.Operator is not null)
        {
            var op = await _db.Operators.FirstOrDefaultAsync(o => o.LicenseNumber == live.Operator.LicenseNumber, ct);
            if (op is null)
            {
                op = new Operator
                {
                    FullName = live.Operator.FullName,
                    RoleTitle = live.Operator.RoleTitle,
                    LicenseNumber = live.Operator.LicenseNumber,
                    ExperienceYears = live.Operator.ExperienceYears,
                    Rating = live.Operator.Rating,
                    AvatarSeed = live.Operator.AvatarSeed,
                    Status = "InTransit"
                };
                _db.Operators.Add(op);
                await _db.SaveChangesAsync(ct);
            }
            operatorId = op.Id;
        }
        operatorId ??= await _db.Operators.OrderBy(o => o.Id).Select(o => (int?)o.Id).FirstOrDefaultAsync(ct);
        if (!operatorId.HasValue) return null;

        var modeDef = TransportModeCatalog.Resolve(live.Type);
        var routePts = live.ActiveRoute is { Count: >= 2 }
            ? live.ActiveRoute
            : [[live.Lng, live.Lat], [live.Lng + 0.5, live.Lat + 0.4]];

        var created = new Transport
        {
            Callsign = live.Callsign,
            RegistrationId = live.RegistrationId,
            Type = modeDef.Key,
            OperatorId = operatorId.Value,
            CurrentLat = live.Lat,
            CurrentLng = live.Lng,
            Heading = live.Heading,
            SpeedKmh = live.SpeedKmh > 0 ? live.SpeedKmh : modeDef.DefaultSpeedKmh,
            AltitudeMeters = live.AltitudeMeters,
            Status = "EnRoute",
            BehaviorProfileJson = $"{{\"cruisingSpeed\":{modeDef.DefaultSpeedKmh},\"sensitivity\":{modeDef.HazardSensitivity}}}",
            DefaultRouteJson = JsonSerializer.Serialize(routePts)
        };

        _db.Transports.Add(created);
        await _db.SaveChangesAsync(ct);
        return await _db.Transports.Include(t => t.Operator).FirstOrDefaultAsync(t => t.Id == created.Id, ct);
    }

    private int? GetCurrentUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(raw, out var id) ? id : null;
    }
}
