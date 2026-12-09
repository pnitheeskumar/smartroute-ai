using System.Text.Json;
using SmartRouteAI.Api.ML;
using SmartRouteAI.Api.Models;

namespace SmartRouteAI.Api.Services;

internal sealed record CachedOsrmRoute(
    string originCountry,
    string destCountry,
    string originName,
    string destinationName,
    double distanceKm,
    List<List<double>> path
);

internal sealed record CachedSeaRoute(
    string originName,
    string destinationName,
    string originCountry,
    string destCountry,
    double distanceKm,
    bool isWaterVerified,
    List<List<double>> path
);

internal sealed record VerifiedRoadPoolEntry(
    string OriginName,
    string DestName,
    double DistanceKm,
    string Landmass,
    List<double[]> Path
);

internal sealed record VerifiedSeaPoolEntry(
    string OriginName,
    string DestName,
    double DistanceKm,
    List<double[]> Path
);

internal static class ScaleFleetGenerator
{
    public const int TargetTrucks = 250;
    public const int TargetFlights = 50;
    public const int TargetShips = 20;

    private static readonly Lazy<List<VerifiedSeaPoolEntry>> LazySeaPool = new(LoadVerifiedSeaRoutesPool);

    private static readonly string[] SyntheticFirstNames =
    [
        "Liam", "Noah", "Ethan", "Mason", "Lucas", "Logan", "Oliver", "James", "Aiden", "Caleb",
        "Maya", "Sofia", "Aria", "Elena", "Chloe", "Nora", "Zara", "Amina", "Priya", "Mei",
        "Carlos", "Mateo", "Diego", "Henrik", "Soren", "Lukas", "Tariq", "Omar", "Kenji", "Haruto",
        "Ananya", "Rohan", "Vikram", "Arjun", "Gabriel", "Claire", "Camille", "Hanna", "Klara", "Nadia"
    ];

    private static readonly string[] SyntheticLastNames =
    [
        "Vance", "Thorne", "Kowalski", "Lindqvist", "Moreau", "Takahashi", "Patel", "Sharma", "Nair",
        "Alvarez", "Mendez", "Farouk", "Zayed", "Berg", "Weber", "Chen", "Zhang", "O'Connor", "Singh",
        "Verma", "Van Dijk", "Rossi", "Silva", "Keller", "Bauer", "Fischer", "Kim", "Park", "Tanaka"
    ];

    public static List<VerifiedSeaPoolEntry> SeaRoutePool => LazySeaPool.Value;

    public static List<VerifiedRoadPoolEntry> BuildVerifiedRoadPool(IReadOnlyDictionary<string, CachedRoute>? dbCachedRoutes)
    {
        var pool = new List<VerifiedRoadPoolEntry>(1200);
        var seenPairs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (dbCachedRoutes is not null)
        {
            foreach (var r in dbCachedRoutes.Values)
            {
                if (!r.IsVerifiedOsrm) continue;
                var pts = MappingHelpers.ParsePolyline(r.PolylineJson);
                if (!GeoMath.IsValidRouteGeometry(pts, 20)) continue;
                if (WorldCountryHubCatalog.IsNorthKorea(null, r.OriginName, pts[0][1], pts[0][0]) ||
                    WorldCountryHubCatalog.IsNorthKorea(null, r.DestName, pts[^1][1], pts[^1][0])) continue;

                var rounded = pts.Select(p => new[] { Math.Round(p[0], 5), Math.Round(p[1], 5) }).ToList();
                var key = $"{r.OriginName}->{r.DestName}";
                if (!seenPairs.Add(key)) continue;

                pool.Add(new VerifiedRoadPoolEntry(
                    r.OriginName,
                    r.DestName,
                    r.DistanceKm > 5 ? r.DistanceKm : PolyDistance(rounded),
                    GlobalGeoDataCatalog.InferLandmass(rounded[0][1], rounded[0][0]),
                    rounded));
            }
        }

        foreach (var r in LoadRealOsrmRoadCache())
        {
            var pts = r.path
                .Where(p => p.Count >= 2 && !WorldCountryHubCatalog.IsNorthKorea(null, null, p[1], p[0]))
                .Select(p => new[] { Math.Round(p[0], 5), Math.Round(p[1], 5) })
                .ToList();
            if (!GeoMath.IsValidRouteGeometry(pts, 20)) continue;

            var key = $"{r.originName}->{r.destinationName}";
            if (!seenPairs.Add(key)) continue;

            pool.Add(new VerifiedRoadPoolEntry(
                r.originName,
                r.destinationName,
                r.distanceKm > 5 ? r.distanceKm : PolyDistance(pts),
                GlobalGeoDataCatalog.InferLandmass(pts[0][1], pts[0][0]),
                pts));
        }

        return pool;
    }

    public static List<AgentRuntime> BuildRemainingGlobalFleet(
        IReadOnlyCollection<AgentRuntime> existingAgents,
        IDelayPredictionService delayService,
        IReadOnlyDictionary<string, CachedRoute>? dbCachedRoutes = null,
        Action<OsrmUpgradeJob>? enqueueOsrmUpgrade = null,
        List<VerifiedRoadPoolEntry>? roadPoolOut = null)
    {
        var existingCallsigns = existingAgents
            .Select(a => a.Callsign)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var usedRoutePairs = existingAgents
            .Where(a => !string.IsNullOrWhiteSpace(a.OriginName) && !string.IsNullOrWhiteSpace(a.DestinationName))
            .Select(a => $"{a.OriginName}->{a.DestinationName}")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var trucksNeeded = Math.Max(0, TargetTrucks - existingAgents.Count(a => a.Type == "Truck"));
        var flightsNeeded = Math.Max(0, TargetFlights - existingAgents.Count(a => a.Type == "Flight"));
        var shipsNeeded = Math.Max(0, TargetShips - existingAgents.Count(a => a.Type == "Ship"));

        var generated = new List<AgentRuntime>(trucksNeeded + flightsNeeded + shipsNeeded);
        var nextId = 100_001;
        var rng = Random.Shared;

        // 1. 250 Trucks strictly on verified OSRM/Valhalla >=20-vertex road polylines (ZERO straight-line fallbacks)
        if (trucksNeeded > 0)
        {
            var roadPool = BuildVerifiedRoadPool(dbCachedRoutes);
            if (roadPoolOut is not null)
            {
                roadPoolOut.Clear();
                roadPoolOut.AddRange(roadPool);
            }

            BuildStrictRoadTruckFleet(
                generated,
                ref nextId,
                trucksNeeded,
                existingCallsigns,
                usedRoutePairs,
                delayService,
                roadPool,
                enqueueOsrmUpgrade,
                rng);
        }

        // 2. 50 Flights: Random OurAirports pairs (300-13,000 km) + >=80 SLERP waypoints + 10,000m cruise profile
        if (flightsNeeded > 0)
        {
            BuildFlightFleet(
                generated,
                ref nextId,
                flightsNeeded,
                existingCallsigns,
                usedRoutePairs,
                delayService,
                rng);
        }

        // 3. 20 Ships strictly on verified Eurostat MARNET ocean routes (IsWaterVerified == true, 0% land crossing)
        if (shipsNeeded > 0)
        {
            BuildStrictSeaShipFleet(
                generated,
                ref nextId,
                shipsNeeded,
                existingCallsigns,
                usedRoutePairs,
                delayService,
                rng);
        }

        return generated;
    }

    private static void BuildStrictRoadTruckFleet(
        List<AgentRuntime> target,
        ref int nextId,
        int needed,
        HashSet<string> existingCallsigns,
        HashSet<string> usedRoutePairs,
        IDelayPredictionService delayService,
        List<VerifiedRoadPoolEntry> roadPool,
        Action<OsrmUpgradeJob>? enqueueOsrmUpgrade,
        Random rng)
    {
        if (roadPool.Count == 0) return;

        var truckDef = TransportModeCatalog.Resolve("Truck");
        var drivers = BuildSyntheticOperatorPool("Driver", "CDL", Math.Max(needed, 260), 10_000);
        ShuffleInPlace(drivers, rng);

        var shuffledPool = new List<VerifiedRoadPoolEntry>(roadPool);
        ShuffleInPlace(shuffledPool, rng);

        var created = 0;
        var seq = 1;

        for (var pass = 0; pass < 2 && created < needed; pass++)
        {
            for (var i = 0; i < shuffledPool.Count && created < needed; i++)
            {
                var r = shuffledPool[i];
                var reverse = pass == 1 ? true : rng.Next(2) == 1;
                var oName = reverse ? r.DestName : r.OriginName;
                var dName = reverse ? r.OriginName : r.DestName;
                if (!usedRoutePairs.Add($"{oName}->{dName}"))
                {
                    oName = reverse ? r.OriginName : r.DestName;
                    dName = reverse ? r.DestName : r.OriginName;
                    if (!usedRoutePairs.Add($"{oName}->{dName}")) continue;
                }

                var callsign = NextUniqueCallsign(existingCallsigns, ref seq, "TRK-UPS-", "D4");
                var (segIdx, frac, forward, lat, lng, heading) = ComputeRandomProgressPose(r.Path, !reverse, rng);
                var op = drivers[created % drivers.Count];
                var speed = Math.Round(truckDef.DefaultSpeedKmh + ((created % 7) - 3) * 3.0, 1);
                var transportId = nextId++;

                var pred = delayService.Predict(new PredictDelayRequest(
                    null, transportId, "Truck", Math.Max(20, r.DistanceKm), 0.22, 0.14, 520 + (created % 10) * 120, 12, 2, op.ExperienceYears));

                target.Add(new AgentRuntime
                {
                    TransportId = transportId,
                    IsPersistent = false,
                    IsRoadVerified = true,
                    Callsign = callsign,
                    RegistrationId = $"UPS-R{seq:D4}",
                    Type = truckDef.Key,
                    Landmass = r.Landmass,
                    Operator = op,
                    Lat = lat,
                    Lng = lng,
                    Heading = heading,
                    BaseCruisingSpeedKmh = speed,
                    CurrentSpeedKmh = speed,
                    AltitudeMeters = truckDef.DefaultAltitudeMeters,
                    CruiseAltitudeMeters = truckDef.DefaultAltitudeMeters,
                    Status = "EnRoute",
                    HazardSensitivity = truckDef.HazardSensitivity,
                    OriginName = oName,
                    DestinationName = dName,
                    CargoWeightKg = 420 + (created % 12) * 130,
                    ActivePath = r.Path,
                    SegmentIndex = segIdx,
                    SegmentFraction = frac,
                    ForwardDirection = forward,
                    TotalPathDistanceKm = Math.Round(r.DistanceKm, 2),
                    LatestPrediction = pred
                });
                created++;
            }
        }

        // Continuously expand the MSSQL CachedRoutes pool using random GeoNames landmass city pairs (80-1,800 km)
        if (enqueueOsrmUpgrade is not null && GlobalGeoDataCatalog.Cities.Count >= 2)
        {
            var cities = GlobalGeoDataCatalog.Cities;
            for (var i = 0; i < 120; i++)
            {
                var orig = cities[rng.Next(cities.Count)];
                var dest = GlobalGeoDataCatalog.PickReachableCity(orig.Lat, orig.Lng, orig.Landmass, rng, 80, 1800);
                if (dest is null) continue;
                enqueueOsrmUpgrade(new OsrmUpgradeJob(
                    0, orig.DisplayName, orig.Lat, orig.Lng, dest.DisplayName, dest.Lat, dest.Lng, orig.Landmass));
            }
        }
    }

    private static void BuildFlightFleet(
        List<AgentRuntime> target,
        ref int nextId,
        int needed,
        HashSet<string> existingCallsigns,
        HashSet<string> usedRoutePairs,
        IDelayPredictionService delayService,
        Random rng)
    {
        var flightDef = TransportModeCatalog.Resolve("Flight");
        var pilots = BuildSyntheticOperatorPool("Pilot", "ATPL", Math.Max(needed, 80), 20_000);
        ShuffleInPlace(pilots, rng);

        var airports = GlobalGeoDataCatalog.Airports;
        var created = 0;
        var seq = 1;
        var attempts = 0;
        var maxAttempts = Math.Max(2000, needed * 25);

        while (created < needed && airports.Count >= 2 && attempts++ < maxAttempts)
        {
            var a = airports[rng.Next(airports.Count)];
            var b = GlobalGeoDataCatalog.PickRandomAirport(a.Lat, a.Lng, rng, 300, 13000);
            if (b is null) continue;

            var oName = a.DisplayName;
            var dName = b.DisplayName;
            if (!usedRoutePairs.Add($"{oName}->{dName}")) continue;

            var dist = GeoMath.HaversineKm(a.Lat, a.Lng, b.Lat, b.Lng);
            var steps = Math.Clamp((int)Math.Ceiling(dist / 120.0), 80, 120); // >= 80 SLERP waypoints per flight
            var pts = GeoMath.GreatCircleArc(a.Lat, a.Lng, b.Lat, b.Lng, steps);
            if (pts.Count < 80 || CrossesDateline(pts)) continue;

            var totalKm = PolyDistance(pts);
            var callsign = NextUniqueCallsign(existingCallsigns, ref seq, "FLT-UPS-", "D3");
            var (segIdx, frac, forward, lat, lng, heading) = ComputeRandomProgressPose(pts, true, rng);
            var op = pilots[created % pilots.Count];
            var speed = Math.Round(flightDef.DefaultSpeedKmh + ((created % 5) - 2) * 15.0, 1);
            var cruiseAlt = 9600.0 + (created % 6) * 400.0; // ~10,000m cruise
            var transportId = nextId++;

            var pred = delayService.Predict(new PredictDelayRequest(
                null, transportId, "Flight", Math.Max(300, totalKm), 0.18, 0.12, 16000, 14, 1, op.ExperienceYears));

            var agent = new AgentRuntime
            {
                TransportId = transportId,
                IsPersistent = false,
                Callsign = callsign,
                RegistrationId = $"N{300 + seq}UP",
                Type = flightDef.Key,
                Operator = op,
                Lat = lat,
                Lng = lng,
                Heading = heading,
                BaseCruisingSpeedKmh = speed,
                CurrentSpeedKmh = speed,
                CruiseAltitudeMeters = cruiseAlt,
                AltitudeMeters = cruiseAlt,
                Status = "EnRoute",
                HazardSensitivity = flightDef.HazardSensitivity,
                OriginName = oName,
                DestinationName = dName,
                CargoWeightKg = 14000 + (created % 10) * 2200,
                ActivePath = pts,
                SegmentIndex = segIdx,
                SegmentFraction = frac,
                ForwardDirection = forward,
                TotalPathDistanceKm = Math.Round(totalKm, 2),
                LatestPrediction = pred
            };
            agent.AltitudeMeters = ComputeFlightProfileAltitude(agent);
            target.Add(agent);
            created++;
        }
    }

    private static void BuildStrictSeaShipFleet(
        List<AgentRuntime> target,
        ref int nextId,
        int needed,
        HashSet<string> existingCallsigns,
        HashSet<string> usedRoutePairs,
        IDelayPredictionService delayService,
        Random rng)
    {
        var seaPool = new List<VerifiedSeaPoolEntry>(SeaRoutePool);
        ShuffleInPlace(seaPool, rng);

        var shipDef = TransportModeCatalog.Resolve("Ship");
        var captains = BuildSyntheticOperatorPool("Captain", "MM", Math.Max(needed, 40), 30_000);
        ShuffleInPlace(captains, rng);

        var created = 0;
        var seq = 1;

        for (var i = 0; i < seaPool.Count && created < needed; i++)
        {
            var r = seaPool[i];
            var reverse = rng.Next(2) == 1;
            var oName = reverse ? r.DestName : r.OriginName;
            var dName = reverse ? r.OriginName : r.DestName;
            if (!usedRoutePairs.Add($"{oName}->{dName}"))
            {
                oName = reverse ? r.OriginName : r.DestName;
                dName = reverse ? r.DestName : r.OriginName;
                if (!usedRoutePairs.Add($"{oName}->{dName}")) continue;
            }

            var callsign = NextUniqueCallsign(existingCallsigns, ref seq, "SHP-OCN-", "D3");
            var (segIdx, frac, forward, lat, lng, heading) = ComputeRandomProgressPose(r.Path, !reverse, rng);
            var op = captains[created % captains.Count];
            var speed = Math.Round(shipDef.DefaultSpeedKmh + ((created % 5) - 2) * 1.5, 1);
            var transportId = nextId++;

            var pred = delayService.Predict(new PredictDelayRequest(
                null, transportId, "Ship", Math.Max(500, r.DistanceKm), 0.22, 0.16, 95000, 10, 2, op.ExperienceYears));

            target.Add(new AgentRuntime
            {
                TransportId = transportId,
                IsPersistent = false,
                IsWaterVerified = true,
                Callsign = callsign,
                RegistrationId = $"IMO-99{seq:D5}",
                Type = shipDef.Key,
                Operator = op,
                Lat = lat,
                Lng = lng,
                Heading = heading,
                BaseCruisingSpeedKmh = speed,
                CurrentSpeedKmh = speed,
                AltitudeMeters = 0,
                CruiseAltitudeMeters = 0,
                Status = "EnRoute",
                HazardSensitivity = shipDef.HazardSensitivity,
                OriginName = oName,
                DestinationName = dName,
                CargoWeightKg = 85000 + (created % 8) * 15000,
                ActivePath = r.Path,
                SegmentIndex = segIdx,
                SegmentFraction = frac,
                ForwardDirection = forward,
                TotalPathDistanceKm = Math.Round(r.DistanceKm, 2),
                LatestPrediction = pred
            });
            created++;
        }
    }

    internal static double ComputeFlightProfileAltitude(AgentRuntime agent)
    {
        if (agent.Type != "Flight") return agent.AltitudeMeters;
        var cruise = agent.CruiseAltitudeMeters > 1000 ? agent.CruiseAltitudeMeters : 10000.0;
        var frac = agent.ActivePath.Count > 1
            ? Math.Clamp((agent.SegmentIndex + agent.SegmentFraction) / Math.Max(1, agent.ActivePath.Count - 1), 0.0, 1.0)
            : 0.5;
        if (!agent.ForwardDirection) frac = 1.0 - frac;

        if (frac < 0.08) return Math.Round(150.0 + (cruise - 150.0) * (frac / 0.08), 0);
        if (frac > 0.90) return Math.Round(180.0 + (cruise - 180.0) * ((1.0 - frac) / 0.10), 0);
        return Math.Round(cruise, 0);
    }

    internal static List<CachedOsrmRoute> LoadRealOsrmRoadCache()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Data", "real_road_fleet_cache.json"),
            Path.Combine(Directory.GetCurrentDirectory(), "Data", "real_road_fleet_cache.json"),
            Path.Combine(Directory.GetCurrentDirectory(), "backend", "SmartRouteAI.Api", "Data", "real_road_fleet_cache.json")
        };

        var file = candidates.FirstOrDefault(File.Exists);
        if (file is null) return [];

        try
        {
            var json = File.ReadAllText(file);
            var parsed = JsonSerializer.Deserialize<List<CachedOsrmRoute>>(json);
            if (parsed is null) return [];
            return parsed
                .Where(r =>
                    !WorldCountryHubCatalog.IsNorthKorea(r.originCountry, r.originName, 0, 0) &&
                    !WorldCountryHubCatalog.IsNorthKorea(r.destCountry, r.destinationName, 0, 0) &&
                    r.path is { Count: >= 20 })
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    private static List<VerifiedSeaPoolEntry> LoadVerifiedSeaRoutesPool()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Data", "GeoData", "sea_routes_cache.json"),
            Path.Combine(Directory.GetCurrentDirectory(), "Data", "GeoData", "sea_routes_cache.json"),
            Path.Combine(Directory.GetCurrentDirectory(), "backend", "SmartRouteAI.Api", "Data", "GeoData", "sea_routes_cache.json")
        };

        var file = candidates.FirstOrDefault(File.Exists);
        if (file is null) return [];

        try
        {
            var json = File.ReadAllText(file);
            var parsed = JsonSerializer.Deserialize<List<CachedSeaRoute>>(json);
            if (parsed is null) return [];

            var list = new List<VerifiedSeaPoolEntry>(parsed.Count);
            foreach (var r in parsed)
            {
                if (!r.isWaterVerified || r.path is not { Count: >= 8 }) continue;
                if (WorldCountryHubCatalog.IsNorthKorea(r.originCountry, r.originName, 0, 0) ||
                    WorldCountryHubCatalog.IsNorthKorea(r.destCountry, r.destinationName, 0, 0)) continue;

                var pts = r.path.Select(p => new[] { Math.Round(p[0], 5), Math.Round(p[1], 5) }).ToList();
                if (!GeoMath.IsValidRouteGeometry(pts, 8) || CrossesDateline(pts)) continue;
                list.Add(new VerifiedSeaPoolEntry(r.originName, r.destinationName, r.distanceKm > 10 ? r.distanceKm : PolyDistance(pts), pts));
            }
            return list;
        }
        catch
        {
            return [];
        }
    }

    private static List<OperatorSummaryDto> BuildSyntheticOperatorPool(
        string roleTitle = "Driver",
        string prefix = "CDL",
        int count = 260,
        int idOffset = 10_000)
    {
        var list = new List<OperatorSummaryDto>(count);
        for (var i = 0; i < count; i++)
        {
            var fn = SyntheticFirstNames[i % SyntheticFirstNames.Length];
            var ln = SyntheticLastNames[(i * 3 + i / SyntheticFirstNames.Length) % SyntheticLastNames.Length];
            var full = roleTitle is "Captain" or "Pilot" ? $"Capt. {fn} {ln}" : $"{fn} {ln}";
            list.Add(new OperatorSummaryDto(
                Id: idOffset + i,
                FullName: full,
                RoleTitle: roleTitle,
                LicenseNumber: $"{prefix}-{(10000 + i * 37) % 99999:D5}",
                ExperienceYears: 2 + (i % 19),
                Rating: Math.Round(4.65 + (i % 34) * 0.01, 2),
                AvatarSeed: $"{fn}{ln}{idOffset + i}",
                Status: "InTransit"));
        }
        return list;
    }

    private static string NextUniqueCallsign(HashSet<string> existing, ref int seq, string prefix, string fmt)
    {
        while (true)
        {
            var code = $"{prefix}{seq.ToString(fmt)}";
            seq++;
            if (existing.Add(code)) return code;
        }
    }

    private static bool CrossesDateline(List<double[]> pts)
    {
        for (var i = 0; i < pts.Count - 1; i++)
        {
            if (Math.Abs(pts[i + 1][0] - pts[i][0]) > 155) return true;
        }
        return false;
    }

    private static double PolyDistance(List<double[]> path)
    {
        var sum = 0.0;
        for (var i = 0; i < path.Count - 1; i++)
        {
            sum += GeoMath.HaversineKm(path[i][1], path[i][0], path[i + 1][1], path[i + 1][0]);
        }
        return sum;
    }

    // Spawn each transport strictly along sequential polyline vertices at randomized starting progress 0%..95%
    private static (int SegIdx, double Frac, bool Forward, double Lat, double Lng, double Heading) ComputeRandomProgressPose(
        List<double[]> path, bool forward, Random rng)
    {
        if (path.Count < 2) return (0, 0, true, path[0][1], path[0][0], 0);
        var segCount = path.Count - 1;
        var maxSegIdx = Math.Max(0, (int)Math.Floor(segCount * 0.95));
        var segIdx = rng.Next(maxSegIdx + 1);
        var frac = rng.NextDouble() * 0.95;
        var a = path[segIdx];
        var b = path[segIdx + 1];
        var p1 = forward ? a : b;
        var p2 = forward ? b : a;
        var lat = p1[1] + (p2[1] - p1[1]) * frac;
        var lng = p1[0] + (p2[0] - p1[0]) * frac;
        var heading = Math.Round(GeoMath.BearingDegrees(p1[1], p1[0], p2[1], p2[0]), 1);
        return (segIdx, Math.Round(frac, 5), forward, Math.Round(lat, 5), Math.Round(lng, 5), heading);
    }

    private static void ShuffleInPlace<T>(IList<T> items, Random rng)
    {
        for (var i = items.Count - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }
}
