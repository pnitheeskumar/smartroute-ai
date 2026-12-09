using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartRouteAI.Api.Data;
using SmartRouteAI.Api.Models;
using SmartRouteAI.Api.Services;

namespace SmartRouteAI.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Driver,Admin")]
public class DriverController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IRouteOptimizationService _routeOptimizer;
    private readonly ISimulationCoordinator _simulation;

    public DriverController(
        AppDbContext db,
        IRouteOptimizationService routeOptimizer,
        ISimulationCoordinator simulation)
    {
        _db = db;
        _routeOptimizer = routeOptimizer;
        _simulation = simulation;
    }

    [HttpGet("meta")]
    public async Task<IActionResult> GetDriverMeta(CancellationToken ct)
    {
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized();

        var op = await _db.Operators.AsNoTracking().FirstOrDefaultAsync(o => o.UserId == userId.Value, ct);
        var myTransports = op is not null
            ? await _db.Transports
                .AsNoTracking()
                .Where(t => t.OperatorId == op.Id)
                .OrderBy(t => t.Id)
                .Select(t => new
                {
                    t.Id,
                    t.Callsign,
                    t.RegistrationId,
                    t.Type,
                    t.Status,
                    t.SpeedKmh,
                    t.CurrentLat,
                    t.CurrentLng
                })
                .ToListAsync(ct)
            : [];

        return Ok(new
        {
            modes = TransportModeCatalog.All,
            hubs = TransportModeCatalog.GlobalHubs,
            operatorProfile = op.ToDto(),
            myTransports
        });
    }

    [HttpPost("shift/start")]
    public async Task<IActionResult> StartShift([FromBody] DriverShiftStartRequest req, CancellationToken ct)
    {
        var userId = GetCurrentUserId();
        var role = User.FindFirstValue(ClaimTypes.Role);
        if (userId is null) return Unauthorized();

        if (req.OriginLat.HasValue != req.OriginLng.HasValue)
        {
            return BadRequest(new { message = "Origin latitude and longitude must both be provided together." });
        }
        if (req.DestLat.HasValue != req.DestLng.HasValue)
        {
            return BadRequest(new { message = "Destination latitude and longitude must both be provided together." });
        }
        if (!string.IsNullOrWhiteSpace(req.Callsign) && !InputValidation.IsValidCallsign(req.Callsign))
        {
            return BadRequest(new { message = "Callsign must be 2–48 letters, numbers, hyphens, or underscores." });
        }

        var op = await EnsureOperatorAsync(userId.Value, ct);
        if (op is null) return Unauthorized();

        var modeDef = TransportModeCatalog.Resolve(req.Mode);
        var (oName, oLat, oLng) = ResolveHubOrPoint(
            req.OriginName, req.OriginLat, req.OriginLng,
            fallbackName: "Newark Port, NJ", fallbackLat: 40.684, fallbackLng: -74.151);
        var (dName, dLat, dLng) = ResolveHubOrPoint(
            req.DestName, req.DestLat, req.DestLng,
            fallbackName: "Chicago Logistics Hub, IL", fallbackLat: 41.878, fallbackLng: -87.629);

        if (GeoMath.HaversineKm(oLat, oLng, dLat, dLng) < 0.5)
        {
            return BadRequest(new { message = "Origin and destination hubs must be distinct locations." });
        }

        var (primary, _, engine) = await _routeOptimizer.ComputeSegmentAsync(
            modeDef.Key, oLat, oLng, dLat, dLng, ct);

        if (primary.Count < 2)
        {
            primary = [[oLng, oLat], [dLng, dLat]];
        }

        var heading = Math.Round(GeoMath.BearingDegrees(primary[0][1], primary[0][0], primary[1][1], primary[1][0]), 1);
        var speed = req.SpeedKmh is > 0 ? req.SpeedKmh.Value : modeDef.DefaultSpeedKmh;
        var cleanCallsign = string.IsNullOrWhiteSpace(req.Callsign)
            ? $"DRV-{modeDef.Key[..Math.Min(3, modeDef.Key.Length)].ToUpperInvariant()}-{Random.Shared.Next(100, 999)}"
            : req.Callsign.Trim().ToUpperInvariant();

        var existing = await _db.Transports.FirstOrDefaultAsync(t => t.Callsign == cleanCallsign, ct);
        Transport transport;

        if (existing is not null)
        {
            if (role != "Admin" && existing.OperatorId != op.Id)
            {
                return BadRequest(new { message = $"Callsign {cleanCallsign} is assigned to another operator. Choose a unique callsign." });
            }

            existing.Type = modeDef.Key;
            existing.RegistrationId = string.IsNullOrWhiteSpace(req.RegistrationId)
                ? existing.RegistrationId
                : req.RegistrationId.Trim().ToUpperInvariant();
            existing.CurrentLat = primary[0][1];
            existing.CurrentLng = primary[0][0];
            existing.Heading = heading;
            existing.SpeedKmh = speed;
            existing.AltitudeMeters = modeDef.DefaultAltitudeMeters;
            existing.Status = "EnRoute";
            existing.BehaviorProfileJson = $"{{\"cruisingSpeed\":{speed},\"sensitivity\":{modeDef.HazardSensitivity}}}";
            existing.DefaultRouteJson = JsonSerializer.Serialize(primary);
            transport = existing;
        }
        else
        {
            var reg = string.IsNullOrWhiteSpace(req.RegistrationId)
                ? $"UNIT-{DateTime.UtcNow:HHmmss}"
                : req.RegistrationId.Trim().ToUpperInvariant();

            transport = new Transport
            {
                Callsign = cleanCallsign,
                RegistrationId = reg,
                Type = modeDef.Key,
                OperatorId = op.Id,
                CurrentLat = primary[0][1],
                CurrentLng = primary[0][0],
                Heading = heading,
                SpeedKmh = speed,
                AltitudeMeters = modeDef.DefaultAltitudeMeters,
                Status = "EnRoute",
                BehaviorProfileJson = $"{{\"cruisingSpeed\":{speed},\"sensitivity\":{modeDef.HazardSensitivity}}}",
                DefaultRouteJson = JsonSerializer.Serialize(primary)
            };
            _db.Transports.Add(transport);
        }

        op.Status = "InTransit";
        await _db.SaveChangesAsync(ct);
        await _simulation.UpsertAgentAsync(transport.Id, ct);

        var telemetry = _simulation.GetByIdTelemetry(transport.Id);

        return Ok(new
        {
            transport = new
            {
                transport.Id,
                transport.Callsign,
                transport.RegistrationId,
                transport.Type,
                transport.Status,
                OriginName = oName,
                DestName = dName,
                Engine = engine
            },
            telemetry
        });
    }

    [HttpPost("shift/end")]
    public async Task<IActionResult> EndShift([FromBody] DriverShiftEndRequest req, CancellationToken ct)
    {
        var userId = GetCurrentUserId();
        var role = User.FindFirstValue(ClaimTypes.Role);
        if (userId is null) return Unauthorized();

        var transport = await _db.Transports.Include(t => t.Operator).FirstOrDefaultAsync(t => t.Id == req.TransportId, ct);
        if (transport is null) return NotFound();

        if (role != "Admin" && transport.Operator?.UserId != userId.Value)
        {
            return Forbid();
        }

        transport.Status = "Idle";
        if (transport.Operator is not null) transport.Operator.Status = "OnDuty";
        await _db.SaveChangesAsync(ct);
        await _simulation.UpsertAgentAsync(transport.Id, ct);

        return Ok(new { transport.Id, transport.Callsign, transport.Status });
    }

    [HttpPost("incident")]
    public async Task<ActionResult<ChaosZoneDto>> ReportIncident([FromBody] DriverIncidentRequest req, CancellationToken ct)
    {
        var live = _simulation.GetCurrentTelemetry().FirstOrDefault(t => t.Id == req.TransportId);
        double lat;
        double lng;
        string modeKey;

        if (live is not null)
        {
            lat = live.Lat;
            lng = live.Lng;
            modeKey = live.Type;
        }
        else
        {
            var dbT = await _db.Transports.AsNoTracking().FirstOrDefaultAsync(t => t.Id == req.TransportId, ct);
            if (dbT is null) return NotFound();
            lat = dbT.CurrentLat;
            lng = dbT.CurrentLng;
            modeKey = dbT.Type;
        }

        var zoneType = string.IsNullOrWhiteSpace(req.Type)
            ? (modeKey == "Truck" ? "TrafficJam" : "Storm")
            : req.Type.Trim();

        var created = await _simulation.AddChaosZoneAsync(new CreateChaosZoneRequest(
            Type: zoneType,
            CenterLat: lat,
            CenterLng: lng,
            RadiusKm: req.RadiusKm ?? (zoneType == "Storm" ? 240 : 110),
            Severity: Math.Clamp(req.Severity ?? 0.85, 0.2, 1.0)), ct);

        return Ok(created);
    }

    private int? GetCurrentUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(raw, out var id) ? id : null;
    }

    private async Task<Operator?> EnsureOperatorAsync(int userId, CancellationToken ct)
    {
        var op = await _db.Operators.FirstOrDefaultAsync(o => o.UserId == userId, ct);
        if (op is not null) return op;

        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null) return null;

        op = new Operator
        {
            UserId = user.Id,
            FullName = user.FullName,
            RoleTitle = "Driver",
            LicenseNumber = $"CDL-DRV-{user.Id:D4}",
            ExperienceYears = 4,
            Rating = 4.8,
            AvatarSeed = user.FullName.Replace(" ", string.Empty),
            Status = "OnDuty"
        };
        _db.Operators.Add(op);
        await _db.SaveChangesAsync(ct);
        return op;
    }

    private static (string Name, double Lat, double Lng) ResolveHubOrPoint(
        string? name,
        double? lat,
        double? lng,
        string fallbackName,
        double fallbackLat,
        double fallbackLng)
    {
        if (lat.HasValue && lng.HasValue)
        {
            return (string.IsNullOrWhiteSpace(name) ? $"{lat:F2}, {lng:F2}" : name.Trim(), lat.Value, lng.Value);
        }

        if (!string.IsNullOrWhiteSpace(name))
        {
            var hub = TransportModeCatalog.GlobalHubs.FirstOrDefault(h =>
                h.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
            if (hub is not null) return (hub.Name, hub.Lat, hub.Lng);
        }

        return (fallbackName, fallbackLat, fallbackLng);
    }
}
