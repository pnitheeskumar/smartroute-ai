using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartRouteAI.Api.Models;
using SmartRouteAI.Api.Services;

namespace SmartRouteAI.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class SimulationController : ControllerBase
{
    private readonly ISimulationCoordinator _simulation;

    public SimulationController(ISimulationCoordinator simulation)
    {
        _simulation = simulation;
    }

    [HttpGet("state")]
    public ActionResult<SimulationStateDto> GetState() => Ok(_simulation.GetState());

    [AllowAnonymous]
    [HttpGet("hubs")]
    public ActionResult<IReadOnlyList<GlobalHubDefinition>> GetHubs() => Ok(TransportModeCatalog.GlobalHubs);

    [HttpGet("stats")]
    public ActionResult<FleetStatsDto> GetStats() => Ok(_simulation.GetFleetStats());

    [HttpGet("telemetry")]
    public ActionResult<List<TransportTelemetryDto>> GetTelemetry() => Ok(_simulation.GetCurrentTelemetry());

    [HttpGet("telemetry/{id:int}")]
    [HttpGet("/api/transports/{id:int}")]
    public async Task<ActionResult<TransportTelemetryDto>> GetTelemetryById(int id, CancellationToken ct)
    {
        var item = await _simulation.GetByIdTelemetryEnrichedAsync(id, ct);
        return item is null ? NotFound() : Ok(item);
    }

    [HttpGet("frame")]
    public ActionResult<TelemetryFrameDto> GetFrame(
        [FromQuery] double? west,
        [FromQuery] double? south,
        [FromQuery] double? east,
        [FromQuery] double? north,
        [FromQuery] double? zoom,
        [FromQuery] string? mode,
        [FromQuery] int? selectedId)
    {
        ViewportSubscription? sub = (west.HasValue && south.HasValue && east.HasValue && north.HasValue)
            ? new ViewportSubscription(
                west.Value, south.Value, east.Value, north.Value,
                zoom ?? 1.45,
                string.IsNullOrWhiteSpace(mode) ? "All" : mode,
                selectedId)
            : null;
        return Ok(_simulation.GetTelemetryFrame(sub));
    }

    [HttpGet("compact-frame")]
    public IActionResult GetCompactFrame() => Ok(_simulation.GetCompactTelemetryPayload());

    [HttpGet("search")]
    public ActionResult<List<TransportTelemetryDto>> SearchFleet(
        [FromQuery] string? q,
        [FromQuery] string? mode,
        [FromQuery] int limit = 50)
    {
        return Ok(_simulation.SearchFleet(q, mode, limit));
    }

    [HttpPost("start")]
    [Authorize(Roles = "Admin")]
    public IActionResult Start()
    {
        _simulation.Start();
        return Ok(_simulation.GetState());
    }

    [HttpPost("pause")]
    [Authorize(Roles = "Admin")]
    public IActionResult Pause()
    {
        _simulation.Pause();
        return Ok(_simulation.GetState());
    }

    [HttpPost("reset")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Reset(CancellationToken ct)
    {
        await _simulation.ResetAsync(ct);
        return Ok(_simulation.GetState());
    }

    [HttpPost("speed")]
    [Authorize(Roles = "Admin")]
    public IActionResult SetSpeed([FromBody] SimulationSpeedRequest req)
    {
        if (req.Multiplier is not (1 or 5 or 20 or 50))
        {
            return BadRequest(new { message = "Speed multiplier must be 1, 5, 20, or 50." });
        }
        _simulation.SetSpeedMultiplier(req.Multiplier);
        return Ok(_simulation.GetState());
    }

    [HttpPost("chaos-zone")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<ChaosZoneDto>> AddChaosZone([FromBody] CreateChaosZoneRequest req, CancellationToken ct)
    {
        var created = await _simulation.AddChaosZoneAsync(req, ct);
        return Ok(created);
    }

    [HttpDelete("chaos-zone/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> RemoveChaosZone(int id, CancellationToken ct)
    {
        var removed = await _simulation.RemoveChaosZoneAsync(id, ct);
        return removed ? NoContent() : NotFound();
    }
}
