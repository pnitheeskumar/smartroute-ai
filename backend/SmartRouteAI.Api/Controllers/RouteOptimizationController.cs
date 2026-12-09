using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartRouteAI.Api.Models;
using SmartRouteAI.Api.Services;

namespace SmartRouteAI.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class RouteOptimizationController : ControllerBase
{
    private readonly IRouteOptimizationService _optimizer;

    public RouteOptimizationController(IRouteOptimizationService optimizer)
    {
        _optimizer = optimizer;
    }

    [HttpPost("optimize")]
    public async Task<ActionResult<RouteOptimizeResponse>> Optimize([FromBody] RouteOptimizeRequest request, CancellationToken ct)
    {
        if (request.Stops is null || request.Stops.Count == 0)
        {
            return BadRequest(new { message = "At least one destination stop is required." });
        }

        var result = await _optimizer.OptimizeAsync(request, ct);
        return Ok(result);
    }
}
