using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using SmartRouteAI.Api.Data;
using SmartRouteAI.Api.Hubs;
using SmartRouteAI.Api.ML;
using SmartRouteAI.Api.Models;

namespace SmartRouteAI.Api.Services;

public record SimulatedOperatorView(
    OperatorSummaryDto Operator,
    int TransportId,
    string Callsign,
    string TransportType,
    string AgentStatus,
    bool IsPersistent);

public interface ISimulationCoordinator
{
    SimulationStateDto GetState();
    List<TransportTelemetryDto> GetCurrentTelemetry();
    TransportTelemetryDto? GetByIdTelemetry(int id);
    Task<TransportTelemetryDto?> GetByIdTelemetryEnrichedAsync(int id, CancellationToken ct = default);
    FleetStatsDto GetFleetStats();
    TelemetryFrameDto GetTelemetryFrame(ViewportSubscription? sub = null);
    object GetCompactTelemetryPayload();
    List<TransportTelemetryDto> SearchFleet(string? query, string? mode = null, int limit = 50);
    void SetConnectionViewport(string connectionId, ViewportSubscription sub);
    void RemoveConnectionViewport(string connectionId);
    void Start();
    void Pause();
    void SetSpeedMultiplier(int multiplier);
    Task ResetAsync(CancellationToken ct = default);
    Task<ChaosZoneDto> AddChaosZoneAsync(CreateChaosZoneRequest req, CancellationToken ct = default);
    Task<bool> RemoveChaosZoneAsync(int id, CancellationToken ct = default);
    Task ReloadFromDatabaseAsync(CancellationToken ct = default);
    Task UpsertAgentAsync(int transportId, CancellationToken ct = default);
    void RemoveAgent(int transportId);
    IReadOnlyList<DelayPredictionDto> GetLivePredictionsSample(int maxCount = 250);
    int GetActiveDynamicIncidentCount();
    IReadOnlyList<SimulatedOperatorView> GetActiveFleetOperators();
}

internal sealed class AgentRuntime
{
    public int TransportId { get; set; }
    public bool IsPersistent { get; set; } = true;
    public bool IsRoadVerified { get; set; } = true;
    public bool IsWaterVerified { get; set; } = true;
    public bool IsHighResRoad { get; set; }
    public int RouteEpoch { get; set; } = 1;
    public string Callsign { get; set; } = string.Empty;
    public string RegistrationId { get; set; } = string.Empty;
    public string Type { get; set; } = "Truck";
    public string Landmass { get; set; } = "Global";
    public OperatorSummaryDto? Operator { get; set; }
    public double Lat { get; set; }
    public double Lng { get; set; }
    public double Heading { get; set; }
    public double BaseCruisingSpeedKmh { get; set; }
    public double CurrentSpeedKmh { get; set; }
    public double AltitudeMeters { get; set; }
    public double CruiseAltitudeMeters { get; set; }
    public string Status { get; set; } = "EnRoute";
    public double HazardSensitivity { get; set; } = 0.75;

    public int? ActiveLegId { get; set; }
    public int? ActiveShipmentId { get; set; }
    public string? ActiveTrackingId { get; set; }
    public string? OriginName { get; set; }
    public string? DestinationName { get; set; }
    public int? CustomerId { get; set; }
    public string? CustomerEmail { get; set; }
    public double CargoWeightKg { get; set; } = 500;

    public List<double[]> ActivePath { get; set; } = [];
    public List<double[]>? AlternativePath { get; set; }
    public int SegmentIndex { get; set; }
    public double SegmentFraction { get; set; }
    public bool ForwardDirection { get; set; } = true;
    public double TotalPathDistanceKm { get; set; }
    public DelayPredictionDto? LatestPrediction { get; set; }
    public int? LastAlertedChaosZoneId { get; set; }
    public string? ActiveHazardType { get; set; }
    public string? ActiveHazardReason { get; set; }
    public double ActiveHazardSeverity { get; set; }
    public long IncidentExpiresAtTick { get; set; }
    public long LastIncidentClearedTick { get; set; } = -100;
    public long GridCellKey { get; set; }
}

internal sealed record FleetSnapshot(
    Dictionary<long, List<AgentRuntime>> Grid,
    List<FleetClusterDto> Clusters,
    FleetStatsDto Stats,
    List<AgentRuntime> PersistentAgents,
    List<AgentRuntime> AirAndSeaAgents,
    List<AgentRuntime> DelayedAgents
);

public class TransportSimulationService : BackgroundService, ISimulationCoordinator
{
    private const double GridCellDeg = 3.0;
    private static readonly (string Mode, int Quota)[] DynamicIncidentQuotas =
    [
        ("Truck", 10),
        ("Flight", 5),
        ("Ship", 3)
    ];

    private static readonly (string Type, string Reason)[] TruckHazards =
    [
        ("TrafficJam", "Heavy metro highway gridlock & toll lane bottleneck"),
        ("Landslide", "Mountain corridor slope landslide reducing corridor to single lane"),
        ("Flood", "Flash floodwater inundation across highway expressway"),
        ("RoadBlock", "Emergency bridge closure forcing regional freight detour"),
        ("Accident", "Multi-vehicle highway collision causing traffic diversion")
    ];

    private static readonly (string Type, string Reason)[] FlightHazards =
    [
        ("Storm", "Severe convective thunderstorm cell forcing airway deviation"),
        ("AirspaceHold", "ATC arrival separation hold & terminal airspace congestion"),
        ("Turbulence", "Strong jet-stream clear-air turbulence requiring altitude shift"),
        ("Icing", "Upper-air wing icing advisory prompting flight-level reroute")
    ];

    private static readonly (string Type, string Reason)[] ShipHazards =
    [
        ("Storm", "Open-ocean cyclone swell & gale crosswinds reducing knot speed"),
        ("Flood", "Coastal storm surge & estuary tidal restriction"),
        ("PortHold", "Deepwater berth congestion & pilotage queue hold"),
        ("CanalDelay", "International strait convoy traffic transit delay")
    ];

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IDelayPredictionService _delayService;
    private readonly IOsrmRouteQueue _osrmQueue;
    private readonly IHubContext<TrackingHub> _hubContext;
    private readonly ILogger<TransportSimulationService> _logger;

    private readonly ConcurrentDictionary<int, AgentRuntime> _agents = new();
    private readonly ConcurrentDictionary<string, ViewportSubscription> _connectionViewports = new();
    private readonly object _stateLock = new();
    private List<VerifiedRoadPoolEntry> _verifiedRoadPool = [];
    private List<ChaosZoneDto> _chaosZones = [];
    private volatile FleetSnapshot _snapshot = new(
        [],
        [],
        new FleetStatsDto(0, 0, 0, 0, 0, [], [], []),
        [],
        [],
        []);
    private bool _isRunning = true;
    private int _timeMultiplier = 1;
    private long _tickCount;
    private bool _initialized;

    public TransportSimulationService(
        IServiceScopeFactory scopeFactory,
        IDelayPredictionService delayService,
        IOsrmRouteQueue osrmQueue,
        IHubContext<TrackingHub> hubContext,
        ILogger<TransportSimulationService> logger)
    {
        _scopeFactory = scopeFactory;
        _delayService = delayService;
        _osrmQueue = osrmQueue;
        _hubContext = hubContext;
        _logger = logger;
    }

    public SimulationStateDto GetState()
    {
        lock (_stateLock)
        {
            return new SimulationStateDto(_isRunning, _timeMultiplier, _tickCount, [.. _chaosZones]);
        }
    }

    public List<TransportTelemetryDto> GetCurrentTelemetry() => GetTelemetryInternal(includeRoutes: true);

    public TransportTelemetryDto? GetByIdTelemetry(int id)
    {
        if (!_agents.TryGetValue(id, out var agent)) return null;
        return ToTelemetryDto(agent, includeRoutes: true);
    }

    public async Task<TransportTelemetryDto?> GetByIdTelemetryEnrichedAsync(int id, CancellationToken ct = default)
    {
        if (!_agents.TryGetValue(id, out var agent)) return null;

        // Lazily upgrade coarse cached highway polyline to high-resolution road curves (~18m) when inspected
        if (agent.Type == "Truck" &&
            agent.IsRoadVerified &&
            !agent.IsHighResRoad &&
            !agent.ActiveLegId.HasValue &&
            agent.ActivePath.Count is >= 4 and < 260 &&
            agent.TotalPathDistanceKm > 60)
        {
            try
            {
                var p0 = agent.ActivePath[0];
                var pN = agent.ActivePath[^1];
                var upgraded = await _osrmQueue.FetchOrUpgradeHighResRoadAsync(
                    p0[1], p0[0], pN[1], pN[0],
                    agent.OriginName ?? "Origin",
                    agent.DestinationName ?? "Destination",
                    ct);
                if (upgraded is not null && upgraded.Value.Polyline.Count >= 260)
                {
                    ApplyVerifiedTruckRoute(
                        id,
                        agent.OriginName ?? "Origin",
                        agent.DestinationName ?? "Destination",
                        upgraded.Value.Polyline,
                        upgraded.Value.DistanceKm,
                        preserveDirection: true);
                }
                else
                {
                    agent.IsHighResRoad = true;
                }
            }
            catch
            {
                agent.IsHighResRoad = true;
            }
        }

        return ToTelemetryDto(agent, includeRoutes: true);
    }

    public FleetStatsDto GetFleetStats() => _snapshot.Stats;

    public int GetActiveDynamicIncidentCount() =>
        _agents.Values.Count(a => !string.IsNullOrWhiteSpace(a.ActiveHazardType));

    public IReadOnlyList<SimulatedOperatorView> GetActiveFleetOperators() =>
        _agents.Values
            .Where(a => a.Operator is not null)
            .OrderByDescending(a => a.IsPersistent)
            .ThenBy(a => a.TransportId)
            .Select(a => new SimulatedOperatorView(
                a.Operator!,
                a.TransportId,
                a.Callsign,
                a.Type,
                a.Status,
                a.IsPersistent))
            .ToList();

    public IReadOnlyList<DelayPredictionDto> GetLivePredictionsSample(int maxCount = 250) =>
        _agents.Values
            .Where(a => a.LatestPrediction is not null)
            .OrderByDescending(a => a.ActiveHazardType is not null)
            .ThenByDescending(a => a.IsPersistent)
            .Take(maxCount)
            .Select(a => a.LatestPrediction!)
            .ToList();

    public void SetConnectionViewport(string connectionId, ViewportSubscription sub)
    {
        _connectionViewports[connectionId] = sub;
    }

    public void RemoveConnectionViewport(string connectionId)
    {
        _connectionViewports.TryRemove(connectionId, out _);
    }

    public List<TransportTelemetryDto> SearchFleet(string? query, string? mode = null, int limit = 50)
    {
        var q = query?.Trim() ?? string.Empty;
        var hasQ = q.Length > 0;
        var hasMode = !string.IsNullOrWhiteSpace(mode) && !mode.Equals("All", StringComparison.OrdinalIgnoreCase);
        var cap = Math.Clamp(limit, 1, 500);

        var matches = new List<TransportTelemetryDto>(cap);

        // Prioritize DB/persistent agents & air/sea units first so flagship results rank on top
        foreach (var a in _snapshot.PersistentAgents)
        {
            if (matches.Count >= cap) return matches;
            if (MatchesQuery(a, q, hasQ, mode, hasMode)) matches.Add(ToTelemetryDto(a, includeRoutes: false));
        }

        foreach (var a in _agents.Values)
        {
            if (matches.Count >= cap) break;
            if (a.IsPersistent) continue;
            if (MatchesQuery(a, q, hasQ, mode, hasMode)) matches.Add(ToTelemetryDto(a, includeRoutes: false));
        }

        return matches;
    }

    public TelemetryFrameDto GetTelemetryFrame(ViewportSubscription? sub = null)
    {
        var snap = _snapshot;
        var modeFilter = sub?.ModeFilter ?? "All";
        var hasModeFilter = !string.IsNullOrWhiteSpace(modeFilter) && !modeFilter.Equals("All", StringComparison.OrdinalIgnoreCase);
        var delayedFilter = modeFilter.Equals("Delayed", StringComparison.OrdinalIgnoreCase);
        var zoom = sub?.Zoom ?? 1.45;

        var selectedIds = new HashSet<int>();
        var list = new List<TransportTelemetryDto>(520);

        void TryAdd(AgentRuntime a, bool ignoreModeFilter = false)
        {
            if (!selectedIds.Add(a.TransportId)) return;
            if (!ignoreModeFilter && hasModeFilter)
            {
                if (delayedFilter)
                {
                    if (a.Status is not ("Delayed" or "Rerouting")) return;
                }
                else if (!a.Type.Equals(modeFilter, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }
            list.Add(ToTelemetryDto(a, includeRoutes: false));
        }

        // 1. Always preserve selected/followed unit
        if (sub?.SelectedId is int selId && _agents.TryGetValue(selId, out var selAgent))
        {
            TryAdd(selAgent, ignoreModeFilter: true);
        }

        // 2. Always include DB/Shipment/Driver units (~18-40)
        foreach (var a in snap.PersistentAgents)
        {
            if (list.Count >= 120) break;
            TryAdd(a);
        }

        // 3. Always include disrupted vehicles up to cap
        var disruptedSample = new List<TransportTelemetryDto>(40);
        foreach (var a in snap.DelayedAgents)
        {
            if (disruptedSample.Count < 35) disruptedSample.Add(ToTelemetryDto(a, includeRoutes: false));
            if (list.Count < 220) TryAdd(a);
        }

        if (zoom < 5.5 || sub is null)
        {
            // World Overview: stream Flights + Ships globally while Trucks are summarized cleanly by Clusters
            foreach (var a in snap.AirAndSeaAgents)
            {
                if (list.Count >= 620) break;
                TryAdd(a);
            }
        }
        else
        {
            // Zoomed Viewport: query only Spatial Grid cells intersecting the camera bounding box
            var minCellLat = (int)Math.Floor((Math.Clamp(sub.South - 2.0, -89.9, 89.9) + 90.0) / GridCellDeg);
            var maxCellLat = (int)Math.Floor((Math.Clamp(sub.North + 2.0, -89.9, 89.9) + 90.0) / GridCellDeg);
            var minCellLng = (int)Math.Floor((Math.Clamp(sub.West - 3.0, -179.9, 179.9) + 180.0) / GridCellDeg);
            var maxCellLng = (int)Math.Floor((Math.Clamp(sub.East + 3.0, -179.9, 179.9) + 180.0) / GridCellDeg);

            for (var cLat = minCellLat; cLat <= maxCellLat && list.Count < 620; cLat++)
            {
                for (var cLng = minCellLng; cLng <= maxCellLng && list.Count < 620; cLng++)
                {
                    var key = EncodeGridKey(cLat, cLng);
                    if (!snap.Grid.TryGetValue(key, out var cellAgents)) continue;
                    foreach (var a in cellAgents)
                    {
                        if (a.Lat < sub.South - 1.5 || a.Lat > sub.North + 1.5 || a.Lng < sub.West - 2.5 || a.Lng > sub.East + 2.5)
                        {
                            continue;
                        }
                        TryAdd(a);
                        if (list.Count >= 620) break;
                    }
                }
            }
        }

        return new TelemetryFrameDto(
            snap.Stats,
            snap.Clusters,
            list,
            disruptedSample);
    }

    private List<TransportTelemetryDto> GetTelemetryInternal(bool includeRoutes)
    {
        // Safe HTTP snapshot: DB-persistent units + Flights/Ships (avoids 28 MB JSON blowup at 63k fleet scale)
        var list = new List<TransportTelemetryDto>(550);
        var seen = new HashSet<int>();
        foreach (var a in _snapshot.PersistentAgents)
        {
            if (seen.Add(a.TransportId)) list.Add(ToTelemetryDto(a, includeRoutes));
        }
        foreach (var a in _snapshot.AirAndSeaAgents)
        {
            if (list.Count >= 550) break;
            if (seen.Add(a.TransportId)) list.Add(ToTelemetryDto(a, includeRoutes));
        }
        if (list.Count == 0 && _agents.Count > 0)
        {
            foreach (var a in _agents.Values.Take(200))
            {
                list.Add(ToTelemetryDto(a, includeRoutes));
            }
        }
        return list;
    }

    private static bool MatchesQuery(AgentRuntime a, string q, bool hasQ, string? mode, bool hasMode)
    {
        if (hasMode)
        {
            if (mode!.Equals("Delayed", StringComparison.OrdinalIgnoreCase))
            {
                if (a.Status is not ("Delayed" or "Rerouting")) return false;
            }
            else if (!a.Type.Equals(mode, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }
        if (!hasQ) return true;
        return a.Callsign.Contains(q, StringComparison.OrdinalIgnoreCase)
            || a.RegistrationId.Contains(q, StringComparison.OrdinalIgnoreCase)
            || (a.OriginName?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
            || (a.DestinationName?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
            || (a.ActiveTrackingId?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
            || (a.ActiveHazardType?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
            || (a.ActiveHazardReason?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
            || (a.Operator?.FullName.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false);
    }

    public void Start()
    {
        lock (_stateLock) _isRunning = true;
    }

    public void Pause()
    {
        lock (_stateLock) _isRunning = false;
    }

    public void SetSpeedMultiplier(int multiplier)
    {
        var allowed = multiplier is 1 or 5 or 20 or 50 ? multiplier : 1;
        lock (_stateLock) _timeMultiplier = allowed;
    }

    public async Task ResetAsync(CancellationToken ct = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var zones = await db.ChaosZones.Where(z => z.IsActive).ToListAsync(ct);
        foreach (var z in zones) z.IsActive = false;

        var transports = await db.Transports.ToListAsync(ct);
        foreach (var t in transports)
        {
            var pts = MappingHelpers.ParsePolyline(t.DefaultRouteJson);
            if (pts.Count > 0)
            {
                t.CurrentLng = pts[0][0];
                t.CurrentLat = pts[0][1];
            }
            t.Status = "EnRoute";
        }

        await db.SaveChangesAsync(ct);
        await ReloadFromDatabaseAsync(ct);
        await _hubContext.Clients.All.SendAsync("ReceiveChaosZones", GetState().ActiveChaosZones, ct);
        await BroadcastTelemetryAsync(ct);
    }

    public async Task<ChaosZoneDto> AddChaosZoneAsync(CreateChaosZoneRequest req, CancellationToken ct = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var zone = new ChaosZone
        {
            Type = req.Type is "Storm" or "TrafficJam" ? req.Type : "Storm",
            CenterLat = Math.Round(req.CenterLat, 5),
            CenterLng = Math.Round(req.CenterLng, 5),
            RadiusKm = Math.Clamp(req.RadiusKm, 25, 1200),
            Severity = Math.Clamp(req.Severity, 0.15, 1.0),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        db.ChaosZones.Add(zone);
        await db.SaveChangesAsync(ct);

        var dto = new ChaosZoneDto(zone.Id, zone.Type, zone.CenterLat, zone.CenterLng, zone.RadiusKm, zone.Severity, zone.IsActive, zone.CreatedAt);
        lock (_stateLock)
        {
            _chaosZones.Add(dto);
        }

        await _hubContext.Clients.All.SendAsync("ReceiveChaosZones", GetState().ActiveChaosZones, ct);
        return dto;
    }

    public async Task<bool> RemoveChaosZoneAsync(int id, CancellationToken ct = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var zone = await db.ChaosZones.FirstOrDefaultAsync(z => z.Id == id, ct);
        if (zone is null) return false;

        zone.IsActive = false;
        await db.SaveChangesAsync(ct);

        lock (_stateLock)
        {
            _chaosZones.RemoveAll(z => z.Id == id);
        }

        await _hubContext.Clients.All.SendAsync("ReceiveChaosZones", GetState().ActiveChaosZones, ct);
        return true;
    }

    public async Task ReloadFromDatabaseAsync(CancellationToken ct = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var transports = await db.Transports
            .AsNoTracking()
            .Include(t => t.Operator)
            .ToListAsync(ct);

        var activeLegs = await db.ShipmentLegs
            .AsNoTracking()
            .Include(l => l.Shipment)
            .ThenInclude(s => s!.Customer)
            .Where(l => l.Status == "EnRoute" || l.Status == "Delayed")
            .ToListAsync(ct);

        var predictions = await db.DelayPredictions
            .AsNoTracking()
            .OrderByDescending(p => p.CalculatedAt)
            .ToListAsync(ct);

        var activeZones = await db.ChaosZones
            .AsNoTracking()
            .Where(z => z.IsActive)
            .Select(z => new ChaosZoneDto(z.Id, z.Type, z.CenterLat, z.CenterLng, z.RadiusKm, z.Severity, z.IsActive, z.CreatedAt))
            .ToListAsync(ct);

        var corridors = await db.RouteCorridors.AsNoTracking().ToListAsync(ct);

        Dictionary<string, CachedRoute>? cachedRoutes = null;
        try
        {
            var rows = await db.CachedRoutes
                .AsNoTracking()
                .Where(r => r.IsVerifiedOsrm)
                .ToListAsync(ct);
            cachedRoutes = new Dictionary<string, CachedRoute>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in rows) cachedRoutes.TryAdd(r.RouteKey, r);
        }
        catch
        {
            cachedRoutes = null;
        }

        lock (_stateLock)
        {
            _chaosZones = activeZones;
        }

        _agents.Clear();
        foreach (var t in transports)
        {
            _agents[t.Id] = BuildAgentRuntime(t, activeLegs, predictions, corridors);
        }

        // Populate 250 Trucks (strictly OSRM/Valhalla >=20-pt verified roads) + 50 Flights (>=80 SLERP pts) + 20 Ships (MARNET sea cache)
        var pool = new List<VerifiedRoadPoolEntry>(1200);
        var generated = ScaleFleetGenerator.BuildRemainingGlobalFleet(
            _agents.Values.ToList(),
            _delayService,
            cachedRoutes,
            job => _osrmQueue.Enqueue(job),
            pool);
        lock (_stateLock)
        {
            _verifiedRoadPool = pool;
        }
        foreach (var g in generated)
        {
            _agents[g.TransportId] = g;
        }

        // Seed bounded dynamic agent hazards immediately (random 10 Trucks, 5 Flights, 3 Ships)
        long currentTick;
        lock (_stateLock) currentTick = _tickCount;
        await ReconcileDynamicIncidentsAsync(currentTick, null, initialSeed: true, ct);

        RebuildSnapshotAndGrid();
        _initialized = true;
    }

    public async Task UpsertAgentAsync(int transportId, CancellationToken ct = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var transport = await db.Transports
            .AsNoTracking()
            .Include(t => t.Operator)
            .FirstOrDefaultAsync(t => t.Id == transportId, ct);

        if (transport is null)
        {
            _agents.TryRemove(transportId, out _);
            RebuildSnapshotAndGrid();
            return;
        }

        var activeLegs = await db.ShipmentLegs
            .AsNoTracking()
            .Include(l => l.Shipment).ThenInclude(s => s!.Customer)
            .Where(l => l.TransportId == transportId && l.Status != "Completed")
            .ToListAsync(ct);

        var predictions = await db.DelayPredictions
            .AsNoTracking()
            .Where(p => p.TransportId == transportId)
            .OrderByDescending(p => p.CalculatedAt)
            .Take(3)
            .ToListAsync(ct);

        var corridors = await db.RouteCorridors.AsNoTracking().ToListAsync(ct);
        _agents[transport.Id] = BuildAgentRuntime(transport, activeLegs, predictions, corridors);
        RebuildSnapshotAndGrid();

        await BroadcastTelemetryAsync(ct);
    }

    public void RemoveAgent(int transportId)
    {
        _agents.TryRemove(transportId, out _);
        RebuildSnapshotAndGrid();
    }

    private AgentRuntime BuildAgentRuntime(
        Transport t,
        List<ShipmentLeg> activeLegs,
        List<DelayPrediction> predictions,
        List<RouteCorridor> corridors)
    {
        var leg = activeLegs.FirstOrDefault(l => l.TransportId == t.Id);
        var defaultPts = MappingHelpers.ParsePolyline(t.DefaultRouteJson);
        var legPts = leg is not null ? MappingHelpers.ParsePolyline(leg.RoutePolylineJson) : [];
        var path = legPts.Count >= 2 ? legPts : defaultPts;

        var modeDef = TransportModeCatalog.Resolve(t.Type);
        var (cruisingSpeed, sensitivity) = ParseBehavior(
            t.BehaviorProfileJson,
            t.SpeedKmh > 0 ? t.SpeedKmh : modeDef.DefaultSpeedKmh,
            modeDef.HazardSensitivity);
        var (originLabel, destLabel) = ResolveRouteEndpoints(leg, path, corridors);
        var totalDistKm = CalculatePolylineDistance(path);

        var latestPred = predictions.FirstOrDefault(p => p.TransportId == t.Id).ToDto()
            ?? _delayService.Predict(new PredictDelayRequest(
                ShipmentId: leg?.ShipmentId,
                TransportId: t.Id,
                TransportType: modeDef.Key,
                DistanceKm: Math.Max(40, totalDistKm),
                TrafficOrCongestionIndex: 0.22,
                WeatherSeverity: 0.14,
                CargoWeightKg: leg?.Shipment?.WeightKg ?? 450,
                TimeOfDayHour: DateTime.UtcNow.Hour,
                StopsRemaining: leg is not null ? 1 : 2,
                OperatorExperienceYears: t.Operator?.ExperienceYears ?? 8));

        return new AgentRuntime
        {
            TransportId = t.Id,
            IsPersistent = true,
            IsRoadVerified = modeDef.Key != "Truck" || path.Count >= 6,
            IsWaterVerified = modeDef.Key != "Ship" || path.Count >= 6,
            Callsign = t.Callsign,
            RegistrationId = t.RegistrationId,
            Type = modeDef.Key,
            Operator = t.Operator.ToDto(),
            Lat = t.CurrentLat,
            Lng = t.CurrentLng,
            Heading = t.Heading,
            BaseCruisingSpeedKmh = cruisingSpeed,
            CurrentSpeedKmh = t.SpeedKmh > 0 ? t.SpeedKmh : cruisingSpeed,
            AltitudeMeters = t.AltitudeMeters > 0 ? t.AltitudeMeters : modeDef.DefaultAltitudeMeters,
            Status = t.Status,
            HazardSensitivity = sensitivity,
            ActiveLegId = leg?.Id,
            ActiveShipmentId = leg?.ShipmentId,
            ActiveTrackingId = leg?.Shipment?.TrackingId,
            OriginName = originLabel,
            DestinationName = destLabel,
            CustomerId = leg?.Shipment?.CustomerId,
            CustomerEmail = leg?.Shipment?.Customer?.Email,
            CargoWeightKg = leg?.Shipment?.WeightKg ?? 450,
            ActivePath = path,
            AlternativePath = leg is not null ? MappingHelpers.ParsePolyline(leg.AlternativeRouteJson) : null,
            SegmentIndex = FindClosestSegmentIndex(path, t.CurrentLat, t.CurrentLng),
            TotalPathDistanceKm = totalDistKm,
            LatestPrediction = latestPred
        };
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Schema migration & seeding already ran before Kestrel started hosted services
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!_initialized)
                {
                    await ReloadFromDatabaseAsync(stoppingToken);
                }

                bool running;
                int multiplier;
                List<ChaosZoneDto> zones;
                long tick;

                lock (_stateLock)
                {
                    running = _isRunning;
                    multiplier = _timeMultiplier;
                    zones = [.. _chaosZones];
                    tick = running ? ++_tickCount : _tickCount;
                }

                if (running && _agents.Count > 0)
                {
                    await StepSimulationAsync(multiplier, zones, tick, stoppingToken);

                    if (tick % 2 == 0)
                    {
                        await BroadcastTelemetryAsync(stoppingToken);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in TransportSimulationService loop.");
            }

            await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
        }
    }

    public void RegisterVerifiedRoadRoute(string originName, string destName, List<double[]> polyline, double distKm)
    {
        if (!GeoMath.IsValidRouteGeometry(polyline, 20)) return;
        var entry = new VerifiedRoadPoolEntry(
            originName,
            destName,
            distKm > 5 ? distKm : CalculatePolylineDistance(polyline),
            GlobalGeoDataCatalog.InferLandmass(polyline[0][1], polyline[0][0]),
            polyline);
        lock (_stateLock)
        {
            if (_verifiedRoadPool.Count < 4000) _verifiedRoadPool.Add(entry);
        }
    }

    public void ApplyVerifiedTruckRoute(
        int transportId,
        string originName,
        string destName,
        List<double[]> polyline,
        double distKm,
        bool preserveDirection = false)
    {
        if (!GeoMath.IsValidRouteGeometry(polyline, 20) || !_agents.TryGetValue(transportId, out var agent)) return;
        if (agent.Type != "Truck" || agent.ActiveLegId.HasValue) return;

        var progress = agent.ActivePath.Count > 1
            ? Math.Clamp((agent.SegmentIndex + agent.SegmentFraction) / Math.Max(1, agent.ActivePath.Count - 1), 0.02, 0.95)
            : 0.1;

        var scaledFloat = progress * (polyline.Count - 1);
        var scaledIdx = Math.Clamp((int)Math.Floor(scaledFloat), 0, polyline.Count - 2);
        var frac = Math.Clamp(scaledFloat - scaledIdx, 0.0, 0.99);
        var forward = preserveDirection ? agent.ForwardDirection : true;

        var p1 = forward ? polyline[scaledIdx] : polyline[scaledIdx + 1];
        var p2 = forward ? polyline[scaledIdx + 1] : polyline[scaledIdx];

        if (!preserveDirection)
        {
            agent.OriginName = originName;
            agent.DestinationName = destName;
            agent.RouteEpoch++;
        }

        agent.ActivePath = polyline;
        agent.IsRoadVerified = true;
        agent.IsHighResRoad = polyline.Count >= 260;
        agent.ForwardDirection = forward;
        agent.SegmentIndex = scaledIdx;
        agent.SegmentFraction = frac;
        agent.TotalPathDistanceKm = Math.Round(distKm > 5 ? distKm : CalculatePolylineDistance(polyline), 2);
        agent.Lng = Math.Round(p1[0] + (p2[0] - p1[0]) * frac, 5);
        agent.Lat = Math.Round(p1[1] + (p2[1] - p1[1]) * frac, 5);
        agent.Heading = Math.Round(FastBearing(p1[1], p1[0], p2[1], p2[0]), 1);
    }

    public object GetCompactTelemetryPayload()
    {
        var snap = _snapshot;
        var compactAll = new List<object?[]>(_agents.Count);
        foreach (var a in _agents.Values)
        {
            compactAll.Add(new object?[]
            {
                a.TransportId,
                a.Type,
                Math.Round(a.Lat, 5),
                Math.Round(a.Lng, 5),
                Math.Round(a.Heading, 1),
                Math.Round(a.CurrentSpeedKmh, 1),
                a.Status,
                a.ActiveHazardType,
                a.RouteEpoch,
                a.Callsign
            });
        }

        var disruptedDtos = snap.DelayedAgents
            .Take(35)
            .Select(a => ToTelemetryDto(a, includeRoutes: false))
            .ToList();

        return new
        {
            stats = snap.Stats,
            clusters = snap.Clusters,
            compact = compactAll,
            disruptedSample = disruptedDtos
        };
    }

    private async Task BroadcastTelemetryAsync(CancellationToken ct)
    {
        var compactPayload = GetCompactTelemetryPayload();
        await _hubContext.Clients.All.SendAsync("ReceiveCompactFrame", compactPayload, ct);
    }

    private async Task StepSimulationAsync(int multiplier, List<ChaosZoneDto> zones, long tick, CancellationToken ct)
    {
        // 1x = real-world speed (1 simulated second per second); 5x/20x/50x accelerate for demos
        var simSeconds = 1.0 * multiplier;
        var completedLegs = new ConcurrentBag<(AgentRuntime Agent, int LegId, int ShipmentId)>();
        var completedFleetTrips = new ConcurrentBag<AgentRuntime>();
        var chaosAlerts = new ConcurrentBag<(AgentRuntime Agent, ChaosZoneDto Zone)>();

        // Spatial Grid pre-check for chaos zones (avoids O(Agents * Zones))
        Dictionary<int, ChaosZoneDto>? impactedAgents = null;
        if (zones.Count > 0)
        {
            impactedAgents = [];
            var snapGrid = _snapshot.Grid;
            foreach (var zone in zones)
            {
                if (!zone.IsActive) continue;
                var degLat = (zone.RadiusKm / 111.0) + GridCellDeg;
                var cosLat = Math.Max(0.2, Math.Cos(zone.CenterLat * Math.PI / 180.0));
                var degLng = (zone.RadiusKm / (111.0 * cosLat)) + GridCellDeg;

                var minCLat = (int)Math.Floor((Math.Clamp(zone.CenterLat - degLat, -89.9, 89.9) + 90.0) / GridCellDeg);
                var maxCLat = (int)Math.Floor((Math.Clamp(zone.CenterLat + degLat, -89.9, 89.9) + 90.0) / GridCellDeg);
                var minCLng = (int)Math.Floor((Math.Clamp(zone.CenterLng - degLng, -179.9, 179.9) + 180.0) / GridCellDeg);
                var maxCLng = (int)Math.Floor((Math.Clamp(zone.CenterLng + degLng, -179.9, 179.9) + 180.0) / GridCellDeg);

                for (var cLat = minCLat; cLat <= maxCLat; cLat++)
                {
                    for (var cLng = minCLng; cLng <= maxCLng; cLng++)
                    {
                        if (!snapGrid.TryGetValue(EncodeGridKey(cLat, cLng), out var bucket)) continue;
                        foreach (var a in bucket)
                        {
                            if (!TransportModeCatalog.IsZoneApplicable(a.Type, zone.Type)) continue;
                            if (GeoMath.HaversineKm(a.Lat, a.Lng, zone.CenterLat, zone.CenterLng) <= zone.RadiusKm)
                            {
                                impactedAgents.TryAdd(a.TransportId, zone);
                            }
                        }
                    }
                }
            }
        }

        Parallel.ForEach(_agents.Values, agent =>
        {
            if (agent.Status is "Idle" or "Parked")
            {
                agent.CurrentSpeedKmh = 0;
                return;
            }
            if (agent.ActivePath.Count < 2) return;
            if (agent.Type == "Truck" && !agent.IsRoadVerified) return;
            if (agent.Type == "Ship" && !agent.IsWaterVerified) return;

            ChaosZoneDto? matchingZone = null;
            impactedAgents?.TryGetValue(agent.TransportId, out matchingZone);

            double effectiveSpeed;
            if (matchingZone is not null)
            {
                var slowFactor = Math.Clamp(1.0 - (matchingZone.Severity * agent.HazardSensitivity * 0.75), 0.18, 0.85);
                effectiveSpeed = Math.Round(agent.BaseCruisingSpeedKmh * slowFactor, 1);
                agent.Status = agent.AlternativePath is { Count: >= 2 } ? "Rerouting" : "Delayed";

                if (agent.LastAlertedChaosZoneId != matchingZone.Id)
                {
                    agent.LastAlertedChaosZoneId = matchingZone.Id;
                    chaosAlerts.Add((agent, matchingZone));
                }
            }
            else if (!string.IsNullOrWhiteSpace(agent.ActiveHazardType) && tick < agent.IncidentExpiresAtTick)
            {
                var slowFactor = Math.Clamp(1.0 - (agent.ActiveHazardSeverity * agent.HazardSensitivity * 0.72), 0.22, 0.82);
                effectiveSpeed = Math.Round(agent.BaseCruisingSpeedKmh * slowFactor, 1);
                agent.Status = agent.AlternativePath is { Count: >= 2 } ? "Rerouting" : "Delayed";
                agent.LastAlertedChaosZoneId = null;
            }
            else
            {
                var wave = Math.Sin((tick + agent.TransportId * 7) * 0.25) * 0.04;
                effectiveSpeed = Math.Round(agent.BaseCruisingSpeedKmh * (1.0 + wave), 1);
                if (agent.Status is "Delayed" or "Rerouting" && string.IsNullOrWhiteSpace(agent.ActiveHazardType))
                {
                    agent.Status = "EnRoute";
                }
                agent.LastAlertedChaosZoneId = null;
            }

            agent.CurrentSpeedKmh = effectiveSpeed;

            var kmToAdvance = (effectiveSpeed / 3600.0) * simSeconds;
            var finished = AdvanceAlongPath(agent, kmToAdvance);
            if (agent.Type == "Flight")
            {
                agent.AltitudeMeters = ScaleFleetGenerator.ComputeFlightProfileAltitude(agent);
            }

            if (finished)
            {
                if (agent.ActiveLegId.HasValue && agent.ActiveShipmentId.HasValue)
                {
                    completedLegs.Add((agent, agent.ActiveLegId.Value, agent.ActiveShipmentId.Value));
                }
                else if (!agent.IsPersistent)
                {
                    completedFleetTrips.Add(agent);
                }
            }
        });

        // Reassign new random reachable destinations immediately when fleet units complete trips
        foreach (var doneAgent in completedFleetTrips)
        {
            AssignNextReachableTrip(doneAgent);
        }

        await ReconcileDynamicIncidentsAsync(tick, impactedAgents, initialSeed: false, ct);

        if (!chaosAlerts.IsEmpty)
        {
            await HandleChaosAlertsAsync(chaosAlerts.ToList(), ct);
        }

        if (!completedLegs.IsEmpty)
        {
            await HandleMultiModalHandoffsAsync(completedLegs.ToList(), ct);
        }

        RebuildSnapshotAndGrid();

        if (tick % 5 == 0)
        {
            await PersistTelemetrySnapshotAsync(ct);
        }
    }

    private void AssignNextReachableTrip(AgentRuntime agent)
    {
        var rng = Random.Shared;
        if (agent.Type == "Truck")
        {
            // Strictly stay on verified road polylines (>= 20 OSM road vertices, zero straight-line fallback)
            List<VerifiedRoadPoolEntry> snapshotPool;
            lock (_stateLock) snapshotPool = _verifiedRoadPool;

            if (snapshotPool.Count > 0)
            {
                var nextRoad = snapshotPool[rng.Next(snapshotPool.Count)];
                var reverse = rng.Next(2) == 1;
                agent.OriginName = reverse ? nextRoad.DestName : nextRoad.OriginName;
                agent.DestinationName = reverse ? nextRoad.OriginName : nextRoad.DestName;
                agent.ActivePath = nextRoad.Path;
                agent.IsRoadVerified = true;
                agent.Landmass = nextRoad.Landmass;
                agent.ForwardDirection = !reverse;
                agent.SegmentIndex = agent.ForwardDirection ? 0 : nextRoad.Path.Count - 2;
                agent.SegmentFraction = 0;
                var startPt = agent.ForwardDirection ? nextRoad.Path[0] : nextRoad.Path[^1];
                agent.Lng = Math.Round(startPt[0], 5);
                agent.Lat = Math.Round(startPt[1], 5);
                agent.TotalPathDistanceKm = Math.Round(nextRoad.DistanceKm, 2);
                agent.RouteEpoch++;
                return;
            }
        }
        else if (agent.Type == "Flight")
        {
            var nextAirport = GlobalGeoDataCatalog.PickRandomAirport(agent.Lat, agent.Lng, rng, 300, 13000);
            if (nextAirport is not null)
            {
                var dist = GeoMath.HaversineKm(agent.Lat, agent.Lng, nextAirport.Lat, nextAirport.Lng);
                var steps = Math.Clamp((int)Math.Ceiling(dist / 120.0), 80, 120);
                var pts = GeoMath.GreatCircleArc(agent.Lat, agent.Lng, nextAirport.Lat, nextAirport.Lng, steps);
                if (pts.Count >= 80)
                {
                    agent.OriginName = agent.DestinationName ?? $"{agent.Lat:F2}, {agent.Lng:F2}";
                    agent.DestinationName = nextAirport.DisplayName;
                    agent.ActivePath = pts;
                    agent.ForwardDirection = true;
                    agent.SegmentIndex = 0;
                    agent.SegmentFraction = 0;
                    agent.Lng = Math.Round(pts[0][0], 5);
                    agent.Lat = Math.Round(pts[0][1], 5);
                    agent.TotalPathDistanceKm = Math.Round(CalculatePolylineDistance(pts), 2);
                    agent.AltitudeMeters = 180;
                    agent.RouteEpoch++;
                    return;
                }
            }
        }
        else if (agent.Type == "Ship")
        {
            // Strictly pick a verified Eurostat MARNET sea route (IsWaterVerified = true, 0% land crossing)
            var seaPool = ScaleFleetGenerator.SeaRoutePool;
            if (seaPool.Count > 0)
            {
                var nextSea = seaPool[rng.Next(seaPool.Count)];
                var reverse = rng.Next(2) == 1;
                agent.OriginName = reverse ? nextSea.DestName : nextSea.OriginName;
                agent.DestinationName = reverse ? nextSea.OriginName : nextSea.DestName;
                agent.ActivePath = nextSea.Path;
                agent.IsWaterVerified = true;
                agent.ForwardDirection = !reverse;
                agent.SegmentIndex = agent.ForwardDirection ? 0 : nextSea.Path.Count - 2;
                agent.SegmentFraction = 0;
                var startPt = agent.ForwardDirection ? nextSea.Path[0] : nextSea.Path[^1];
                agent.Lng = Math.Round(startPt[0], 5);
                agent.Lat = Math.Round(startPt[1], 5);
                agent.TotalPathDistanceKm = Math.Round(nextSea.DistanceKm, 2);
                agent.RouteEpoch++;
                return;
            }
        }

        // Reverse neatly along existing verified corridor
        agent.ForwardDirection = !agent.ForwardDirection;
    }

    private void RebuildSnapshotAndGrid()
    {
        var grid = new Dictionary<long, List<AgentRuntime>>(512);
        var persistent = new List<AgentRuntime>(64);
        var airAndSea = new List<AgentRuntime>(512);
        var delayed = new List<AgentRuntime>(128);
        var modeCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var modeSpeedSums = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        var modeDelayed = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var a in _agents.Values)
        {
            var cLat = (int)Math.Floor((Math.Clamp(a.Lat, -89.9, 89.9) + 90.0) / GridCellDeg);
            var cLng = (int)Math.Floor((Math.Clamp(a.Lng, -179.9, 179.9) + 180.0) / GridCellDeg);
            var key = EncodeGridKey(cLat, cLng);
            a.GridCellKey = key;

            if (!grid.TryGetValue(key, out var list))
            {
                list = [];
                grid[key] = list;
            }
            list.Add(a);

            if (a.IsPersistent) persistent.Add(a);
            if (a.Type is "Flight" or "Ship") airAndSea.Add(a);

            var isDelayed = a.Status is "Delayed" or "Rerouting";
            if (isDelayed) delayed.Add(a);

            modeCounts[a.Type] = modeCounts.GetValueOrDefault(a.Type) + 1;
            modeSpeedSums[a.Type] = modeSpeedSums.GetValueOrDefault(a.Type) + a.CurrentSpeedKmh;
            if (isDelayed)
            {
                modeDelayed[a.Type] = modeDelayed.GetValueOrDefault(a.Type) + 1;
            }
        }

        // Build Regional Truck/Fleet Clusters from populated grid cells for world-zoom map rendering
        var clusters = new List<FleetClusterDto>(Math.Min(grid.Count, 180));
        foreach (var kv in grid)
        {
            var bucket = kv.Value;
            if (bucket.Count == 0) continue;

            double sumLat = 0, sumLng = 0;
            int trucks = 0, ships = 0, flights = 0, del = 0;
            foreach (var a in bucket)
            {
                sumLat += a.Lat;
                sumLng += a.Lng;
                if (a.Type == "Truck") trucks++;
                else if (a.Type == "Ship") ships++;
                else if (a.Type == "Flight") flights++;
                if (a.Status is "Delayed" or "Rerouting") del++;
            }

            if (trucks == 0 && bucket.Count < 4) continue;

            var rep = bucket[0];
            clusters.Add(new FleetClusterDto(
                Lat: Math.Round(sumLat / bucket.Count, 4),
                Lng: Math.Round(sumLng / bucket.Count, 4),
                TotalCount: bucket.Count,
                TruckCount: trucks,
                ShipCount: ships,
                FlightCount: flights,
                DelayedCount: del,
                Label: rep.OriginName ?? $"{rep.Lat:F1}, {rep.Lng:F1}"));
        }

        var avgSpeed = modeCounts.ToDictionary(
            k => k.Key,
            k => Math.Round(modeSpeedSums.GetValueOrDefault(k.Key) / Math.Max(1, k.Value), 1));

        var stats = new FleetStatsDto(
            TotalTransports: _agents.Count,
            TruckCount: modeCounts.GetValueOrDefault("Truck"),
            ShipCount: modeCounts.GetValueOrDefault("Ship"),
            FlightCount: modeCounts.GetValueOrDefault("Flight"),
            DelayedCount: delayed.Count,
            ModeCounts: modeCounts,
            AvgSpeedByMode: avgSpeed,
            DelayedByMode: modeDelayed);

        _snapshot = new FleetSnapshot(grid, clusters, stats, persistent, airAndSea, delayed);
    }

    private static long EncodeGridKey(int cellLat, int cellLng) =>
        ((long)cellLat << 16) | (uint)(cellLng + 1024);

    private static (string Type, string Reason)[] GetHazardsForMode(string mode) => mode switch
    {
        "Truck" => TruckHazards,
        "Flight" => FlightHazards,
        "Ship" => ShipHazards,
        "Rail" => TruckHazards,
        "CargoDrone" => FlightHazards,
        _ => TruckHazards
    };

    private DelayPredictionDto PredictForAgent(AgentRuntime agent, double trafficIdx, double weatherIdx, string? headlineReason = null)
    {
        var modeDef = TransportModeCatalog.Resolve(agent.Type);
        var pred = _delayService.Predict(new PredictDelayRequest(
            ShipmentId: agent.ActiveShipmentId,
            TransportId: agent.TransportId,
            TransportType: modeDef.Key,
            DistanceKm: agent.TotalPathDistanceKm > 20 ? agent.TotalPathDistanceKm : modeDef.TypicalRouteKm,
            TrafficOrCongestionIndex: trafficIdx,
            WeatherSeverity: weatherIdx,
            CargoWeightKg: agent.CargoWeightKg,
            TimeOfDayHour: DateTime.UtcNow.Hour,
            StopsRemaining: 2,
            OperatorExperienceYears: agent.Operator?.ExperienceYears ?? 8));

        if (!string.IsNullOrWhiteSpace(headlineReason))
        {
            var merged = new List<string> { headlineReason };
            foreach (var r in pred.Reasons)
            {
                if (!r.Equals(headlineReason, StringComparison.OrdinalIgnoreCase)) merged.Add(r);
            }
            pred = pred with { Reasons = merged.Take(4).ToList() };
        }
        return pred;
    }

    private async Task ReconcileDynamicIncidentsAsync(
        long tick,
        Dictionary<int, ChaosZoneDto>? impactedAgents,
        bool initialSeed,
        CancellationToken ct)
    {
        var rng = Random.Shared;
        var clearedAgents = new List<AgentRuntime>();
        var startedAgents = new List<AgentRuntime>();

        // 1. Clear expired agent issues and restore normal telemetry + ML.NET ETA/risk
        foreach (var agent in _agents.Values)
        {
            if (string.IsNullOrWhiteSpace(agent.ActiveHazardType) || tick < agent.IncidentExpiresAtTick)
            {
                continue;
            }

            agent.ActiveHazardType = null;
            agent.ActiveHazardReason = null;
            agent.ActiveHazardSeverity = 0;
            agent.IncidentExpiresAtTick = 0;
            agent.LastIncidentClearedTick = tick;

            var stillInManualZone = impactedAgents is not null && impactedAgents.ContainsKey(agent.TransportId);
            if (!stillInManualZone)
            {
                agent.Status = "EnRoute";
                agent.CurrentSpeedKmh = agent.BaseCruisingSpeedKmh;
                agent.LatestPrediction = PredictForAgent(
                    agent,
                    trafficIdx: 0.18,
                    weatherIdx: 0.12,
                    headlineReason: "Corridor clear — normal autonomous pace restored");
                clearedAgents.Add(agent);
            }
        }

        // 2. Maintain bounded random active issues: 10 Trucks, 5 Flights, 3 Ships
        foreach (var (mode, quota) in DynamicIncidentQuotas)
        {
            var activeCount = 0;
            var candidates = new List<AgentRuntime>();

            foreach (var a in _agents.Values)
            {
                if (!a.Type.Equals(mode, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrWhiteSpace(a.ActiveHazardType))
                {
                    activeCount++;
                    continue;
                }
                if (a.Status == "EnRoute" &&
                    a.ActivePath.Count >= 2 &&
                    (impactedAgents is null || !impactedAgents.ContainsKey(a.TransportId)) &&
                    (tick - a.LastIncidentClearedTick > 4 || initialSeed))
                {
                    candidates.Add(a);
                }
            }

            var needed = Math.Min(quota - activeCount, candidates.Count);
            if (needed <= 0) continue;

            var catalog = GetHazardsForMode(mode);
            for (var i = 0; i < needed; i++)
            {
                var pickIdx = rng.Next(i, candidates.Count);
                (candidates[i], candidates[pickIdx]) = (candidates[pickIdx], candidates[i]);
                var agent = candidates[i];

                var (hzType, hzReason) = catalog[rng.Next(catalog.Length)];
                var severity = Math.Round(0.55 + rng.NextDouble() * 0.35, 2);
                var durationTicks = initialSeed ? (10 + rng.Next(26)) : (18 + rng.Next(22));

                agent.ActiveHazardType = hzType;
                agent.ActiveHazardReason = hzReason;
                agent.ActiveHazardSeverity = severity;
                agent.IncidentExpiresAtTick = tick + durationTicks;

                var slowFactor = Math.Clamp(1.0 - (severity * agent.HazardSensitivity * 0.72), 0.22, 0.82);
                agent.CurrentSpeedKmh = Math.Round(agent.BaseCruisingSpeedKmh * slowFactor, 1);
                agent.Status = agent.AlternativePath is { Count: >= 2 } ? "Rerouting" : "Delayed";

                var isTrafficLike = hzType is "TrafficJam" or "Accident" or "RoadBlock" or "PortHold" or "CanalDelay" or "AirspaceHold";
                agent.LatestPrediction = PredictForAgent(
                    agent,
                    trafficIdx: isTrafficLike ? severity : 0.35,
                    weatherIdx: !isTrafficLike ? severity : 0.25,
                    headlineReason: $"{hzType}: {hzReason} ({severity:P0} impact)");

                startedAgents.Add(agent);
            }
        }

        // 3. Synchronize SQL Shipments / Legs / DelayPredictions for any shipment-bound vehicles affected or recovered
        var persistentUpdates = clearedAgents.Where(a => a.ActiveShipmentId.HasValue)
            .Concat(startedAgents.Where(a => a.ActiveShipmentId.HasValue))
            .DistinctBy(a => a.TransportId)
            .ToList();

        if (persistentUpdates.Count > 0)
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            foreach (var agent in persistentUpdates)
            {
                if (!agent.ActiveShipmentId.HasValue || agent.LatestPrediction is null) continue;
                var pred = agent.LatestPrediction;

                db.DelayPredictions.Add(new DelayPrediction
                {
                    ShipmentId = agent.ActiveShipmentId.Value,
                    TransportId = agent.TransportId,
                    DelayRiskPercent = pred.DelayRiskPercent,
                    PredictedStatus = pred.PredictedStatus,
                    UpdatedEtaUtc = pred.UpdatedEtaUtc,
                    ReasonsJson = JsonSerializer.Serialize(pred.Reasons),
                    RecommendedActionsJson = JsonSerializer.Serialize(pred.RecommendedActions),
                    CalculatedAt = DateTime.UtcNow
                });

                if (agent.ActiveLegId.HasValue)
                {
                    var leg = await db.ShipmentLegs.FirstOrDefaultAsync(l => l.Id == agent.ActiveLegId.Value, ct);
                    if (leg is not null && leg.Status != "Completed")
                    {
                        leg.Status = string.IsNullOrWhiteSpace(agent.ActiveHazardType) ? "EnRoute" : "Delayed";
                    }
                }

                var shipment = await db.Shipments
                    .Include(s => s.Legs)
                    .FirstOrDefaultAsync(s => s.Id == agent.ActiveShipmentId.Value, ct);
                if (shipment is not null && shipment.Status != "Delivered")
                {
                    shipment.EstimatedDeliveryUtc = pred.UpdatedEtaUtc;
                    shipment.Status = shipment.Legs.Any(l => l.Status == "Delayed") || !string.IsNullOrWhiteSpace(agent.ActiveHazardType)
                        ? "Delayed"
                        : "InTransit";
                }
            }

            if (db.ChangeTracker.HasChanges())
            {
                await db.SaveChangesAsync(ct);
            }
        }

        if (!initialSeed && (clearedAgents.Count > 0 || startedAgents.Count > 0))
        {
            using var alertScope = _scopeFactory.CreateScope();
            var emailSvc = alertScope.ServiceProvider.GetRequiredService<IEmailService>();
            var smsSvc = alertScope.ServiceProvider.GetRequiredService<ISmsService>();

            foreach (var agent in startedAgents.Where(a => a.IsPersistent || a.ActiveShipmentId.HasValue).Take(5))
            {
                await _hubContext.Clients.All.SendAsync("ReceiveDelayAlert", new
                {
                    transportId = agent.TransportId,
                    callsign = agent.Callsign,
                    shipmentId = agent.ActiveShipmentId,
                    trackingId = agent.ActiveTrackingId,
                    zoneType = agent.ActiveHazardType,
                    prediction = agent.LatestPrediction
                }, ct);
            }

            foreach (var agent in startedAgents.Where(a =>
                         a.ActiveShipmentId.HasValue &&
                         a.CustomerId.HasValue &&
                         !string.IsNullOrWhiteSpace(a.CustomerEmail) &&
                         a.LatestPrediction is not null))
            {
                var pred = agent.LatestPrediction!;
                var trackingId = agent.ActiveTrackingId ?? $"SHP-{agent.ActiveShipmentId}";
                var headline = $"Delay predicted for {trackingId}: {agent.ActiveHazardType ?? "Corridor Hazard"} — {agent.ActiveHazardReason ?? "Route disruption detected"}.";
                await smsSvc.SendSmsAsync(agent.CustomerId!.Value, agent.ActiveShipmentId, "Delayed", $"{headline} Risk: {pred.DelayRiskPercent:F1}%.");
                await emailSvc.SendDelayPredictionEmailAsync(
                    agent.CustomerId.Value,
                    agent.CustomerEmail!,
                    agent.ActiveShipmentId!.Value,
                    trackingId,
                    agent.Callsign,
                    headline,
                    pred);
            }

            await _hubContext.Clients.All.SendAsync("ReceiveRouteRefresh", ct);
        }
    }

    private async Task HandleChaosAlertsAsync(List<(AgentRuntime Agent, ChaosZoneDto Zone)> alerts, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var emailSvc = scope.ServiceProvider.GetRequiredService<IEmailService>();
        var smsSvc = scope.ServiceProvider.GetRequiredService<ISmsService>();

        var mlBudget = 30;
        foreach (var (agent, zone) in alerts.OrderByDescending(a => a.Agent.IsPersistent))
        {
            DelayPredictionDto pred;
            if (agent.ActiveShipmentId.HasValue || agent.IsPersistent || mlBudget > 0)
            {
                if (!agent.ActiveShipmentId.HasValue && !agent.IsPersistent) mlBudget--;
                var modeDef = TransportModeCatalog.Resolve(agent.Type);
                pred = _delayService.Predict(new PredictDelayRequest(
                    ShipmentId: agent.ActiveShipmentId,
                    TransportId: agent.TransportId,
                    TransportType: modeDef.Key,
                    DistanceKm: agent.TotalPathDistanceKm > 20 ? agent.TotalPathDistanceKm : modeDef.TypicalRouteKm,
                    TrafficOrCongestionIndex: zone.Type == "TrafficJam" ? zone.Severity : 0.35,
                    WeatherSeverity: zone.Type == "Storm" ? zone.Severity : 0.25,
                    CargoWeightKg: agent.CargoWeightKg,
                    TimeOfDayHour: DateTime.UtcNow.Hour,
                    StopsRemaining: 2,
                    OperatorExperienceYears: agent.Operator?.ExperienceYears ?? 8));
            }
            else
            {
                var syntheticRisk = Math.Round(Math.Clamp(42.0 + zone.Severity * 46.0, 20.0, 96.0), 1);
                pred = new DelayPredictionDto(
                    0, 0, agent.TransportId, syntheticRisk,
                    syntheticRisk >= 65 ? "Delayed" : "AtRisk",
                    DateTime.UtcNow.AddMinutes(45 + zone.Severity * 120),
                    [$"{zone.Type} corridor advisory ({zone.Severity:P0})"],
                    ["Reroute onto bypass corridor"],
                    DateTime.UtcNow);
            }

            agent.LatestPrediction = pred;

            if (agent.ActiveShipmentId.HasValue)
            {
                var entity = new DelayPrediction
                {
                    ShipmentId = agent.ActiveShipmentId.Value,
                    TransportId = agent.TransportId,
                    DelayRiskPercent = pred.DelayRiskPercent,
                    PredictedStatus = pred.PredictedStatus,
                    UpdatedEtaUtc = pred.UpdatedEtaUtc,
                    ReasonsJson = JsonSerializer.Serialize(pred.Reasons),
                    RecommendedActionsJson = JsonSerializer.Serialize(pred.RecommendedActions),
                    CalculatedAt = DateTime.UtcNow
                };
                db.DelayPredictions.Add(entity);

                var shipment = await db.Shipments.FirstOrDefaultAsync(s => s.Id == agent.ActiveShipmentId.Value, ct);
                if (shipment is not null && pred.DelayRiskPercent >= 60)
                {
                    shipment.Status = "Delayed";
                    shipment.EstimatedDeliveryUtc = pred.UpdatedEtaUtc;
                }
            }
        }

        if (db.ChangeTracker.HasChanges())
        {
            await db.SaveChangesAsync(ct);
        }

        // Emit SignalR alerts (prioritizing shipment-bound vehicles first when large storms intersect many units)
        foreach (var (agent, zone) in alerts
            .OrderByDescending(a => a.Agent.ActiveShipmentId.HasValue)
            .ThenByDescending(a => a.Agent.IsPersistent)
            .Take(15))
        {
            var pred = agent.LatestPrediction!;
            await _hubContext.Clients.All.SendAsync("ReceiveDelayAlert", new
            {
                transportId = agent.TransportId,
                callsign = agent.Callsign,
                shipmentId = agent.ActiveShipmentId,
                trackingId = agent.ActiveTrackingId,
                zoneType = zone.Type,
                prediction = pred
            }, ct);

            if (agent.CustomerId.HasValue && !string.IsNullOrWhiteSpace(agent.CustomerEmail))
            {
                var trackingId = agent.ActiveTrackingId ?? $"SHP-{agent.ActiveShipmentId}";
                var msg = $"Delay Alert for {trackingId}: {agent.Callsign} encountered a {zone.Type} zone. ML.NET delay risk: {pred.DelayRiskPercent:F1}%.";
                await smsSvc.SendSmsAsync(agent.CustomerId.Value, agent.ActiveShipmentId, "Delayed", msg);
                await emailSvc.SendDelayPredictionEmailAsync(
                    agent.CustomerId.Value,
                    agent.CustomerEmail,
                    agent.ActiveShipmentId,
                    trackingId,
                    agent.Callsign,
                    msg,
                    pred);
            }
        }
    }

    private async Task HandleMultiModalHandoffsAsync(List<(AgentRuntime Agent, int LegId, int ShipmentId)> completed, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var emailSvc = scope.ServiceProvider.GetRequiredService<IEmailService>();
        var smsSvc = scope.ServiceProvider.GetRequiredService<ISmsService>();

        foreach (var (agent, legId, shipmentId) in completed)
        {
            var leg = await db.ShipmentLegs
                .Include(l => l.Shipment)
                .ThenInclude(s => s!.Customer)
                .FirstOrDefaultAsync(l => l.Id == legId, ct);
            if (leg is null || leg.Status == "Completed") continue;

            leg.Status = "Completed";
            leg.CompletedAt = DateTime.UtcNow;

            var nextLeg = await db.ShipmentLegs
                .Include(l => l.Transport)
                .Where(l => l.ShipmentId == shipmentId && l.LegOrder > leg.LegOrder && l.Status == "Pending")
                .OrderBy(l => l.LegOrder)
                .FirstOrDefaultAsync(ct);

            if (nextLeg is not null)
            {
                nextLeg.Status = "EnRoute";
                nextLeg.StartedAt = DateTime.UtcNow;

                // Release current agent back to patrol
                var dbTransport = await db.Transports.FirstOrDefaultAsync(t => t.Id == agent.TransportId, ct);
                agent.ActiveLegId = null;
                agent.ActiveShipmentId = null;
                agent.ActiveTrackingId = null;
                agent.Status = "EnRoute";
                if (dbTransport is not null)
                {
                    var patrolPath = MappingHelpers.ParsePolyline(dbTransport.DefaultRouteJson);
                    agent.ActivePath = patrolPath;
                    agent.SegmentIndex = 0;
                    agent.SegmentFraction = 0;
                    agent.TotalPathDistanceKm = CalculatePolylineDistance(patrolPath);
                    var (pOrigin, pDest) = ResolveRouteEndpoints(null, patrolPath, []);
                    agent.OriginName = pOrigin;
                    agent.DestinationName = pDest;
                }

                // Assign next leg to its transport runtime
                if (_agents.TryGetValue(nextLeg.TransportId, out var nextAgent))
                {
                    var nextPath = MappingHelpers.ParsePolyline(nextLeg.RoutePolylineJson);
                    if (nextPath.Count >= 2)
                    {
                        nextAgent.ActivePath = nextPath;
                        nextAgent.SegmentIndex = 0;
                        nextAgent.SegmentFraction = 0;
                        nextAgent.ForwardDirection = true;
                        nextAgent.Lng = nextPath[0][0];
                        nextAgent.Lat = nextPath[0][1];
                        nextAgent.TotalPathDistanceKm = CalculatePolylineDistance(nextPath);
                    }
                    nextAgent.ActiveLegId = nextLeg.Id;
                    nextAgent.ActiveShipmentId = shipmentId;
                    nextAgent.ActiveTrackingId = leg.Shipment?.TrackingId;
                    nextAgent.OriginName = nextLeg.OriginName;
                    nextAgent.DestinationName = nextLeg.DestName;
                    nextAgent.CargoWeightKg = leg.Shipment?.WeightKg ?? nextAgent.CargoWeightKg;
                    nextAgent.CustomerId = leg.Shipment?.CustomerId;
                    nextAgent.CustomerEmail = leg.Shipment?.Customer?.Email;
                    nextAgent.Status = "EnRoute";
                }

                if (leg.Shipment?.Customer is not null)
                {
                    var handoffMsg = $"Multi-modal handoff: {leg.Shipment.TrackingId} transferred from {agent.Callsign} to {nextLeg.Transport?.Callsign ?? "next carrier"} ({nextLeg.OriginName} → {nextLeg.DestName}).";
                    await smsSvc.SendSmsAsync(leg.Shipment.CustomerId, shipmentId, "Dispatched", handoffMsg);
                }
            }
            else if (leg.Shipment is not null)
            {
                leg.Shipment.Status = "Delivered";
                agent.ActiveLegId = null;
                agent.ActiveShipmentId = null;
                agent.ActiveTrackingId = null;
                agent.Status = "Arrived";

                if (leg.Shipment.Customer is not null)
                {
                    var deliveredMsg = $"Delivered: Shipment {leg.Shipment.TrackingId} has arrived at {leg.Shipment.DestinationName}.";
                    await smsSvc.SendSmsAsync(leg.Shipment.CustomerId, shipmentId, "Delivered", deliveredMsg);
                    await emailSvc.SendNotificationEmailAsync(
                        leg.Shipment.CustomerId,
                        leg.Shipment.Customer.Email,
                        shipmentId,
                        "Delivered",
                        $"SmartRoute AI Delivery Confirmation — {leg.Shipment.TrackingId}",
                        $"<p>{deliveredMsg}</p>");
                }
            }

            await db.SaveChangesAsync(ct);
        }

        await _hubContext.Clients.All.SendAsync("ReceiveRouteRefresh", ct);
    }

    private async Task PersistTelemetrySnapshotAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var dbTransports = await db.Transports.ToListAsync(ct);
        foreach (var t in dbTransports)
        {
            if (_agents.TryGetValue(t.Id, out var a))
            {
                t.CurrentLat = Math.Round(a.Lat, 6);
                t.CurrentLng = Math.Round(a.Lng, 6);
                t.Heading = Math.Round(a.Heading, 1);
                t.SpeedKmh = Math.Round(a.CurrentSpeedKmh, 1);
                t.Status = a.Status;
            }
        }
        await db.SaveChangesAsync(ct);
    }

    private static bool AdvanceAlongPath(AgentRuntime agent, double remainingKm)
    {
        var path = agent.ActivePath;
        if (path.Count < 2) return false;

        while (remainingKm > 0)
        {
            var idx = Math.Clamp(agent.SegmentIndex, 0, path.Count - 2);
            var p1 = agent.ForwardDirection ? path[idx] : path[idx + 1];
            var p2 = agent.ForwardDirection ? path[idx + 1] : path[idx];

            var segKm = Math.Max(0.05, FastSegmentKm(p1[1], p1[0], p2[1], p2[0]));
            var remainingSegKm = segKm * (1.0 - agent.SegmentFraction);

            if (remainingKm < remainingSegKm)
            {
                agent.SegmentFraction += remainingKm / segKm;
                agent.Lng = Math.Round(p1[0] + (p2[0] - p1[0]) * agent.SegmentFraction, 5);
                agent.Lat = Math.Round(p1[1] + (p2[1] - p1[1]) * agent.SegmentFraction, 5);
                agent.Heading = Math.Round(FastBearing(p1[1], p1[0], p2[1], p2[0]), 1);
                return false;
            }

            remainingKm -= remainingSegKm;
            agent.SegmentFraction = 0;

            if (agent.ForwardDirection)
            {
                if (agent.SegmentIndex < path.Count - 2)
                {
                    agent.SegmentIndex++;
                }
                else
                {
                    // Reached end of path
                    agent.Lng = Math.Round(path[^1][0], 5);
                    agent.Lat = Math.Round(path[^1][1], 5);
                    if (agent.ActiveLegId.HasValue || !agent.IsPersistent)
                    {
                        return true;
                    }
                    // Persistent patrol reversal
                    agent.ForwardDirection = false;
                }
            }
            else
            {
                if (agent.SegmentIndex > 0)
                {
                    agent.SegmentIndex--;
                }
                else
                {
                    agent.Lng = Math.Round(path[0][0], 5);
                    agent.Lat = Math.Round(path[0][1], 5);
                    if (!agent.IsPersistent)
                    {
                        return true;
                    }
                    agent.ForwardDirection = true;
                }
            }
        }

        return false;
    }

    private static double FastSegmentKm(double lat1, double lng1, double lat2, double lng2)
    {
        var cosLat = Math.Cos(((lat1 + lat2) * 0.5) * (Math.PI / 180.0));
        var dy = (lat2 - lat1) * 111.32;
        var dx = (lng2 - lng1) * 111.32 * cosLat;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static double FastBearing(double lat1, double lng1, double lat2, double lng2)
    {
        var cosLat = Math.Max(0.2, Math.Cos(lat1 * (Math.PI / 180.0)));
        var dx = (lng2 - lng1) * cosLat;
        var dy = lat2 - lat1;
        var deg = Math.Atan2(dx, dy) * (180.0 / Math.PI);
        return (deg + 360.0) % 360.0;
    }

    private static (double Speed, double Sensitivity) ParseBehavior(string json, double fallbackSpeed, double fallbackSens = 0.75)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var speed = root.TryGetProperty("cruisingSpeed", out var sp) ? sp.GetDouble() : fallbackSpeed;
            var sens = root.TryGetProperty("sensitivity", out var genS)
                ? genS.GetDouble()
                : root.TryGetProperty("trafficSensitivity", out var ts)
                    ? ts.GetDouble()
                    : root.TryGetProperty("stormSensitivity", out var ss) ? ss.GetDouble() : fallbackSens;
            return (speed > 0 ? speed : 75, Math.Clamp(sens, 0.2, 1.0));
        }
        catch
        {
            return (fallbackSpeed > 0 ? fallbackSpeed : 75, fallbackSens);
        }
    }

    private static int FindClosestSegmentIndex(List<double[]> path, double lat, double lng)
    {
        if (path.Count < 2) return 0;
        var bestIdx = 0;
        var bestDist = double.MaxValue;
        for (var i = 0; i < path.Count - 1; i++)
        {
            var d = GeoMath.HaversineKm(lat, lng, path[i][1], path[i][0]);
            if (d < bestDist)
            {
                bestDist = d;
                bestIdx = i;
            }
        }
        return bestIdx;
    }

    private static TransportTelemetryDto ToTelemetryDto(AgentRuntime a, bool includeRoutes = true)
    {
        var totalKm = a.TotalPathDistanceKm > 0 ? a.TotalPathDistanceKm : CalculatePolylineDistance(a.ActivePath);
        var remainingKm = CalculateRemainingDistance(a);
        var progress = totalKm > 0.1
            ? Math.Clamp(((totalKm - remainingKm) / totalKm) * 100.0, 0.0, 100.0)
            : 0.0;
        var speed = Math.Max(1.0, a.CurrentSpeedKmh);
        var etaMinutes = Math.Round((remainingKm / speed) * 60.0, 1);
        var etaUtc = DateTime.UtcNow.AddMinutes(etaMinutes);

        var fromLabel = a.ForwardDirection ? a.OriginName : a.DestinationName;
        var toLabel = a.ForwardDirection ? a.DestinationName : a.OriginName;

        return new TransportTelemetryDto(
            a.TransportId,
            a.Callsign,
            a.RegistrationId,
            a.Type,
            Math.Round(a.Lat, 6),
            Math.Round(a.Lng, 6),
            Math.Round(a.Heading, 1),
            Math.Round(a.CurrentSpeedKmh, 1),
            Math.Round(a.AltitudeMeters, 0),
            a.Status,
            a.ActiveShipmentId,
            a.ActiveTrackingId,
            fromLabel,
            toLabel,
            Math.Round(totalKm, 1),
            Math.Round(remainingKm, 1),
            Math.Round(progress, 1),
            etaMinutes,
            etaUtc,
            Math.Round(a.CargoWeightKg, 0),
            a.Operator,
            a.LatestPrediction,
            includeRoutes ? a.ActivePath : null,
            includeRoutes ? a.AlternativePath : null,
            a.ActiveHazardType,
            a.ActiveHazardReason);
    }

    private static readonly (string Name, double Lat, double Lng)[] KnownHubs =
    [
        ("Newark Port, NJ", 40.684, -74.151),
        ("Chicago Logistics Hub, IL", 41.878, -87.629),
        ("Nhava Sheva Port, Mumbai", 18.949, 72.949),
        ("Pune Chakan Hub, IN", 18.520, 73.856),
        ("Port of Rotterdam, NL", 51.924, 4.477),
        ("Frankfurt Cargo City, DE", 50.110, 8.682),
        ("Port of Los Angeles, US", 33.740, -118.264),
        ("Dallas Distribution Center, US", 32.776, -96.797),
        ("Tokyo Bay Hub, JP", 35.652, 139.774),
        ("Osaka Freight Terminal, JP", 34.690, 135.500),
        ("Paris North Depot, FR", 48.856, 2.352),
        ("Marseille Terminal, FR", 43.296, 5.369),
        ("Port of Singapore, SG", 1.260, 103.820),
        ("Port of Shanghai, CN", 31.100, 122.400),
        ("Port of Gdansk, PL", 54.400, 18.650),
        ("Dubai Jebel Ali, AE", 25.270, 55.280),
        ("Dubai World Central, AE", 25.253, 55.365),
        ("Singapore Changi Hub, SG", 1.364, 103.991),
        ("Mumbai Chhatrapati Hub, IN", 19.089, 72.865),
        ("Memphis Air Cargo Hub, US", 35.042, -89.976),
        ("London Heathrow Cargo, UK", 51.470, -0.454),
        ("John F. Kennedy Hub, US", 40.641, -73.778),
        ("Hong Kong Chek Lap Kok, HK", 22.308, 113.918),
        ("Tokyo Haneda Cargo, JP", 35.549, 139.779),
        ("Port of Kingston, JM", 19.500, -74.500)
    ];

    private static (string Origin, string Dest) ResolveRouteEndpoints(
        ShipmentLeg? leg,
        List<double[]> path,
        List<RouteCorridor> corridors)
    {
        if (leg is not null && !string.IsNullOrWhiteSpace(leg.OriginName) && !string.IsNullOrWhiteSpace(leg.DestName))
        {
            return (leg.OriginName, leg.DestName);
        }

        if (path.Count < 2)
        {
            return ("Regional Depot", "Destination Hub");
        }

        var startLat = path[0][1];
        var startLng = path[0][0];
        var endLat = path[^1][1];
        var endLng = path[^1][0];

        foreach (var c in corridors)
        {
            var cPts = MappingHelpers.ParsePolyline(c.WaypointsJson);
            if (cPts.Count < 2) continue;
            if (GeoMath.HaversineKm(startLat, startLng, cPts[0][1], cPts[0][0]) < 80 &&
                GeoMath.HaversineKm(endLat, endLng, cPts[^1][1], cPts[^1][0]) < 80)
            {
                return (c.OriginHub, c.DestHub);
            }
        }

        return (NearestHubName(startLat, startLng), NearestHubName(endLat, endLng));
    }

    private static string NearestHubName(double lat, double lng)
    {
        var bestName = $"{lat:F2}, {lng:F2}";
        var bestDist = 250.0;
        foreach (var hub in TransportModeCatalog.GlobalHubs)
        {
            var d = GeoMath.HaversineKm(lat, lng, hub.Lat, hub.Lng);
            if (d < bestDist)
            {
                bestDist = d;
                bestName = hub.Name;
            }
        }
        foreach (var (name, hLat, hLng) in KnownHubs)
        {
            var d = GeoMath.HaversineKm(lat, lng, hLat, hLng);
            if (d < bestDist)
            {
                bestDist = d;
                bestName = name;
            }
        }
        return bestName;
    }

    private static double CalculatePolylineDistance(List<double[]> path)
    {
        if (path.Count < 2) return 0;
        var sum = 0.0;
        for (var i = 0; i < path.Count - 1; i++)
        {
            sum += GeoMath.HaversineKm(path[i][1], path[i][0], path[i + 1][1], path[i + 1][0]);
        }
        return sum;
    }

    private static double CalculateRemainingDistance(AgentRuntime a)
    {
        var path = a.ActivePath;
        if (path.Count < 2) return 0;

        var idx = Math.Clamp(a.SegmentIndex, 0, path.Count - 2);
        var sum = 0.0;

        if (a.ForwardDirection)
        {
            var p1 = path[idx];
            var p2 = path[idx + 1];
            sum += GeoMath.HaversineKm(p1[1], p1[0], p2[1], p2[0]) * Math.Max(0, 1.0 - a.SegmentFraction);
            for (var i = idx + 1; i < path.Count - 1; i++)
            {
                sum += GeoMath.HaversineKm(path[i][1], path[i][0], path[i + 1][1], path[i + 1][0]);
            }
        }
        else
        {
            var p1 = path[idx + 1];
            var p2 = path[idx];
            sum += GeoMath.HaversineKm(p1[1], p1[0], p2[1], p2[0]) * Math.Max(0, 1.0 - a.SegmentFraction);
            for (var i = idx - 1; i >= 0; i--)
            {
                sum += GeoMath.HaversineKm(path[i + 1][1], path[i + 1][0], path[i][1], path[i][0]);
            }
        }

        return sum;
    }
}
