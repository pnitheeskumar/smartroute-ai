using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SmartRouteAI.Api.Data;
using SmartRouteAI.Api.Models;

namespace SmartRouteAI.Api.Services;

public sealed record OsrmUpgradeJob(
    int TransportId,
    string OriginName,
    double OriginLat,
    double OriginLng,
    string DestName,
    double DestLat,
    double DestLng,
    string Landmass
);

public interface IOsrmRouteQueue
{
    void Enqueue(OsrmUpgradeJob job);
    int PendingCount { get; }
    Task<(List<double[]> Polyline, double DistanceKm)?> FetchOrUpgradeHighResRoadAsync(
        double oLat, double oLng, double dLat, double dLng, string originName, string destName, CancellationToken ct);
}

/// <summary>
/// Throttled background road-route fetcher (1 req / 1.2s) using OSRM (overview=full&amp;geometries=geojson)
/// with Valhalla as free secondary fallback. Saves verified >=20-vertex road polylines into MSSQL CachedRoutes.
/// </summary>
public class OsrmRouteQueueService : BackgroundService, IOsrmRouteQueue
{
    private readonly IServiceProvider _services;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHttpClientFactory _httpFactory;
    private readonly IHostEnvironment _env;
    private readonly ILogger<OsrmRouteQueueService> _logger;
    private readonly ConcurrentQueue<OsrmUpgradeJob> _queue = new();
    private readonly ConcurrentDictionary<string, byte> _inFlightKeys = new();

    public OsrmRouteQueueService(
        IServiceProvider services,
        IServiceScopeFactory scopeFactory,
        IHttpClientFactory httpFactory,
        IHostEnvironment env,
        ILogger<OsrmRouteQueueService> logger)
    {
        _services = services;
        _scopeFactory = scopeFactory;
        _httpFactory = httpFactory;
        _env = env;
        _logger = logger;
    }

    public int PendingCount => _queue.Count;

    public async Task<(List<double[]> Polyline, double DistanceKm)?> FetchOrUpgradeHighResRoadAsync(
        double oLat, double oLng, double dLat, double dLng, string originName, string destName, CancellationToken ct)
    {
        if (_env.IsEnvironment("Testing")) return null;
        if (WorldCountryHubCatalog.IsNorthKorea(null, originName, oLat, oLng) ||
            WorldCountryHubCatalog.IsNorthKorea(null, destName, dLat, dLng))
        {
            return null;
        }

        var key = BuildRouteKey(oLat, oLng, dLat, dLng);
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var existing = await db.CachedRoutes.FirstOrDefaultAsync(r => r.RouteKey == key, ct);
        if (existing is not null && existing.IsVerifiedOsrm)
        {
            var cachedPts = MappingHelpers.ParsePolyline(existing.PolylineJson);
            if (cachedPts.Count >= 260) return (cachedPts, existing.DistanceKm);
        }

        var client = _httpFactory.CreateClient("osrm");
        client.Timeout = TimeSpan.FromSeconds(5);

        var (coords, distKm, noRoute) = await TryOsrmFullAsync(client, new OsrmUpgradeJob(0, originName, oLat, oLng, destName, dLat, dLng, ""), ct);
        if (coords is null && !noRoute)
        {
            (coords, distKm) = await TryValhallaFullAsync(client, new OsrmUpgradeJob(0, originName, oLat, oLng, destName, dLat, dLng, ""), ct);
        }
        if (coords is null || coords.Count < 20) return null;

        if (coords.Count > 1500)
        {
            var simplified = RouteOptimizationService.DouglasPeucker(coords, 0.00018);
            if (simplified.Count >= 20) coords = simplified;
        }

        var json = JsonSerializer.Serialize(coords);
        if (existing is not null)
        {
            existing.PolylineJson = json;
            existing.DistanceKm = distKm;
            existing.IsVerifiedOsrm = true;
        }
        else
        {
            db.CachedRoutes.Add(new CachedRoute
            {
                RouteKey = key,
                Mode = "Truck",
                OriginName = originName,
                DestName = destName,
                OriginLat = oLat,
                OriginLng = oLng,
                DestLat = dLat,
                DestLng = dLng,
                DistanceKm = distKm,
                IsVerifiedOsrm = true,
                PolylineJson = json,
                CreatedAt = DateTime.UtcNow
            });
        }
        await db.SaveChangesAsync(ct);
        return (coords, distKm);
    }

    public static string BuildRouteKey(double oLat, double oLng, double dLat, double dLng) =>
        string.Create(CultureInfo.InvariantCulture, $"TRK:{oLat:F2},{oLng:F2}->{dLat:F2},{dLng:F2}");

    public void Enqueue(OsrmUpgradeJob job)
    {
        if (WorldCountryHubCatalog.IsNorthKorea(null, job.OriginName, job.OriginLat, job.OriginLng) ||
            WorldCountryHubCatalog.IsNorthKorea(null, job.DestName, job.DestLat, job.DestLng))
        {
            return;
        }

        var d = GeoMath.HaversineKm(job.OriginLat, job.OriginLng, job.DestLat, job.DestLng);
        if (d is < 80 or > 1800) return;

        var key = BuildRouteKey(job.OriginLat, job.OriginLng, job.DestLat, job.DestLng);
        if (_inFlightKeys.TryAdd(key, 1))
        {
            _queue.Enqueue(job);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_env.IsEnvironment("Testing")) return;

        var sim = _services.GetService<TransportSimulationService>();

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (_queue.TryDequeue(out var job))
                {
                    await ProcessJobAsync(job, sim, stoppingToken);
                    // Hard rate limit: 1 request per 1.2s so OSRM / Valhalla are never throttled
                    await Task.Delay(TimeSpan.FromMilliseconds(1200), stoppingToken);
                    continue;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "OSRM background pool expansion cycle skipped cleanly.");
            }

            await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
        }
    }

    private async Task ProcessJobAsync(OsrmUpgradeJob job, TransportSimulationService? sim, CancellationToken ct)
    {
        var key = BuildRouteKey(job.OriginLat, job.OriginLng, job.DestLat, job.DestLng);
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var existing = await db.CachedRoutes.AsNoTracking().FirstOrDefaultAsync(r => r.RouteKey == key, ct);
            if (existing is not null && existing.IsVerifiedOsrm)
            {
                var cachedPts = MappingHelpers.ParsePolyline(existing.PolylineJson);
                if (cachedPts.Count >= 20 && job.TransportId > 0)
                {
                    sim?.ApplyVerifiedTruckRoute(job.TransportId, existing.OriginName, existing.DestName, cachedPts, existing.DistanceKm);
                }
                return;
            }

            var client = _httpFactory.CreateClient("osrm");
            client.Timeout = TimeSpan.FromSeconds(5);

            var (coords, distKm, noRoute) = await TryOsrmFullAsync(client, job, ct);
            if (coords is null && !noRoute)
            {
                // OSRM rate-limited / timed out: fall back to free Valhalla road router
                (coords, distKm) = await TryValhallaFullAsync(client, job, ct);
            }

            if (coords is null || coords.Count < 20)
            {
                // Re-roll another reachable city within the same landmass cluster (80-1,800 km)
                var reroll = GlobalGeoDataCatalog.PickReachableCity(job.OriginLat, job.OriginLng, job.Landmass, Random.Shared, 80, 1800);
                if (reroll is not null)
                {
                    Enqueue(job with
                    {
                        DestName = reroll.DisplayName,
                        DestLat = reroll.Lat,
                        DestLng = reroll.Lng
                    });
                }
                return;
            }

            if (coords.Count > 1500)
            {
                var simplified = RouteOptimizationService.DouglasPeucker(coords, 0.00012);
                if (simplified.Count >= 20) coords = simplified;
            }

            if (existing is null)
            {
                db.CachedRoutes.Add(new CachedRoute
                {
                    RouteKey = key,
                    Mode = "Truck",
                    OriginName = job.OriginName,
                    DestName = job.DestName,
                    OriginLat = job.OriginLat,
                    OriginLng = job.OriginLng,
                    DestLat = job.DestLat,
                    DestLng = job.DestLng,
                    DistanceKm = distKm,
                    IsVerifiedOsrm = true,
                    PolylineJson = JsonSerializer.Serialize(coords),
                    CreatedAt = DateTime.UtcNow
                });
                await db.SaveChangesAsync(ct);
            }

            sim?.RegisterVerifiedRoadRoute(job.OriginName, job.DestName, coords, distKm);
            if (job.TransportId > 0)
            {
                sim?.ApplyVerifiedTruckRoute(job.TransportId, job.OriginName, job.DestName, coords, distKm);
            }
        }
        finally
        {
            _inFlightKeys.TryRemove(key, out _);
        }
    }

    private static async Task<(List<double[]>? Coords, double DistKm, bool NoRoute)> TryOsrmFullAsync(
        HttpClient client, OsrmUpgradeJob job, CancellationToken ct)
    {
        try
        {
            var url = string.Create(
                CultureInfo.InvariantCulture,
                $"https://router.project-osrm.org/route/v1/driving/{job.OriginLng:F5},{job.OriginLat:F5};{job.DestLng:F5},{job.DestLat:F5}?overview=full&geometries=geojson");

            using var resp = await client.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode) return (null, 0, false);

            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            var root = doc.RootElement;
            var code = root.TryGetProperty("code", out var cProp) ? cProp.GetString() : null;
            if (string.Equals(code, "NoRoute", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(code, "NoSegment", StringComparison.OrdinalIgnoreCase))
            {
                return (null, 0, true);
            }
            if (!string.Equals(code, "Ok", StringComparison.OrdinalIgnoreCase)) return (null, 0, false);

            if (!root.TryGetProperty("routes", out var routesEl) || routesEl.GetArrayLength() == 0) return (null, 0, true);
            var first = routesEl[0];
            var distKm = first.TryGetProperty("distance", out var dProp) ? Math.Round(dProp.GetDouble() / 1000.0, 2) : 120.0;
            var coords = new List<double[]>();
            if (first.TryGetProperty("geometry", out var geom) && geom.TryGetProperty("coordinates", out var arr))
            {
                foreach (var pt in arr.EnumerateArray())
                {
                    if (pt.GetArrayLength() >= 2)
                    {
                        coords.Add([Math.Round(pt[0].GetDouble(), 5), Math.Round(pt[1].GetDouble(), 5)]);
                    }
                }
            }
            return (coords, distKm, false);
        }
        catch
        {
            return (null, 0, false);
        }
    }

    private static async Task<(List<double[]>? Coords, double DistKm)> TryValhallaFullAsync(
        HttpClient client, OsrmUpgradeJob job, CancellationToken ct)
    {
        try
        {
            var body = JsonSerializer.Serialize(new
            {
                locations = new[]
                {
                    new { lat = job.OriginLat, lon = job.OriginLng },
                    new { lat = job.DestLat, lon = job.DestLng }
                },
                costing = "auto",
                costing_options = new { auto = new { use_ferry = 0 } },
                directions_options = new { units = "km" }
            });
            using var content = new StringContent(body, Encoding.UTF8, "application/json");
            using var resp = await client.PostAsync("https://valhalla1.openstreetmap.de/route", content, ct);
            if (!resp.IsSuccessStatusCode) return (null, 0);

            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            if (!doc.RootElement.TryGetProperty("trip", out var trip) ||
                !trip.TryGetProperty("legs", out var legs) ||
                legs.GetArrayLength() == 0)
            {
                return (null, 0);
            }

            var shape = legs[0].GetProperty("shape").GetString();
            if (string.IsNullOrWhiteSpace(shape)) return (null, 0);

            var coords = RouteOptimizationService.DecodePolyline6(shape);
            var summaryKm = trip.TryGetProperty("summary", out var sEl) && sEl.TryGetProperty("length", out var lenEl)
                ? Math.Round(lenEl.GetDouble(), 2)
                : Math.Round(GeoMath.HaversineKm(job.OriginLat, job.OriginLng, job.DestLat, job.DestLng), 2);
            return (coords, summaryKm);
        }
        catch
        {
            return (null, 0);
        }
    }
}
