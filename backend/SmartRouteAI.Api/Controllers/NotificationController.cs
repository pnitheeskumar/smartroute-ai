using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartRouteAI.Api.Data;
using SmartRouteAI.Api.Services;

namespace SmartRouteAI.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class NotificationController : ControllerBase
{
    private readonly AppDbContext _db;

    public NotificationController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet("my")]
    public async Task<IActionResult> GetMyNotifications()
    {
        var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var role = User.FindFirstValue(ClaimTypes.Role);
        if (!int.TryParse(userIdStr, out var userId)) return Unauthorized();

        var query = _db.NotificationLogs.AsNoTracking();
        if (role != "Admin")
        {
            query = query.Where(n => n.UserId == userId);
        }

        var items = await query
            .OrderByDescending(n => n.SentAt)
            .Take(50)
            .ToListAsync();

        return Ok(items.Select(n => n.ToDto()));
    }

    [HttpGet("shipment/{shipmentId:int}")]
    public async Task<IActionResult> GetForShipment(int shipmentId)
    {
        var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var role = User.FindFirstValue(ClaimTypes.Role);
        if (!int.TryParse(userIdStr, out var userId)) return Unauthorized();

        var shipment = await _db.Shipments.AsNoTracking().FirstOrDefaultAsync(s => s.Id == shipmentId);
        if (shipment is null) return NotFound();
        if (role == "Customer" && shipment.CustomerId != userId) return Forbid();

        var items = await _db.NotificationLogs
            .AsNoTracking()
            .Where(n => n.ShipmentId == shipmentId)
            .OrderByDescending(n => n.SentAt)
            .Take(30)
            .ToListAsync();

        return Ok(items.Select(n => n.ToDto()));
    }

    [HttpPatch("{id:int}/read")]
    public async Task<IActionResult> MarkRead(int id)
    {
        var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var role = User.FindFirstValue(ClaimTypes.Role);
        if (!int.TryParse(userIdStr, out var userId)) return Unauthorized();

        var item = await _db.NotificationLogs.FirstOrDefaultAsync(n => n.Id == id);
        if (item is null) return NotFound();
        if (role != "Admin" && item.UserId != userId) return Forbid();

        item.IsRead = true;
        await _db.SaveChangesAsync();
        return Ok(item.ToDto());
    }
}
