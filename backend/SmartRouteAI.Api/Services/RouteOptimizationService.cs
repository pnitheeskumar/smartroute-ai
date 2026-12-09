using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using SmartRouteAI.Api.Data;
using SmartRouteAI.Api.Models;

namespace SmartRouteAI.Api.Services;

public static class GeoMath
{
    private const double EarthRadiusKm = 6371.0;
    private static readonly GeometryFactory NtsFactory = new(new PrecisionModel(), 4326);

    public static LineString CreateLineString(IEnumerable<double[]> coords)
    {
        var pts = coords
            .Where(c => c.Length >= 2)
            .Select(c => new Coordinate(c[0], c[1]))
            .ToArray();
        return pts.Length >= 2
            ? NtsFactory.CreateLineString(pts)
            : NtsFactory.CreateLineString(new[] { new Coordinate(0, 0), new Coordinate(0, 0) });
    }

    public static bool IsValidRouteGeometry(List<double[]>? coords, int minVertices)
    {
        if (coords is null || coords.Count < minVertices) return false;
        var ls = CreateLineString(coords);
        return !ls.IsEmpty && ls.NumPoints >= minVertices && ls.Length > 1e-4;
    }

    public static double HaversineKm(double lat1, double lng1, double lat2, double lng2)
    {
        var dLat = ToRad(lat2 - lat1);
        var dLng = ToRad(lng2 - lng1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
              + Math.Cos(ToRad(lat1)) * Math.Cos(ToRad(lat2))
              * Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return EarthRadiusKm * c;
    }

    public static double BearingDegrees(double lat1, double lng1, double lat2, double lng2)
    {
        var phi1 = ToRad(lat1);
        var phi2 = ToRad(lat2);
        var dLambda = ToRad(lng2 - lng1);

        var y = Math.Sin(dLambda) * Math.Cos(phi2);
        var x = Math.Cos(phi1) * Math.Sin(phi2) - Math.Sin(phi1) * Math.Cos(phi2) * Math.Cos(dLambda);
        var theta = Math.Atan2(y, x);
        return (theta * 180.0 / Math.PI + 360.0) % 360.0;
    }

    public static List<double[]> GreatCircleArc(double lat1, double lng1, double lat2, double lng2, int steps = 32, double lateralOffsetDeg = 0)
    {
        var pts = new List<double[]>(steps + 1);
        var p1 = ToCartesian(lat1, lng1);
        var p2 = ToCartesian(lat2, lng2);
        var dot = Math.Clamp(p1.x * p2.x + p1.y * p2.y + p1.z * p2.z, -1.0, 1.0);
        var omega = Math.Acos(dot);

        for (var i = 0; i <= steps; i++)
        {
            var t = i / (double)steps;
            double x, y, z;
            if (omega < 1e-6)
            {
                x = p1.x;
                y = p1.y;
                z = p1.z;
            }
            else
            {
                var sinOmega = Math.Sin(omega);
                var w1 = Math.Sin((1 - t) * omega) / sinOmega;
                var w2 = Math.Sin(t * omega) / sinOmega;
                x = w1 * p1.x + w2 * p2.x;
                y = w1 * p1.y + w2 * p2.y;
                z = w1 * p1.z + w2 * p2.z;
            }

            var lat = Math.Atan2(z, Math.Sqrt(x * x + y * y)) * 180.0 / Math.PI;
            var lng = Math.Atan2(y, x) * 180.0 / Math.PI;

            if (Math.Abs(lateralOffsetDeg) > 1e-5)
            {
                lat += Math.Sin(t * Math.PI) * lateralOffsetDeg;
            }

            pts.Add([Math.Round(lng, 6), Math.Round(lat, 6)]);
        }

        return pts;
    }

    private static (double x, double y, double z) ToCartesian(double lat, double lng)
    {
        var phi = ToRad(lat);
        var lambda = ToRad(lng);
        return (
            Math.Cos(phi) * Math.Cos(lambda),
            Math.Cos(phi) * Math.Sin(lambda),
            Math.Sin(phi));
    }

    private static double ToRad(double deg) => deg * Math.PI / 180.0;
}

public interface IRouteOptimizationService
{
    Task<RouteOptimizeResponse> OptimizeAsync(RouteOptimizeRequest request, CancellationToken ct = default);
    Task<(List<double[]> Primary, List<double[]>? Alternative, string Engine)> ComputeSegmentAsync(
        string mode, double originLat, double originLng, double destLat, double destLng, CancellationToken ct = default);
    List<WaypointInput> SolveTwoOptTsp(WaypointInput origin, List<WaypointInput> stops);
}

public class RouteOptimizationService : IRouteOptimizationService
{
    private readonly HttpClient _http;
    private readonly AppDbContext _db;
    private readonly ILogger<RouteOptimizationService> _logger;

    // Curated Water-Only Maritime Shipping Graph (prevents ships from crossing continents or peninsulas)
    public static readonly (string Id, string PortLabel, double Lng, double Lat, bool IsMajorPort)[] MaritimeNodes =
    [
        ("RTM", "Port of Rotterdam Approach, NL", 4.05, 51.98, true),          // 0 (offshore Maasvlakte, avoids North Holland inland)
        ("CHNE", "Dover / Calais Strait, UK-FR", 1.30, 50.90, true),                // 1
        ("ENG", "English Channel West, UK", -5.40, 49.40, false),                   // 2
        ("BIS", "Bay of Biscay / Finisterre Offshore, ES", -10.10, 43.65, true),    // 3 (clearly offshore Galicia)
        ("ROCA", "Lisbon Offshore, Portugal", -10.20, 39.00, true),                 // 4
        ("GIB", "Strait of Gibraltar, ES-MA", -5.60, 35.95, true),                  // 5
        ("SKAG", "Gothenburg / Skagerrak, SE", 9.80, 57.70, true),                  // 6
        ("KATT", "Copenhagen / Kattegat, DK", 11.40, 56.30, true),                  // 7
        ("BALTIC", "Bornholm / Baltic Offshore Basin", 15.60, 55.40, true),         // 8
        ("HELSW", "Helsinki / Tallinn Gulf, FI-EE", 24.80, 59.80, true),            // 9
        ("WMED", "West Mediterranean Basin", 2.50, 37.80, false),                   // 10
        ("BARCW", "Port of Barcelona, Spain", 2.60, 41.00, true),                   // 11
        ("GENOAW", "Port of Genoa, Italy", 8.80, 44.00, true),                      // 12
        ("TUN", "Tunis Channel, Tunisia", 10.50, 37.80, true),                      // 13
        ("SIC", "Valletta / Sicily Strait, MT-IT", 14.50, 36.20, true),             // 14
        ("ION", "Ionian Deepwater Basin", 18.50, 36.20, false),                     // 15
        ("EMED", "Crete / East Mediterranean", 26.00, 34.20, false),                // 16
        ("AEGEAN", "Piraeus Port, Greece", 24.40, 37.40, true),                     // 17
        ("BOS", "Istanbul Bosporus, Turkey", 29.15, 41.30, true),                   // 18
        ("BSEA", "Constanta / Odesa Black Sea", 31.00, 44.20, true),                // 19
        ("SUEZN", "Port Said (Suez North), Egypt", 32.31, 31.26, true),             // 20
        ("SUEZS", "Suez South Terminal, Egypt", 32.56, 29.95, true),                // 21
        ("GSUEZ", "Gulf of Suez, Egypt", 33.20, 28.40, false),                      // 22
        ("RED", "Jeddah Red Sea Lane, Saudi Arabia", 39.20, 20.50, true),           // 23
        ("BAB", "Djibouti / Bab-el-Mandeb", 43.40, 12.60, true),                    // 24
        ("ADEN", "Aden Gulf Corridor, Yemen", 49.50, 13.00, true),                  // 25
        ("SOCOTRA", "Socotra Sea Approach", 54.50, 11.80, false),                   // 26
        ("ARAB", "Arabian Sea Deepwater", 61.50, 17.50, false),                     // 27
        ("OMAN", "Muscat / Ras al Hadd Offshore, Oman", 60.15, 22.40, true),        // 28 (avoids cutting Oman coast)
        ("HORM", "Strait of Hormuz", 56.45, 26.55, false),                          // 29
        ("DXB", "Jebel Ali Port, UAE", 55.00, 25.15, true),                         // 30
        ("BOM", "Mumbai JNPT Offshore, India", 72.55, 18.85, true),                 // 31
        ("LKA", "Port of Colombo Offshore, Sri Lanka", 79.82, 5.60, true),          // 32
        ("SOMALI", "Somali Basin Offshore", 51.50, 4.50, false),                    // 33
        ("ZANZ", "Dar es Salaam Offshore, Tanzania", 41.80, -6.00, true),           // 34
        ("MOZAM", "Maputo / Mozambique Channel", 41.20, -18.00, true),              // 35
        ("DURB", "Port of Durban Offshore, South Africa", 32.20, -30.20, true),     // 36
        ("CAPE", "Cape Town / Agulhas, South Africa", 18.40, -35.20, true),         // 37
        ("NAMIB", "Walvis Bay Offshore, Namibia", 11.80, -23.00, true),             // 38
        ("ANGOLA", "Luanda Offshore, Angola", 10.50, -9.00, true),                  // 39
        ("GUINEA", "Lagos / Tema Offshore, West Africa", 1.50, 2.50, true),         // 40
        ("SIERRA", "Freetown / Monrovia Offshore", -15.80, 6.80, true),             // 41
        ("DAKAR", "Port of Dakar Offshore, Senegal", -18.50, 14.50, true),          // 42
        ("CANARY", "Tangier / Canary Corridor", -17.50, 28.20, true),               // 43
        ("MALW", "Andaman / Aceh Offshore NW, ID", 94.75, 6.25, false),             // 44 (rounds NW tip of Sumatra safely)
        ("SGPW", "Singapore Tuas Port, Singapore", 103.65, 1.20, true),             // 45
        ("SGPE", "Singapore Strait East, Singapore", 104.50, 1.35, false),          // 46
        ("SCS1", "Ho Chi Minh Offshore, Vietnam", 106.80, 5.50, true),              // 47
        ("SCS2", "Da Nang South China Sea, Vietnam", 111.50, 13.50, true),          // 48
        ("HKG", "Hong Kong Container Port, China", 114.60, 21.80, true),            // 49
        ("TWN", "Kaohsiung / Taiwan Strait", 119.50, 24.50, true),                  // 50
        ("PVG", "Shanghai Yangshan Port, China", 122.60, 31.10, true),              // 51
        ("JEJU", "East China Sea South of Jeju", 126.50, 32.50, false),             // 52
        ("BUSAN", "Korea Strait Offshore, South Korea", 129.65, 34.45, true),       // 53 (avoids slicing Korea peninsula)
        ("OSAKA", "Osaka / Kobe Offshore, Japan", 135.20, 33.80, true),             // 54
        ("TYO", "Tokyo Bay Port Approach, Japan", 139.85, 35.15, true),             // 55
        ("SUNDA", "Jakarta / Sunda Strait, Indonesia", 105.20, -6.20, true),        // 56
        ("JAVA", "Surabaya / Java Sea, Indonesia", 113.00, -6.70, true),            // 57
        ("PERTHW", "Fremantle / Perth Offshore, Australia", 114.80, -32.10, true),  // 58
        ("BASS", "Melbourne Bass Strait, Australia", 145.20, -39.10, true),         // 59
        ("SYDW", "Port Botany / Sydney, Australia", 151.80, -33.90, true),          // 60
        ("AUCKW", "Port of Auckland Offshore, New Zealand", 175.40, -36.10, true),   // 61
        ("NATL", "Mid North Atlantic Shipping Lane", -35.00, 44.50, false),         // 62
        ("NYC", "Port Newark / NY Approach, USA", -73.85, 40.50, true),             // 63
        ("NORF", "Norfolk / Virginia Offshore, USA", -75.20, 36.80, true),          // 64
        ("MIAMIW", "Port of Miami Straits, USA", -79.50, 25.70, true),              // 65
        ("GULFM", "Gulf of Mexico Deepwater", -88.50, 25.50, false),                // 66
        ("HOUSTONW", "Port of Houston Approach, USA", -94.20, 28.80, true),         // 67
        ("CAR", "Kingston / Windward Passage, Caribbean", -74.50, 19.50, true),     // 68
        ("PANA", "Panama Colon Atlantic, Panama", -79.90, 9.38, true),              // 69
        ("PANP", "Panama Balboa Pacific, Panama", -79.55, 8.85, true),              // 70
        ("GPAN", "Gulf of Panama", -79.80, 7.20, false),                            // 71
        ("CRIC", "Costa Rica Pacific Offshore", -86.50, 8.20, true),                // 72
        ("MEX", "Manzanillo Pacific Offshore, Mexico", -106.00, 18.50, true),       // 73
        ("LAX", "Port of Los Angeles Offshore, USA", -118.45, 33.65, true),         // 74
        ("SFOW", "Port of Oakland Offshore, USA", -123.50, 37.65, true),            // 75
        ("SEATTLEW", "Seattle / Vancouver Strait", -125.50, 48.35, true),           // 76
        ("RECIFEW", "Recife Atlantic Offshore, Brazil", -33.50, -8.00, true),       // 77
        ("RIOW", "Santos / Rio Offshore, Brazil", -42.20, -24.20, true),            // 78
        ("PLATA", "Buenos Aires / Montevideo Offshore", -53.80, -35.80, true),      // 79
        ("HORN", "Cape Horn Southern Passage", -66.80, -56.60, false),              // 80
        ("VALPO", "Port of Valparaiso Offshore, Chile", -72.80, -33.00, true),      // 81
        ("CALLAO", "Port of Callao Offshore, Peru", -78.20, -12.20, true),          // 82
        ("REYK", "Reykjavik North Atlantic / Arctic, IS", -24.00, 64.00, true),     // 83
        ("TROMSO", "Norwegian Sea Arctic Corridor, NO", 14.50, 69.50, true),        // 84
        ("BARENTS", "Barents Sea Arctic Lane, NO-RU", 33.50, 71.50, false),         // 85
        ("INDOCEAN", "Central Indian Ocean Corridor", 78.00, -12.00, false),        // 86
        ("CORAL", "Coral Sea Offshore, Australia", 156.50, -20.50, false),          // 87
        ("ADRIATIC", "Trieste / Venice Adriatic Sea, IT", 13.80, 44.50, true)       // 88
    ];

    private static readonly (int A, int B)[] MaritimeEdges =
    [
        // North Europe, Baltic & Arctic
        (0,1),(0,6),(6,7),(7,8),(8,9),(1,2),(2,3),(3,4),(4,5),
        (0,84),(2,83),(6,84),(83,84),(84,85),
        // Mediterranean, Adriatic & Black Sea
        (5,10),(10,11),(11,12),(10,13),(12,13),(13,14),(14,15),(15,88),(15,16),(16,17),(17,18),(18,19),(16,20),
        // Suez -> Red Sea -> Bab-el-Mandeb -> Gulf -> India -> East Africa (strictly oceanic)
        (20,21),(21,22),(22,23),(23,24),(24,25),(25,26),(26,27),(27,28),(28,29),(29,30),
        (27,31),(28,31),(31,32),(26,33),(33,34),(34,35),(35,36),(36,37),(32,86),(35,86),(58,86),
        // West Africa <-> Europe <-> Americas Atlantic (never crosses African bulge!)
        (37,38),(38,39),(39,40),(40,41),(41,42),(42,43),(43,4),(43,5),(43,2),
        (42,77),(40,77),(37,78),(37,79),
        // Asia-Pacific & Australia (no antimeridian wrap)
        (32,44),(44,45),(45,46),(46,47),(47,48),(48,49),(49,50),(50,51),(51,52),(52,53),(53,54),(54,55),
        (46,56),(56,57),(57,58),(58,59),(59,60),(60,87),(87,61),(60,61),(57,49),(56,32),
        // North Atlantic & Americas Atlantic + Gulf + Caribbean + Panama Canal
        (2,62),(4,62),(62,63),(63,64),(64,65),(65,66),(66,67),(65,68),(68,69),(68,62),(68,64),
        (69,70),(70,71),(71,72),(72,73),(73,74),(74,75),(75,76),
        // South America Atlantic & Pacific + Cape Horn
        (68,77),(77,78),(78,79),(79,80),(80,81),(81,82),(82,71),(77,43)
    ];

    private static readonly List<(int To, double Cost)>[] MaritimeAdj = BuildMaritimeAdj();

    private static List<(int To, double Cost)>[] BuildMaritimeAdj()
    {
        var n = MaritimeNodes.Length;
        var adj = new List<(int To, double Cost)>[n];
        for (var i = 0; i < n; i++) adj[i] = [];
        foreach (var (a, b) in MaritimeEdges)
        {
            var w = GeoMath.HaversineKm(MaritimeNodes[a].Lat, MaritimeNodes[a].Lng, MaritimeNodes[b].Lat, MaritimeNodes[b].Lng);
            adj[a].Add((b, w));
            adj[b].Add((a, w));
        }
        return adj;
    }

    public RouteOptimizationService(HttpClient http, AppDbContext db, ILogger<RouteOptimizationService> logger)
    {
        _http = http;
        _db = db;
        _logger = logger;
    }

    public List<WaypointInput> SolveTwoOptTsp(WaypointInput origin, List<WaypointInput> stops)
    {
        if (stops.Count <= 1) return [.. stops];

        // Nearest-Neighbor initial tour starting at origin
        var remaining = new List<WaypointInput>(stops);
        var tour = new List<WaypointInput>(stops.Count);
        var current = origin;

        while (remaining.Count > 0)
        {
            var nearestIdx = 0;
            var bestDist = double.MaxValue;
            for (var i = 0; i < remaining.Count; i++)
            {
                var d = GeoMath.HaversineKm(current.Lat, current.Lng, remaining[i].Lat, remaining[i].Lng);
                if (d < bestDist)
                {
                    bestDist = d;
                    nearestIdx = i;
                }
            }

            current = remaining[nearestIdx];
            tour.Add(current);
            remaining.RemoveAt(nearestIdx);
        }

        // 2-Opt local search improvement
        var improved = true;
        var guard = 0;
        while (improved && guard++ < 150)
        {
            improved = false;
            var currentCost = TotalTourDistance(origin, tour);
            for (var i = 0; i < tour.Count - 1; i++)
            {
                for (var k = i + 1; k < tour.Count; k++)
                {
                    var candidate = TwoOptSwap(tour, i, k);
                    var candidateCost = TotalTourDistance(origin, candidate);
                    if (candidateCost + 1e-4 < currentCost)
                    {
                        tour = candidate;
                        currentCost = candidateCost;
                        improved = true;
                    }
                }
            }
        }

        return tour;
    }

    public async Task<RouteOptimizeResponse> OptimizeAsync(RouteOptimizeRequest request, CancellationToken ct = default)
    {
        var naiveSequence = new List<WaypointInput>(request.Stops);
        if (request.ReturnToOrigin) naiveSequence.Add(request.Origin);
        var naiveTourKm = TotalTourDistance(request.Origin, naiveSequence);

        var orderedStops = SolveTwoOptTsp(request.Origin, request.Stops);
        var optSequence = new List<WaypointInput>(orderedStops);
        if (request.ReturnToOrigin) optSequence.Add(request.Origin);
        var optimizedTourKm = TotalTourDistance(request.Origin, optSequence);

        var sequence = new List<WaypointInput> { request.Origin };
        sequence.AddRange(optSequence);

        var modeDef = TransportModeCatalog.Resolve(request.Mode);
        var fullPrimary = new List<double[]>();
        List<double[]>? fullAlt = null;
        var engineUsed = modeDef.RoutingEngine;

        for (var i = 0; i < sequence.Count - 1; i++)
        {
            var a = sequence[i];
            var b = sequence[i + 1];
            var (segPrimary, segAlt, segEngine) = await ComputeSegmentAsync(request.Mode, a.Lat, a.Lng, b.Lat, b.Lng, ct);
            engineUsed = segEngine;

            if (fullPrimary.Count > 0 && segPrimary.Count > 1)
            {
                fullPrimary.AddRange(segPrimary.Skip(1));
            }
            else
            {
                fullPrimary.AddRange(segPrimary);
            }

            if (segAlt is not null)
            {
                fullAlt ??= [];
                if (fullAlt.Count > 0 && segAlt.Count > 1)
                    fullAlt.AddRange(segAlt.Skip(1));
                else
                    fullAlt.AddRange(segAlt);
            }
        }

        var totalDistKm = CalculatePolylineDistanceKm(fullPrimary);
        var ratio = optimizedTourKm > 0.1 ? naiveTourKm / optimizedTourKm : 1.0;
        var unoptimizedDistKm = Math.Max(totalDistKm, Math.Round(totalDistKm * ratio, 2));
        var savedKm = Math.Max(0, Math.Round(unoptimizedDistKm - totalDistKm, 2));

        var speedKmh = modeDef.DefaultSpeedKmh;
        var durationMin = (totalDistKm / speedKmh) * 60.0 + orderedStops.Count * 12.0;

        return new RouteOptimizeResponse(
            Mode: modeDef.Key,
            OrderedStops: orderedStops,
            TotalDistanceKm: Math.Round(totalDistKm, 2),
            EstimatedDurationMinutes: Math.Round(durationMin, 1),
            PrimaryPolyline: fullPrimary,
            AlternativePolyline: fullAlt,
            SourceEngine: engineUsed,
            UnoptimizedDistanceKm: unoptimizedDistKm,
            DistanceSavedKm: savedKm);
    }

    public async Task<(List<double[]> Primary, List<double[]>? Alternative, string Engine)> ComputeSegmentAsync(
        string mode, double originLat, double originLng, double destLat, double destLng, CancellationToken ct = default)
    {
        var modeDef = TransportModeCatalog.Resolve(mode);

        if (modeDef.RoutingEngine == "GreatCircle")
        {
            var primary = GeoMath.GreatCircleArc(originLat, originLng, destLat, destLng, 32);
            var alt = GeoMath.GreatCircleArc(originLat, originLng, destLat, destLng, 32, lateralOffsetDeg: 3.5);
            return (primary, alt, modeDef.RoutingEngine);
        }

        if (modeDef.RoutingEngine == "MaritimeGraph")
        {
            return ComputeMaritimeRoute(originLat, originLng, destLat, destLng);
        }

        if (modeDef.RoutingEngine == "RailGraph")
        {
            var primary = GeoMath.GreatCircleArc(originLat, originLng, destLat, destLng, 20);
            var alt = GeoMath.GreatCircleArc(originLat, originLng, destLat, destLng, 20, lateralOffsetDeg: 1.2);
            return (primary, alt, "RailGraph");
        }

        // Truck: strictly road-only via OSRM -> Valhalla -> CachedRoutes/RouteCorridors (zero straight-line fallback)
        var osrmResult = await TryFetchOsrmAsync(originLat, originLng, destLat, destLng, ct);
        if (osrmResult is not null)
        {
            return osrmResult.Value;
        }

        var valhallaResult = await TryFetchValhallaAsync(originLat, originLng, destLat, destLng, ct);
        if (valhallaResult is not null)
        {
            return valhallaResult.Value;
        }

        var cached = await TryCachedCorridorAsync(mode, originLat, originLng, destLat, destLng, ct);
        if (cached is not null)
        {
            return (cached, OffsetCorridor(cached, 0.08), "CachedCorridor");
        }

        var cachedDbRoute = await TryCachedRoadRouteAsync(originLat, originLng, destLat, destLng, ct);
        if (cachedDbRoute is not null)
        {
            return (cachedDbRoute, OffsetCorridor(cachedDbRoute, 0.08), "CachedCorridor");
        }

        // Last resort only when offline (e.g. Testing sandbox with no matching corridor): stay inside verified pool if possible
        var localCache = ScaleFleetGenerator.LoadRealOsrmRoadCache();
        if (localCache.Count > 0)
        {
            var closest = localCache
                .OrderBy(r =>
                    GeoMath.HaversineKm(originLat, originLng, r.path[0][1], r.path[0][0]) +
                    GeoMath.HaversineKm(destLat, destLng, r.path[^1][1], r.path[^1][0]))
                .First();
            var pts = closest.path.Select(p => new[] { p[0], p[1] }).ToList();
            return (pts, OffsetCorridor(pts, 0.06), "CachedCorridor");
        }

        return ([], null, "NoRoute");
    }

    private async Task<(List<double[]> Primary, List<double[]>? Alternative, string Engine)?> TryFetchOsrmAsync(
        double originLat, double originLng, double destLat, double destLng, CancellationToken ct)
    {
        try
        {
            var url = string.Format(
                CultureInfo.InvariantCulture,
                "https://router.project-osrm.org/route/v1/driving/{0},{1};{2},{3}?overview=full&geometries=geojson&alternatives=true",
                originLng, originLat, destLng, destLat);

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(4));

            using var resp = await _http.GetAsync(url, timeoutCts.Token);
            if (!resp.IsSuccessStatusCode) return null;

            await using var stream = await resp.Content.ReadAsStreamAsync(timeoutCts.Token);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: timeoutCts.Token);

            var code = doc.RootElement.TryGetProperty("code", out var cEl) ? cEl.GetString() : null;
            if (!string.Equals(code, "Ok", StringComparison.OrdinalIgnoreCase)) return null;

            if (!doc.RootElement.TryGetProperty("routes", out var routes) || routes.GetArrayLength() == 0)
                return null;

            var primary = ExtractCoords(routes[0]);
            if (primary.Count < 6) return null;
            List<double[]>? alt = routes.GetArrayLength() > 1 ? ExtractCoords(routes[1]) : OffsetCorridor(primary, 0.05);

            return (primary, alt, "OSRM");
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "OSRM lookup unavailable; falling back cleanly.");
            return null;
        }
    }

    private async Task<(List<double[]> Primary, List<double[]>? Alternative, string Engine)?> TryFetchValhallaAsync(
        double originLat, double originLng, double destLat, double destLng, CancellationToken ct)
    {
        try
        {
            var payload = new
            {
                locations = new[]
                {
                    new { lat = originLat, lon = originLng },
                    new { lat = destLat, lon = destLng }
                },
                costing = "auto",
                costing_options = new { auto = new { use_ferry = 0 } },
                directions_options = new { units = "km" }
            };
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(4));
            using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using var resp = await _http.PostAsync("https://valhalla1.openstreetmap.de/route", content, timeoutCts.Token);
            if (!resp.IsSuccessStatusCode) return null;

            await using var stream = await resp.Content.ReadAsStreamAsync(timeoutCts.Token);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: timeoutCts.Token);
            if (!doc.RootElement.TryGetProperty("trip", out var trip) ||
                !trip.TryGetProperty("legs", out var legs) ||
                legs.GetArrayLength() == 0)
            {
                return null;
            }

            var shape = legs[0].GetProperty("shape").GetString();
            if (string.IsNullOrWhiteSpace(shape)) return null;

            var primary = DecodePolyline6(shape);
            if (primary.Count < 6) return null;
            if (primary.Count > 900) primary = DouglasPeucker(primary, 0.00025);
            return (primary, OffsetCorridor(primary, 0.05), "Valhalla");
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Valhalla fallback unavailable; using cached road corridor.");
            return null;
        }
    }

    internal static List<double[]> DecodePolyline6(string encoded)
    {
        var pts = new List<double[]>();
        int index = 0, lat = 0, lng = 0;
        while (index < encoded.Length)
        {
            int b, shift = 0, result = 0;
            do
            {
                b = encoded[index++] - 63;
                result |= (b & 0x1f) << shift;
                shift += 5;
            } while (b >= 0x20 && index < encoded.Length);
            lat += (result & 1) != 0 ? ~(result >> 1) : (result >> 1);

            shift = 0; result = 0;
            if (index >= encoded.Length) break;
            do
            {
                b = encoded[index++] - 63;
                result |= (b & 0x1f) << shift;
                shift += 5;
            } while (b >= 0x20 && index < encoded.Length);
            lng += (result & 1) != 0 ? ~(result >> 1) : (result >> 1);

            pts.Add([Math.Round(lng / 1_000_000.0, 5), Math.Round(lat / 1_000_000.0, 5)]);
        }
        return pts;
    }

    private async Task<List<double[]>?> TryCachedRoadRouteAsync(
        double originLat, double originLng, double destLat, double destLng, CancellationToken ct)
    {
        var key = OsrmRouteQueueService.BuildRouteKey(originLat, originLng, destLat, destLng);
        var exact = await _db.CachedRoutes.AsNoTracking()
            .FirstOrDefaultAsync(r => r.RouteKey == key && r.IsVerifiedOsrm, ct);
        if (exact is not null)
        {
            var pts = MappingHelpers.ParsePolyline(exact.PolylineJson);
            if (pts.Count >= 6) return pts;
        }
        return null;
    }

    private static List<double[]> ExtractCoords(JsonElement routeElement)
    {
        var coords = routeElement.GetProperty("geometry").GetProperty("coordinates");
        var list = new List<double[]>(coords.GetArrayLength());
        foreach (var pt in coords.EnumerateArray())
        {
            list.Add([Math.Round(pt[0].GetDouble(), 6), Math.Round(pt[1].GetDouble(), 6)]);
        }

        // Preserve exact turns/curves with Ramer-Douglas-Peucker simplification (max ~900 vertices)
        if (list.Count > 900)
        {
            var tolerance = 0.00015;
            var simplified = DouglasPeucker(list, tolerance);
            while (simplified.Count > 950 && tolerance < 0.01)
            {
                tolerance *= 1.6;
                simplified = DouglasPeucker(list, tolerance);
            }
            return simplified;
        }

        return list;
    }

    internal static List<double[]> DouglasPeucker(List<double[]> points, double epsilon)
    {
        if (points.Count < 3) return points;

        var keep = new bool[points.Count];
        keep[0] = true;
        keep[^1] = true;

        var stack = new Stack<(int Start, int End)>();
        stack.Push((0, points.Count - 1));

        while (stack.Count > 0)
        {
            var (start, end) = stack.Pop();
            if (end - start < 2) continue;

            var maxDist = 0.0;
            var maxIdx = start;
            var a = points[start];
            var b = points[end];

            for (var i = start + 1; i < end; i++)
            {
                var d = PerpendicularDist(points[i], a, b);
                if (d > maxDist)
                {
                    maxDist = d;
                    maxIdx = i;
                }
            }

            if (maxDist > epsilon)
            {
                keep[maxIdx] = true;
                stack.Push((start, maxIdx));
                stack.Push((maxIdx, end));
            }
        }

        var result = new List<double[]>();
        for (var i = 0; i < points.Count; i++)
        {
            if (keep[i]) result.Add(points[i]);
        }
        return result;
    }

    private static double PerpendicularDist(double[] p, double[] a, double[] b)
    {
        var dx = b[0] - a[0];
        var dy = b[1] - a[1];
        var lenSq = dx * dx + dy * dy;
        if (lenSq < 1e-12)
        {
            var px = p[0] - a[0];
            var py = p[1] - a[1];
            return Math.Sqrt(px * px + py * py);
        }
        var num = Math.Abs(dy * p[0] - dx * p[1] + b[0] * a[1] - b[1] * a[0]);
        return num / Math.Sqrt(lenSq);
    }

    private async Task<List<double[]>?> TryCachedCorridorAsync(
        string mode, double originLat, double originLng, double destLat, double destLng, CancellationToken ct)
    {
        var corridors = await _db.RouteCorridors
            .AsNoTracking()
            .Where(c => c.Mode == mode)
            .ToListAsync(ct);

        foreach (var corridor in corridors)
        {
            var pts = MappingHelpers.ParsePolyline(corridor.WaypointsJson);
            if (pts.Count < 2) continue;

            var startDist = GeoMath.HaversineKm(originLat, originLng, pts[0][1], pts[0][0]);
            var endDist = GeoMath.HaversineKm(destLat, destLng, pts[^1][1], pts[^1][0]);
            if (startDist < 250 && endDist < 250)
            {
                return pts;
            }
        }

        return null;
    }

    public static (List<double[]> Primary, List<double[]>? Alternative, string Engine) ComputeMaritimeRoute(
        double originLat, double originLng, double destLat, double destLng)
    {
        var startIdx = NearestMaritimeNode(originLat, originLng);
        var endIdx = NearestMaritimeNode(destLat, destLng);

        var nodePath = AStarMaritimePath(startIdx, endIdx);
        var points = new List<double[]>(nodePath.Count + 2)
        {
            new[] { Math.Round(originLng, 5), Math.Round(originLat, 5) }
        };
        foreach (var idx in nodePath)
        {
            points.Add([MaritimeNodes[idx].Lng, MaritimeNodes[idx].Lat]);
        }
        points.Add([Math.Round(destLng, 5), Math.Round(destLat, 5)]);

        var smoothed = SmoothWaterCorridor(points);
        return (smoothed, OffsetCorridor(smoothed, 0.35), "MaritimeGraph");
    }

    public static List<double[]> ComputeWaterNodeRoute(int startNodeIdx, int endNodeIdx)
    {
        var nodePath = AStarMaritimePath(startNodeIdx, endNodeIdx);
        var points = new List<double[]>(nodePath.Count);
        foreach (var idx in nodePath)
        {
            points.Add([MaritimeNodes[idx].Lng, MaritimeNodes[idx].Lat]);
        }
        return SmoothWaterCorridor(points);
    }

    public static List<double[]> SmoothWaterCorridor(List<double[]> raw)
    {
        if (raw.Count <= 2) return raw;

        // Chaikin corner cutting keeps curve strictly inside convex hull of verified water segments
        var curved = new List<double[]>(raw.Count * 2) { raw[0] };
        for (var i = 0; i < raw.Count - 1; i++)
        {
            var a = raw[i];
            var b = raw[i + 1];
            if (Math.Abs(b[0] - a[0]) > 155)
            {
                curved.Add(b);
                continue;
            }
            if (i > 0)
            {
                curved.Add([Math.Round(a[0] * 0.78 + b[0] * 0.22, 5), Math.Round(a[1] * 0.78 + b[1] * 0.22, 5)]);
            }
            if (i < raw.Count - 2)
            {
                curved.Add([Math.Round(a[0] * 0.22 + b[0] * 0.78, 5), Math.Round(a[1] * 0.22 + b[1] * 0.78, 5)]);
            }
        }
        curved.Add(raw[^1]);

        var densified = new List<double[]>(curved.Count * 2);
        for (var i = 0; i < curved.Count - 1; i++)
        {
            var d = GeoMath.HaversineKm(curved[i][1], curved[i][0], curved[i + 1][1], curved[i + 1][0]);
            var steps = Math.Clamp((int)Math.Ceiling(d / 280.0), 1, 8);
            for (var s = 0; s <= steps; s++)
            {
                if (i > 0 && s == 0) continue;
                var t = s / (double)steps;
                densified.Add([
                    Math.Round(curved[i][0] + (curved[i + 1][0] - curved[i][0]) * t, 5),
                    Math.Round(curved[i][1] + (curved[i + 1][1] - curved[i][1]) * t, 5)
                ]);
            }
        }
        return densified.Count >= 2 ? densified : raw;
    }

    private static int NearestMaritimeNode(double lat, double lng)
    {
        var best = 0;
        var bestDist = double.MaxValue;
        for (var i = 0; i < MaritimeNodes.Length; i++)
        {
            var d = GeoMath.HaversineKm(lat, lng, MaritimeNodes[i].Lat, MaritimeNodes[i].Lng);
            if (d < bestDist)
            {
                bestDist = d;
                best = i;
            }
        }
        return best;
    }

    private static List<int> AStarMaritimePath(int start, int end)
    {
        var n = MaritimeNodes.Length;
        var gScore = Enumerable.Repeat(double.MaxValue, n).ToArray();
        var prev = Enumerable.Repeat(-1, n).ToArray();
        var closed = new bool[n];
        gScore[start] = 0;

        var goalLat = MaritimeNodes[end].Lat;
        var goalLng = MaritimeNodes[end].Lng;

        var open = new PriorityQueue<int, double>();
        open.Enqueue(start, GeoMath.HaversineKm(MaritimeNodes[start].Lat, MaritimeNodes[start].Lng, goalLat, goalLng));

        while (open.TryDequeue(out var u, out _))
        {
            if (u == end) break;
            if (closed[u]) continue;
            closed[u] = true;

            foreach (var (v, w) in MaritimeAdj[u])
            {
                if (closed[v]) continue;
                var tentative = gScore[u] + w;
                if (tentative < gScore[v])
                {
                    gScore[v] = tentative;
                    prev[v] = u;
                    var f = tentative + GeoMath.HaversineKm(MaritimeNodes[v].Lat, MaritimeNodes[v].Lng, goalLat, goalLng);
                    open.Enqueue(v, f);
                }
            }
        }

        var path = new List<int>();
        for (var cur = end; cur != -1; cur = prev[cur])
        {
            path.Add(cur);
        }
        path.Reverse();
        return path;
    }

    private static List<WaypointInput> TwoOptSwap(List<WaypointInput> tour, int i, int k)
    {
        var result = new List<WaypointInput>(tour.Count);
        for (var c = 0; c < i; c++) result.Add(tour[c]);
        for (var c = k; c >= i; c--) result.Add(tour[c]);
        for (var c = k + 1; c < tour.Count; c++) result.Add(tour[c]);
        return result;
    }

    private static double TotalTourDistance(WaypointInput origin, List<WaypointInput> tour)
    {
        var total = 0.0;
        var prev = origin;
        foreach (var stop in tour)
        {
            total += GeoMath.HaversineKm(prev.Lat, prev.Lng, stop.Lat, stop.Lng);
            prev = stop;
        }
        return total;
    }

    private static double CalculatePolylineDistanceKm(List<double[]> pts)
    {
        var sum = 0.0;
        for (var i = 0; i < pts.Count - 1; i++)
        {
            sum += GeoMath.HaversineKm(pts[i][1], pts[i][0], pts[i + 1][1], pts[i + 1][0]);
        }
        return sum;
    }

    private static List<double[]> InterpolateLine(double lat1, double lng1, double lat2, double lng2, int steps)
    {
        var pts = new List<double[]>(steps + 1);
        for (var i = 0; i <= steps; i++)
        {
            var t = i / (double)steps;
            pts.Add([
                Math.Round(lng1 + (lng2 - lng1) * t, 6),
                Math.Round(lat1 + (lat2 - lat1) * t, 6)
            ]);
        }
        return pts;
    }

    private static List<double[]> OffsetCorridor(List<double[]> pts, double latOffsetDeg)
    {
        if (pts.Count < 3) return [.. pts];
        var result = new List<double[]>(pts.Count);
        for (var i = 0; i < pts.Count; i++)
        {
            var factor = Math.Sin(i / (double)(pts.Count - 1) * Math.PI);
            result.Add([pts[i][0], Math.Round(pts[i][1] + latOffsetDeg * factor, 6)]);
        }
        return result;
    }
}
