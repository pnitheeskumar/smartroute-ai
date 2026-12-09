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
[Authorize(Roles = "Admin")]
public class AdminController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ISimulationCoordinator _simulation;
    private readonly IRouteOptimizationService _routeOptimizer;

    public AdminController(
        AppDbContext db,
        ISimulationCoordinator simulation,
        IRouteOptimizationService routeOptimizer)
    {
        _db = db;
        _simulation = simulation;
        _routeOptimizer = routeOptimizer;
    }

    [HttpGet("kpis")]
    public async Task<ActionResult<AdminKpisDto>> GetKpis()
    {
        var fleet = _simulation.GetFleetStats();
        var shipments = await _db.Shipments.AsNoTracking().ToListAsync();
        var predictions = await _db.DelayPredictions.AsNoTracking().ToListAsync();
        var activeChaos = await _db.ChaosZones.CountAsync(z => z.IsActive) + _simulation.GetActiveDynamicIncidentCount();

        var latestPerShipment = predictions
            .GroupBy(p => p.ShipmentId)
            .Select(g => g.OrderByDescending(p => p.CalculatedAt).First())
            .ToList();

        var liveRiskSample = _simulation.GetLivePredictionsSample(320);
        var avgRisk = liveRiskSample.Count > 0
            ? liveRiskSample.Average(p => p.DelayRiskPercent)
            : latestPerShipment.Count > 0 ? latestPerShipment.Average(p => p.DelayRiskPercent) : 18.0;
        var delivered = shipments.Count(s => s.Status == "Delivered");
        var delayed = shipments.Count(s => s.Status == "Delayed");
        var inTransit = shipments.Count(s => s.Status == "InTransit");
        var onTimeRate = shipments.Count > 0
            ? Math.Round(((shipments.Count - delayed) / (double)shipments.Count) * 100.0, 1)
            : 100.0;

        var modeCounts = fleet.ModeCounts.Count > 0
            ? fleet.ModeCounts
            : (await _db.Transports.AsNoTracking()
                .GroupBy(t => t.Type)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToListAsync())
                .ToDictionary(x => x.Key, x => x.Count);
        var activeTransports = fleet.TotalTransports > 0
            ? fleet.TotalTransports
            : modeCounts.Values.Sum();

        return Ok(new AdminKpisDto(
            ActiveTransports: activeTransports,
            TrucksCount: modeCounts.GetValueOrDefault("Truck"),
            ShipsCount: modeCounts.GetValueOrDefault("Ship"),
            FlightsCount: modeCounts.GetValueOrDefault("Flight"),
            TotalShipments: shipments.Count,
            InTransitShipments: inTransit,
            DelayedShipments: delayed,
            DeliveredShipments: delivered,
            AverageDelayRiskPercent: Math.Round(avgRisk, 1),
            OnTimeRatePercent: onTimeRate,
            ActiveChaosZones: activeChaos,
            ModeCounts: modeCounts));
    }

    [HttpGet("analytics")]
    public async Task<IActionResult> GetAnalytics()
    {
        var fleet = _simulation.GetFleetStats();
        var shipments = await _db.Shipments.AsNoTracking().Include(s => s.Legs).ToListAsync();
        var predictions = await _db.DelayPredictions.AsNoTracking().ToListAsync();

        var byStatus = shipments
            .GroupBy(s => s.Status)
            .Select(g => new { status = g.Key, count = g.Count() })
            .ToList();

        var byMode = fleet.ModeCounts.Select(kv => new
        {
            mode = kv.Key,
            count = kv.Value,
            avgSpeedKmh = fleet.AvgSpeedByMode.GetValueOrDefault(kv.Key),
            delayedCount = fleet.DelayedByMode.GetValueOrDefault(kv.Key)
        }).ToList();

        var liveSample = _simulation.GetLivePredictionsSample(320);
        var riskValues = liveSample.Count > 0
            ? liveSample.Select(p => p.DelayRiskPercent).ToList()
            : predictions.Select(p => p.DelayRiskPercent).ToList();

        var riskBuckets = new[]
        {
            new { band = "Low (0-34%)", count = riskValues.Count(r => r < 35) },
            new { band = "Moderate (35-64%)", count = riskValues.Count(r => r >= 35 && r < 65) },
            new { band = "High (65-100%)", count = riskValues.Count(r => r >= 65) }
        };

        var corridorThroughput = shipments
            .Take(8)
            .Select(s => new
            {
                trackingId = s.TrackingId,
                weightKg = s.WeightKg,
                legs = s.Legs.Count,
                status = s.Status
            })
            .ToList();

        return Ok(new { byStatus, byMode, riskBuckets, corridorThroughput });
    }

    // --- Drivers / Operators CRUD ---
    [HttpGet("drivers")]
    public async Task<IActionResult> GetDrivers()
    {
        var dbOperators = await _db.Operators
            .AsNoTracking()
            .Include(o => o.User)
            .OrderBy(o => o.Id)
            .ToListAsync();

        var fleetOps = _simulation.GetActiveFleetOperators();
        var byDbOpId = fleetOps
            .Where(f => f.IsPersistent && f.Operator.Id < 10_000)
            .GroupBy(f => f.Operator.Id)
            .ToDictionary(g => g.Key, g => g.First());

        var merged = new List<object>(dbOperators.Count + fleetOps.Count);
        var seenLicenses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var o in dbOperators)
        {
            seenLicenses.Add(o.LicenseNumber);
            byDbOpId.TryGetValue(o.Id, out var assigned);
            merged.Add(new
            {
                o.Id,
                o.UserId,
                o.FullName,
                Email = o.User != null ? o.User.Email : $"{o.AvatarSeed.ToLowerInvariant()}@fleet.smartroute.ai",
                o.RoleTitle,
                o.LicenseNumber,
                o.ExperienceYears,
                o.Rating,
                o.AvatarSeed,
                Status = assigned?.AgentStatus ?? o.Status,
                IsPersistent = true,
                AssignedTransportId = assigned?.TransportId,
                AssignedCallsign = assigned?.Callsign,
                AssignedMode = assigned?.TransportType
            });
        }

        foreach (var sim in fleetOps)
        {
            if (sim.IsPersistent) continue;
            if (!seenLicenses.Add(sim.Operator.LicenseNumber)) continue;

            merged.Add(new
            {
                Id = sim.Operator.Id,
                UserId = (int?)null,
                sim.Operator.FullName,
                Email = $"{sim.Operator.AvatarSeed.ToLowerInvariant()}@fleet.smartroute.ai",
                sim.Operator.RoleTitle,
                sim.Operator.LicenseNumber,
                sim.Operator.ExperienceYears,
                sim.Operator.Rating,
                sim.Operator.AvatarSeed,
                Status = sim.AgentStatus,
                IsPersistent = false,
                AssignedTransportId = (int?)sim.TransportId,
                AssignedCallsign = sim.Callsign,
                AssignedMode = sim.TransportType
            });
        }

        return Ok(merged);
    }

    [HttpPost("drivers")]
    public async Task<IActionResult> CreateDriver([FromBody] DriverUpsertRequest req)
    {
        var email = req.Email.Trim().ToLowerInvariant();
        if (await _db.Users.AnyAsync(u => u.Email.ToLower() == email))
        {
            return BadRequest(new { message = "Email already registered." });
        }

        var license = req.LicenseNumber.Trim();
        if (await _db.Operators.AnyAsync(o => o.LicenseNumber.ToLower() == license.ToLower()))
        {
            return BadRequest(new { message = "License number is already registered." });
        }

        if (!string.IsNullOrWhiteSpace(req.Password) && !InputValidation.IsValidPassword(req.Password, out var pwdErr))
        {
            return BadRequest(new { message = pwdErr });
        }

        int? userId = null;
        if (req.RoleTitle == "Driver" || !string.IsNullOrWhiteSpace(req.Password))
        {
            var user = new User
            {
                FullName = req.FullName.Trim(),
                Email = email,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(string.IsNullOrWhiteSpace(req.Password) ? "Demo@1234" : req.Password, 10),
                Role = "Driver",
                CreatedAt = DateTime.UtcNow
            };
            _db.Users.Add(user);
            await _db.SaveChangesAsync();
            userId = user.Id;
        }

        var op = new Operator
        {
            UserId = userId,
            FullName = req.FullName.Trim(),
            RoleTitle = req.RoleTitle,
            LicenseNumber = license,
            ExperienceYears = req.ExperienceYears,
            Rating = Math.Clamp(req.Rating, 1.0, 5.0),
            AvatarSeed = Uri.EscapeDataString(req.FullName.Trim().Replace(" ", "")),
            Status = string.IsNullOrWhiteSpace(req.Status) ? "OnDuty" : req.Status.Trim()
        };

        _db.Operators.Add(op);
        await _db.SaveChangesAsync();
        return CreatedAtAction(nameof(GetDrivers), new { id = op.Id }, op);
    }

    [HttpPut("drivers/{id:int}")]
    public async Task<IActionResult> UpdateDriver(int id, [FromBody] DriverUpsertRequest req)
    {
        var op = await _db.Operators.Include(o => o.User).FirstOrDefaultAsync(o => o.Id == id);
        if (op is null) return NotFound();

        var license = req.LicenseNumber.Trim();
        if (await _db.Operators.AnyAsync(o => o.Id != id && o.LicenseNumber.ToLower() == license.ToLower()))
        {
            return BadRequest(new { message = "License number is already assigned to another operator." });
        }

        var email = req.Email.Trim().ToLowerInvariant();
        if (op.User is not null && await _db.Users.AnyAsync(u => u.Id != op.User.Id && u.Email.ToLower() == email))
        {
            return BadRequest(new { message = "Email is already used by another account." });
        }

        op.FullName = req.FullName.Trim();
        op.RoleTitle = req.RoleTitle;
        op.LicenseNumber = license;
        op.ExperienceYears = req.ExperienceYears;
        op.Rating = Math.Clamp(req.Rating, 1.0, 5.0);
        if (!string.IsNullOrWhiteSpace(req.Status))
        {
            op.Status = req.Status.Trim();
        }

        if (op.User is not null)
        {
            op.User.FullName = op.FullName;
            op.User.Email = email;
        }

        await _db.SaveChangesAsync();
        return Ok(op);
    }

    [HttpDelete("drivers/{id:int}")]
    public async Task<IActionResult> DeleteDriver(int id)
    {
        var op = await _db.Operators.FirstOrDefaultAsync(o => o.Id == id);
        if (op is null) return NotFound();

        if (await _db.Transports.AnyAsync(t => t.OperatorId == id))
        {
            return BadRequest(new { message = "Reassign transports before deleting this operator." });
        }

        _db.Operators.Remove(op);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    // --- Customers CRUD ---
    [HttpGet("customers")]
    public async Task<IActionResult> GetCustomers()
    {
        var customers = await _db.Users
            .AsNoTracking()
            .Where(u => u.Role == "Customer")
            .Select(u => new
            {
                u.Id,
                u.FullName,
                u.Email,
                u.CreatedAt,
                ShipmentCount = u.Shipments.Count
            })
            .ToListAsync();

        return Ok(customers);
    }

    [HttpPost("customers")]
    public async Task<IActionResult> CreateCustomer([FromBody] CustomerUpsertRequest req)
    {
        var email = req.Email.Trim().ToLowerInvariant();
        if (await _db.Users.AnyAsync(u => u.Email.ToLower() == email))
        {
            return BadRequest(new { message = "Customer email already exists." });
        }

        if (!string.IsNullOrWhiteSpace(req.Password) && !InputValidation.IsValidPassword(req.Password, out var pwdErr))
        {
            return BadRequest(new { message = pwdErr });
        }

        var customer = new User
        {
            FullName = req.FullName.Trim(),
            Email = email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(string.IsNullOrWhiteSpace(req.Password) ? "Demo@1234" : req.Password, 10),
            Role = "Customer",
            CreatedAt = DateTime.UtcNow
        };

        _db.Users.Add(customer);
        await _db.SaveChangesAsync();
        return Ok(new { customer.Id, customer.FullName, customer.Email, customer.CreatedAt });
    }

    [HttpPut("customers/{id:int}")]
    public async Task<IActionResult> UpdateCustomer(int id, [FromBody] CustomerUpsertRequest req)
    {
        var customer = await _db.Users.FirstOrDefaultAsync(u => u.Id == id && u.Role == "Customer");
        if (customer is null) return NotFound();

        var email = req.Email.Trim().ToLowerInvariant();
        if (await _db.Users.AnyAsync(u => u.Id != id && u.Email.ToLower() == email))
        {
            return BadRequest(new { message = "Customer email already exists." });
        }

        if (!string.IsNullOrWhiteSpace(req.Password))
        {
            if (!InputValidation.IsValidPassword(req.Password, out var pwdErr))
            {
                return BadRequest(new { message = pwdErr });
            }
            customer.PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.Password, 10);
        }

        customer.FullName = req.FullName.Trim();
        customer.Email = email;

        await _db.SaveChangesAsync();
        return Ok(new { customer.Id, customer.FullName, customer.Email, customer.CreatedAt });
    }

    [HttpDelete("customers/{id:int}")]
    public async Task<IActionResult> DeleteCustomer(int id)
    {
        var customer = await _db.Users.FirstOrDefaultAsync(u => u.Id == id && u.Role == "Customer");
        if (customer is null) return NotFound();

        if (await _db.Shipments.AnyAsync(s => s.CustomerId == id))
        {
            return BadRequest(new { message = "Cannot delete customer with existing shipments." });
        }

        _db.Users.Remove(customer);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    // --- Transports CRUD & Live Fleet Listing ---
    [HttpGet("transports")]
    public async Task<IActionResult> GetTransports(
        [FromQuery] string? q = null,
        [FromQuery] string? mode = null,
        [FromQuery] int limit = 200)
    {
        var dbTransports = await _db.Transports
            .AsNoTracking()
            .Include(t => t.Operator)
            .OrderBy(t => t.Id)
            .ToListAsync();

        var cap = Math.Clamp(limit, 1, 500);
        var query = q?.Trim() ?? string.Empty;
        var hasQ = query.Length > 0;
        var hasMode = !string.IsNullOrWhiteSpace(mode) && !mode.Equals("All", StringComparison.OrdinalIgnoreCase);

        var results = new List<object>(cap);
        var seenIds = new HashSet<int>();

        foreach (var t in dbTransports)
        {
            var live = _simulation.GetByIdTelemetry(t.Id);
            var callsign = live?.Callsign ?? t.Callsign;
            var reg = live?.RegistrationId ?? t.RegistrationId;
            var type = live?.Type ?? t.Type;
            var status = live?.Status ?? t.Status;
            var opName = live?.Operator?.FullName ?? t.Operator?.FullName ?? "Unassigned";
            var opLicense = live?.Operator?.LicenseNumber ?? t.Operator?.LicenseNumber;
            var origin = live?.OriginName;
            var dest = live?.DestinationName;
            var hazardType = live?.ActiveHazardType;

            if (hasMode)
            {
                if (mode!.Equals("Delayed", StringComparison.OrdinalIgnoreCase))
                {
                    if (status is not ("Delayed" or "Rerouting")) continue;
                }
                else if (!type.Equals(mode, StringComparison.OrdinalIgnoreCase)) continue;
            }
            if (hasQ && !(
                callsign.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                reg.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                opName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                (origin?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (dest?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (hazardType?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false)))
            {
                continue;
            }

            seenIds.Add(t.Id);
            results.Add(new
            {
                t.Id,
                Callsign = callsign,
                RegistrationId = reg,
                Type = type,
                t.OperatorId,
                OperatorName = opName,
                OperatorLicense = opLicense,
                CurrentLat = live?.Lat ?? t.CurrentLat,
                CurrentLng = live?.Lng ?? t.CurrentLng,
                Heading = live?.Heading ?? t.Heading,
                SpeedKmh = live?.SpeedKmh ?? t.SpeedKmh,
                AltitudeMeters = live?.AltitudeMeters ?? t.AltitudeMeters,
                Status = status,
                OriginName = origin,
                DestinationName = dest,
                ProgressPercent = live?.ProgressPercent ?? 0,
                RemainingDistanceKm = live?.RemainingDistanceKm ?? 0,
                DelayRiskPercent = live?.LatestPrediction?.DelayRiskPercent,
                ActiveHazardType = hazardType,
                ActiveHazardReason = live?.ActiveHazardReason,
                IsPersistent = true
            });
            if (results.Count >= cap) return Ok(results);
        }

        // Append live simulated fleet units with full telemetry details
        var simMatches = _simulation.SearchFleet(query, mode, cap);
        foreach (var live in simMatches)
        {
            if (results.Count >= cap) break;
            if (!seenIds.Add(live.Id)) continue;
            results.Add(new
            {
                live.Id,
                live.Callsign,
                live.RegistrationId,
                live.Type,
                OperatorId = live.Operator?.Id ?? 0,
                OperatorName = live.Operator?.FullName ?? "Autonomous Agent",
                OperatorLicense = live.Operator?.LicenseNumber,
                CurrentLat = live.Lat,
                CurrentLng = live.Lng,
                live.Heading,
                live.SpeedKmh,
                live.AltitudeMeters,
                live.Status,
                live.OriginName,
                live.DestinationName,
                live.ProgressPercent,
                live.RemainingDistanceKm,
                DelayRiskPercent = live.LatestPrediction?.DelayRiskPercent,
                live.ActiveHazardType,
                live.ActiveHazardReason,
                IsPersistent = false
            });
        }

        return Ok(results);
    }

    [HttpPost("transports")]
    public async Task<IActionResult> CreateTransport([FromBody] TransportUpsertRequest req)
    {
        var callsign = req.Callsign.Trim().ToUpperInvariant();
        if (!InputValidation.IsValidCallsign(callsign))
        {
            return BadRequest(new { message = "Callsign must be 2–48 letters, numbers, hyphens, or underscores." });
        }

        if (await _db.Transports.AnyAsync(t => t.Callsign.ToUpper() == callsign))
        {
            return BadRequest(new { message = "Transport callsign already exists." });
        }

        var modeDef = TransportModeCatalog.Resolve(req.Type);
        var resolvedOperatorId = req.OperatorId;
        if (!await _db.Operators.AnyAsync(o => o.Id == resolvedOperatorId))
        {
            var fallbackOpId = await _db.Operators.OrderBy(o => o.Id).Select(o => (int?)o.Id).FirstOrDefaultAsync();
            if (!fallbackOpId.HasValue)
            {
                return BadRequest(new { message = "No valid database operator available." });
            }
            resolvedOperatorId = fallbackOpId.Value;
        }

        // Compute a genuine route along mode corridors instead of a 2-point diagonal fallback
        var destHub = TransportModeCatalog.GlobalHubs
            .Where(h => h.Modes.Contains(modeDef.Key))
            .OrderBy(h => Math.Abs(GeoMath.HaversineKm(req.CurrentLat, req.CurrentLng, h.Lat, h.Lng) - 450.0))
            .FirstOrDefault();

        List<double[]> routePts = [[req.CurrentLng, req.CurrentLat], [req.CurrentLng + 1.5, req.CurrentLat + 0.8]];
        if (destHub is not null)
        {
            var (primary, _, _) = await _routeOptimizer.ComputeSegmentAsync(
                modeDef.Key, req.CurrentLat, req.CurrentLng, destHub.Lat, destHub.Lng);
            if (primary.Count >= 2)
            {
                routePts = primary;
            }
        }

        var transport = new Transport
        {
            Callsign = callsign,
            RegistrationId = req.RegistrationId.Trim().ToUpperInvariant(),
            Type = modeDef.Key,
            OperatorId = resolvedOperatorId,
            CurrentLat = routePts[0][1],
            CurrentLng = routePts[0][0],
            SpeedKmh = req.SpeedKmh > 0 ? req.SpeedKmh : modeDef.DefaultSpeedKmh,
            AltitudeMeters = req.AltitudeMeters > 0 ? req.AltitudeMeters : modeDef.DefaultAltitudeMeters,
            Status = string.IsNullOrWhiteSpace(req.Status) ? "Idle" : req.Status.Trim(),
            BehaviorProfileJson = $"{{\"cruisingSpeed\":{modeDef.DefaultSpeedKmh},\"sensitivity\":{modeDef.HazardSensitivity}}}",
            DefaultRouteJson = JsonSerializer.Serialize(routePts)
        };

        _db.Transports.Add(transport);
        await _db.SaveChangesAsync();
        await _simulation.UpsertAgentAsync(transport.Id);
        return Ok(transport);
    }

    [HttpPut("transports/{id:int}")]
    public async Task<IActionResult> UpdateTransport(int id, [FromBody] TransportUpsertRequest req)
    {
        var transport = await _db.Transports.FirstOrDefaultAsync(t => t.Id == id);
        if (transport is null) return NotFound();

        var callsign = req.Callsign.Trim().ToUpperInvariant();
        if (!InputValidation.IsValidCallsign(callsign))
        {
            return BadRequest(new { message = "Callsign must be 2–48 letters, numbers, hyphens, or underscores." });
        }

        if (await _db.Transports.AnyAsync(t => t.Id != id && t.Callsign.ToUpper() == callsign))
        {
            return BadRequest(new { message = "Transport callsign already exists." });
        }

        if (!await _db.Operators.AnyAsync(o => o.Id == req.OperatorId))
        {
            return BadRequest(new { message = "Specified operator does not exist." });
        }

        transport.Callsign = callsign;
        transport.RegistrationId = req.RegistrationId.Trim().ToUpperInvariant();
        transport.Type = TransportModeCatalog.NormalizeKey(req.Type);
        transport.OperatorId = req.OperatorId;
        transport.SpeedKmh = req.SpeedKmh > 0 ? req.SpeedKmh : transport.SpeedKmh;
        transport.AltitudeMeters = req.AltitudeMeters;
        if (!string.IsNullOrWhiteSpace(req.Status))
        {
            transport.Status = req.Status.Trim();
        }

        await _db.SaveChangesAsync();
        await _simulation.UpsertAgentAsync(transport.Id);
        return Ok(transport);
    }

    [HttpDelete("transports/{id:int}")]
    public async Task<IActionResult> DeleteTransport(int id)
    {
        var transport = await _db.Transports.FirstOrDefaultAsync(t => t.Id == id);
        if (transport is null) return NotFound();

        if (await _db.ShipmentLegs.AnyAsync(l => l.TransportId == id && l.Status != "Completed"))
        {
            return BadRequest(new { message = "Cannot remove transport with active shipment legs." });
        }

        _db.Transports.Remove(transport);
        await _db.SaveChangesAsync();
        _simulation.RemoveAgent(id);
        return NoContent();
    }
}
