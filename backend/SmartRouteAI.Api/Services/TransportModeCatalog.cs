using System.Text.Json;

namespace SmartRouteAI.Api.Services;

public sealed record TransportModeDefinition(
    string Key,
    string Label,
    string RoutingEngine,
    double DefaultSpeedKmh,
    double DefaultAltitudeMeters,
    double HazardSensitivity,
    string[] AffectedByZones,
    double TypicalRouteKm,
    string AccentColor,
    string OperatorRoleTitle,
    double MlBaseRiskPenalty,
    bool IsMaritime = false,
    bool IsAerial = false
);

public sealed record GlobalHubDefinition(
    string Name,
    string Region,
    double Lat,
    double Lng,
    string[] Modes
);

public static class TransportModeCatalog
{
    public static readonly IReadOnlyList<TransportModeDefinition> All =
    [
        new(
            Key: "Truck",
            Label: "Heavy Freight Truck",
            RoutingEngine: "OSRM",
            DefaultSpeedKmh: 82.0,
            DefaultAltitudeMeters: 15.0,
            HazardSensitivity: 0.82,
            AffectedByZones: ["TrafficJam", "Landslide", "Flood", "Accident", "RoadBlock"],
            TypicalRouteKm: 450.0,
            AccentColor: "#38BDF8",
            OperatorRoleTitle: "Driver",
            MlBaseRiskPenalty: 12.0),
        new(
            Key: "Ship",
            Label: "Container Cargo Vessel",
            RoutingEngine: "MaritimeGraph",
            DefaultSpeedKmh: 36.0,
            DefaultAltitudeMeters: 0.0,
            HazardSensitivity: 0.78,
            AffectedByZones: ["Storm", "Flood", "PortHold", "CanalDelay", "FogBank"],
            TypicalRouteKm: 2800.0,
            AccentColor: "#2DD4BF",
            OperatorRoleTitle: "Captain",
            MlBaseRiskPenalty: 14.0,
            IsMaritime: true),
        new(
            Key: "Flight",
            Label: "Long-Haul Cargo Jet",
            RoutingEngine: "GreatCircle",
            DefaultSpeedKmh: 855.0,
            DefaultAltitudeMeters: 11200.0,
            HazardSensitivity: 0.62,
            AffectedByZones: ["Storm", "AirspaceHold", "Turbulence", "Icing"],
            TypicalRouteKm: 3200.0,
            AccentColor: "#A78BFA",
            OperatorRoleTitle: "Pilot",
            MlBaseRiskPenalty: 8.0,
            IsAerial: true),
        new(
            Key: "Rail",
            Label: "Intermodal Freight Rail",
            RoutingEngine: "RailGraph",
            DefaultSpeedKmh: 108.0,
            DefaultAltitudeMeters: 12.0,
            HazardSensitivity: 0.68,
            AffectedByZones: ["TrafficJam", "Landslide", "Flood", "Storm", "TrackHold"],
            TypicalRouteKm: 950.0,
            AccentColor: "#F59E0B",
            OperatorRoleTitle: "Rail Engineer",
            MlBaseRiskPenalty: 9.5),
        new(
            Key: "CargoDrone",
            Label: "Autonomous Cargo Drone",
            RoutingEngine: "GreatCircle",
            DefaultSpeedKmh: 96.0,
            DefaultAltitudeMeters: 180.0,
            HazardSensitivity: 0.88,
            AffectedByZones: ["Storm", "AirspaceHold", "Turbulence"],
            TypicalRouteKm: 160.0,
            AccentColor: "#EC4899",
            OperatorRoleTitle: "Drone Pilot",
            MlBaseRiskPenalty: 10.5,
            IsAerial: true)
    ];

    private static readonly Dictionary<string, TransportModeDefinition> ByKey =
        All.ToDictionary(m => m.Key, StringComparer.OrdinalIgnoreCase);

    public static TransportModeDefinition Resolve(string? mode)
    {
        if (!string.IsNullOrWhiteSpace(mode) && ByKey.TryGetValue(mode.Trim(), out var def))
        {
            return def;
        }
        return ByKey["Truck"];
    }

    public static string NormalizeKey(string? mode) => Resolve(mode).Key;

    public static bool IsZoneApplicable(string? transportMode, string? zoneType)
    {
        if (string.IsNullOrWhiteSpace(zoneType)) return false;
        var def = Resolve(transportMode);
        return def.AffectedByZones.Any(z => z.Equals(zoneType, StringComparison.OrdinalIgnoreCase));
    }

    public static readonly IReadOnlyList<GlobalHubDefinition> GlobalHubs = BuildGlobalHubs();

    private static IReadOnlyList<GlobalHubDefinition> BuildGlobalHubs()
    {
        var flagships = new (GlobalHubDefinition Hub, string[] CityAliases)[]
        {
            // North America & Latin America
            (new("Newark Port, NJ", "N. America", 40.684, -74.151, ["Truck", "Ship", "Flight", "Rail", "CargoDrone"]), ["newark"]),
            (new("Chicago Logistics Hub, IL", "N. America", 41.878, -87.629, ["Truck", "Flight", "Rail", "CargoDrone"]), ["chicago"]),
            (new("Memphis Air SuperHub, TN", "N. America", 35.042, -89.976, ["Truck", "Flight", "Rail", "CargoDrone"]), ["memphis"]),
            (new("Louisville Worldport, KY", "N. America", 38.174, -85.736, ["Truck", "Flight", "CargoDrone"]), ["louisville"]),
            (new("Los Angeles Port, CA", "N. America", 33.740, -118.264, ["Truck", "Ship", "Flight", "Rail"]), ["los angeles"]),
            (new("Dallas Intermodal Yard, TX", "N. America", 32.776, -96.797, ["Truck", "Flight", "Rail", "CargoDrone"]), ["dallas"]),
            (new("Seattle Sea-Tac Hub, WA", "N. America", 47.606, -122.332, ["Truck", "Ship", "Flight", "Rail"]), ["seattle"]),
            (new("Savannah Terminal, GA", "N. America", 32.081, -81.091, ["Truck", "Ship"]), ["savannah"]),
            (new("Toronto Pearson Freight, CA", "N. America", 43.677, -79.624, ["Truck", "Flight", "Rail"]), ["toronto"]),
            (new("Mexico City Bajio Hub, MX", "Latin America", 19.436, -99.072, ["Truck", "Flight"]), ["mexico city"]),
            (new("Santos Container Port, BR", "Latin America", -23.961, -46.333, ["Truck", "Ship", "Flight"]), ["santos"]),
            (new("Panama Colon Terminal, PA", "Latin America", 9.355, -79.900, ["Truck", "Ship", "Flight"]), ["colon", "panama colon"]),

            // Europe & UK
            (new("Port of Rotterdam, NL", "Europe", 51.924, 4.477, ["Truck", "Ship", "Rail"]), ["rotterdam"]),
            (new("Hamburg Elbe Port, DE", "Europe", 53.546, 9.966, ["Truck", "Ship", "Rail"]), ["hamburg"]),
            (new("Frankfurt Cargo City, DE", "Europe", 50.037, 8.562, ["Truck", "Flight", "Rail", "CargoDrone"]), ["frankfurt"]),
            (new("Paris CDG Logistics, FR", "Europe", 49.009, 2.548, ["Truck", "Flight", "Rail"]), ["paris"]),
            (new("Marseille Fos Terminal, FR", "Europe", 43.401, 4.888, ["Truck", "Ship"]), ["marseille"]),
            (new("London Heathrow Freight, UK", "Europe", 51.470, -0.454, ["Truck", "Flight", "Rail"]), ["london"]),
            (new("Felixstowe Port, UK", "Europe", 51.954, 1.351, ["Truck", "Ship"]), ["felixstowe"]),
            (new("Algeciras Strait Port, ES", "Europe", 36.140, -5.456, ["Truck", "Ship"]), ["algeciras"]),
            (new("Madrid Barajas Hub, ES", "Europe", 40.472, -3.560, ["Truck", "Flight", "Rail"]), ["madrid"]),
            (new("Warsaw Central Yard, PL", "Europe", 52.229, 21.012, ["Truck", "Flight", "Rail"]), ["warsaw"]),
            (new("Gdansk Deepwater Port, PL", "Europe", 54.400, 18.650, ["Truck", "Ship", "Rail"]), ["gdansk"]),

            // Middle East & Africa
            (new("Dubai Jebel Ali & DWC, UAE", "Middle East", 25.008, 55.095, ["Truck", "Ship", "Flight", "CargoDrone"]), ["dubai"]),
            (new("Jeddah Islamic Port, SA", "Middle East", 21.485, 39.152, ["Truck", "Ship", "Flight"]), ["jeddah"]),
            (new("Riyadh Dry Port, SA", "Middle East", 24.713, 46.675, ["Truck", "Flight", "Rail"]), ["riyadh"]),
            (new("Port Said Suez North, EG", "Middle East", 31.265, 32.302, ["Truck", "Ship"]), ["port said"]),
            (new("Tangier-Med Port, MA", "Africa", 35.880, -5.505, ["Truck", "Ship"]), ["tangier", "tangier-med"]),
            (new("Johannesburg OR Tambo, ZA", "Africa", -26.136, 28.241, ["Truck", "Flight"]), ["johannesburg"]),
            (new("Durban Harbour, ZA", "Africa", -29.873, 31.028, ["Truck", "Ship"]), ["durban"]),
            (new("Nairobi JKIA Cargo, KE", "Africa", -1.319, 36.927, ["Truck", "Flight"]), ["nairobi"]),

            // South Asia, East Asia & Oceania
            (new("Mumbai JNPT Nhava Sheva, IN", "South Asia", 18.949, 72.949, ["Truck", "Ship", "Flight", "Rail"]), ["mumbai"]),
            (new("Pune Chakan Auto Hub, IN", "South Asia", 18.760, 73.860, ["Truck", "Rail", "CargoDrone"]), ["pune"]),
            (new("Bengaluru Kempegowda, IN", "South Asia", 13.198, 77.706, ["Truck", "Flight", "CargoDrone"]), ["bengaluru"]),
            (new("Chennai Ennore Port, IN", "South Asia", 13.210, 80.320, ["Truck", "Ship", "Rail"]), ["chennai"]),
            (new("Delhi IGI Logistics Park, IN", "South Asia", 28.556, 77.100, ["Truck", "Flight", "Rail"]), ["delhi", "new delhi"]),
            (new("Colombo West Container, LK", "South Asia", 6.949, 79.842, ["Ship", "Flight"]), ["colombo"]),
            (new("Singapore Tuas & Changi, SG", "East Asia", 1.352, 103.820, ["Truck", "Ship", "Flight", "CargoDrone"]), ["singapore", "singapore tuas"]),
            (new("Hong Kong Chek Lap Kok, HK", "East Asia", 22.308, 113.918, ["Truck", "Ship", "Flight"]), ["hong kong"]),
            (new("Shanghai Pudong & Yangshan, CN", "East Asia", 31.144, 121.805, ["Truck", "Ship", "Flight", "Rail"]), ["shanghai"]),
            (new("Tokyo Haneda & Port, JP", "East Asia", 35.549, 139.779, ["Truck", "Ship", "Flight", "Rail"]), ["tokyo"]),
            (new("Osaka Kansai Terminal, JP", "East Asia", 34.693, 135.502, ["Truck", "Ship", "Flight"]), ["osaka"]),
            (new("Busan New Port, KR", "East Asia", 35.078, 128.828, ["Truck", "Ship", "Flight"]), ["busan"]),
            (new("Sydney Port Botany, AU", "Oceania", -33.968, 151.219, ["Truck", "Ship", "Flight"]), ["sydney"])
        };

        var result = new List<GlobalHubDefinition>(flagships.Length + WorldCountryHubCatalog.All.Count + 120);
        var seenCities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (hub, aliases) in flagships)
        {
            result.Add(hub);
            foreach (var alias in aliases)
            {
                seenCities.Add(NormalizeCityKey(alias));
            }
        }

        var expanded = new List<GlobalHubDefinition>();

        foreach (var seed in WorldCountryHubCatalog.All)
        {
            if (WorldCountryHubCatalog.IsNorthKorea(seed.CountryCode, seed.CountryName, seed.Lat, seed.Lng))
                continue;

            var cityKey = NormalizeCityKey(seed.CityName);
            if (string.IsNullOrWhiteSpace(cityKey) || !seenCities.Add(cityKey))
                continue;

            string[] modes = seed.IsCoastal
                ? ["Truck", "Ship", "Flight", "Rail", "CargoDrone"]
                : seed.IsIsland
                    ? ["Truck", "Ship", "Flight", "CargoDrone"]
                    : ["Truck", "Flight", "Rail", "CargoDrone"];

            expanded.Add(new GlobalHubDefinition(
                $"{seed.CityName}, {seed.CountryCode}",
                MapCorridorRegion(seed.CorridorGroup),
                seed.Lat,
                seed.Lng,
                modes));
        }

        // Also include any additional unique road-network cities from the pre-cached OSRM corridors
        AppendCachedRoadCities(expanded, seenCities);

        expanded.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        result.AddRange(expanded);
        return result;
    }

    private static void AppendCachedRoadCities(List<GlobalHubDefinition> target, HashSet<string> seenCities)
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Data", "real_road_fleet_cache.json"),
            Path.Combine(Directory.GetCurrentDirectory(), "Data", "real_road_fleet_cache.json"),
            Path.Combine(Directory.GetCurrentDirectory(), "backend", "SmartRouteAI.Api", "Data", "real_road_fleet_cache.json")
        };

        var file = candidates.FirstOrDefault(File.Exists);
        if (file is null) return;

        try
        {
            var json = File.ReadAllText(file);
            var routes = JsonSerializer.Deserialize<List<CachedOsrmRoute>>(json);
            if (routes is null) return;

            foreach (var r in routes)
            {
                if (r.path is null || r.path.Count < 2) continue;

                TryAddCacheEndpoint(target, seenCities, r.originName, r.originCountry, r.path[0][1], r.path[0][0]);
                TryAddCacheEndpoint(target, seenCities, r.destinationName, r.destCountry, r.path[^1][1], r.path[^1][0]);
            }
        }
        catch
        {
            // Keep catalog resilient even if optional road cache file is absent in a custom host.
        }
    }

    private static void TryAddCacheEndpoint(
        List<GlobalHubDefinition> target,
        HashSet<string> seenCities,
        string? rawName,
        string? countryCode,
        double lat,
        double lng)
    {
        if (string.IsNullOrWhiteSpace(rawName)) return;
        var city = rawName.Split(',')[0].Trim();
        if (string.IsNullOrWhiteSpace(city)) return;
        if (WorldCountryHubCatalog.IsNorthKorea(countryCode, city, lat, lng)) return;

        var key = NormalizeCityKey(city);
        if (!seenCities.Add(key)) return;

        var cc = string.IsNullOrWhiteSpace(countryCode) ? "GLB" : countryCode.Trim().ToUpperInvariant();
        target.Add(new GlobalHubDefinition(
            $"{city}, {cc}",
            InferGeoRegion(lat, lng),
            Math.Round(lat, 3),
            Math.Round(lng, 3),
            ["Truck", "Flight", "Rail", "CargoDrone"]));
    }

    private static string NormalizeCityKey(string city) =>
        city.Trim().ToLowerInvariant();

    private static string MapCorridorRegion(string corridorGroup) => corridorGroup switch
    {
        "NA" => "N. America",
        "SA" => "Latin America",
        "EU" => "Europe",
        "ME" => "Middle East",
        "AF" => "Africa",
        "AS" => "Asia",
        "OC" => "Oceania",
        _ => "Global"
    };

    private static string InferGeoRegion(double lat, double lng)
    {
        if (lng < -30) return lat >= 14 ? "N. America" : "Latin America";
        if (lng >= -30 && lng <= 60 && lat >= 35) return "Europe";
        if (lng >= 32 && lng <= 63 && lat >= 12 && lat < 38) return "Middle East";
        if (lng >= -20 && lng <= 52 && lat < 35) return "Africa";
        if (lng > 110 && lat < -10) return "Oceania";
        return "Asia";
    }
}
