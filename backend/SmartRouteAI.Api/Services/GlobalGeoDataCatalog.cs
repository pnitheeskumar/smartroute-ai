using System.Text.Json;
using System.Text.Json.Serialization;

namespace SmartRouteAI.Api.Services;

public sealed record GlobalCitySeed(
    [property: JsonPropertyName("n")] string Name,
    [property: JsonPropertyName("s")] string Admin,
    [property: JsonPropertyName("c")] string CountryCode,
    [property: JsonPropertyName("la")] double Lat,
    [property: JsonPropertyName("lo")] double Lng,
    [property: JsonPropertyName("p")] long Population,
    [property: JsonPropertyName("m")] string Landmass
)
{
    public string DisplayName =>
        string.IsNullOrWhiteSpace(Admin) ? $"{Name}, {CountryCode}" : $"{Name}, {Admin}, {CountryCode}";
}

public sealed record GlobalAirportSeed(
    [property: JsonPropertyName("cd")] string Code,
    [property: JsonPropertyName("n")] string Name,
    [property: JsonPropertyName("city")] string City,
    [property: JsonPropertyName("c")] string CountryCode,
    [property: JsonPropertyName("t")] string Size,
    [property: JsonPropertyName("la")] double Lat,
    [property: JsonPropertyName("lo")] double Lng
)
{
    public string DisplayName => $"{City} ({Code}), {CountryCode}";
}

public sealed record GlobalSeaportSeed(
    [property: JsonPropertyName("id")] int WpiId,
    [property: JsonPropertyName("n")] string Name,
    [property: JsonPropertyName("s")] string State,
    [property: JsonPropertyName("c")] string Country,
    [property: JsonPropertyName("sz")] string Size,
    [property: JsonPropertyName("la")] double Lat,
    [property: JsonPropertyName("lo")] double Lng
)
{
    public string DisplayName => $"{Name}, {Country}";
}

public static class GlobalGeoDataCatalog
{
    private static readonly Lazy<IReadOnlyList<GlobalCitySeed>> LazyCities = new(LoadCities);
    private static readonly Lazy<IReadOnlyList<GlobalAirportSeed>> LazyAirports = new(LoadAirports);
    private static readonly Lazy<IReadOnlyList<GlobalSeaportSeed>> LazySeaports = new(LoadSeaports);
    private static readonly Lazy<Dictionary<string, List<GlobalCitySeed>>> LazyCitiesByLandmass =
        new(() => Cities.GroupBy(c => c.Landmass, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase));

    public static IReadOnlyList<GlobalCitySeed> Cities => LazyCities.Value;
    public static IReadOnlyList<GlobalAirportSeed> Airports => LazyAirports.Value;
    public static IReadOnlyList<GlobalSeaportSeed> Seaports => LazySeaports.Value;
    public static IReadOnlyDictionary<string, List<GlobalCitySeed>> CitiesByLandmass => LazyCitiesByLandmass.Value;

    public static GlobalCitySeed? PickReachableCity(
        double fromLat,
        double fromLng,
        string landmass,
        Random rng,
        double minKm = 80,
        double maxKm = 2200)
    {
        if (!CitiesByLandmass.TryGetValue(landmass, out var cluster) || cluster.Count < 2)
            return null;

        // Fast bounded random probing over secondary & regional cities without scanning all 34k items
        var sampleAttempts = Math.Min(90, cluster.Count);
        for (var i = 0; i < sampleAttempts; i++)
        {
            var cand = cluster[rng.Next(cluster.Count)];
            var d = GeoMath.HaversineKm(fromLat, fromLng, cand.Lat, cand.Lng);
            if (d >= minKm && d <= maxKm) return cand;
        }

        // Exact fallback scan when landmass cluster is dense or tight (e.g. UK, Japan, SriLanka)
        var candidates = cluster
            .Where(c =>
            {
                var d = GeoMath.HaversineKm(fromLat, fromLng, c.Lat, c.Lng);
                return d >= minKm && d <= maxKm;
            })
            .ToList();
        return candidates.Count > 0 ? candidates[rng.Next(candidates.Count)] : null;
    }

    public static string InferLandmass(double lat, double lng)
    {
        if (Cities.Count == 0) return "Global";
        var best = Cities[0];
        var bestDist = double.MaxValue;
        // Sample stride for O(1) landmass lookup of any coordinate
        var stride = Math.Max(1, Cities.Count / 600);
        for (var i = 0; i < Cities.Count; i += stride)
        {
            var c = Cities[i];
            var d = GeoMath.HaversineKm(lat, lng, c.Lat, c.Lng);
            if (d < bestDist)
            {
                bestDist = d;
                best = c;
            }
        }
        return best.Landmass;
    }

    public static GlobalAirportSeed? PickRandomAirport(
        double fromLat,
        double fromLng,
        Random rng,
        double minKm = 300,
        double maxKm = 13000)
    {
        var list = Airports;
        if (list.Count < 2) return null;

        for (var i = 0; i < 80; i++)
        {
            var cand = list[rng.Next(list.Count)];
            if (Math.Abs(fromLng - cand.Lng) > 165) continue;
            var d = GeoMath.HaversineKm(fromLat, fromLng, cand.Lat, cand.Lng);
            if (d >= minKm && d <= maxKm) return cand;
        }
        return null;
    }

    public static GlobalSeaportSeed? PickRandomSeaport(
        double fromLat,
        double fromLng,
        Random rng,
        double minKm = 500)
    {
        var list = Seaports;
        if (list.Count < 2) return null;

        for (var i = 0; i < 80; i++)
        {
            var cand = list[rng.Next(list.Count)];
            var d = GeoMath.HaversineKm(fromLat, fromLng, cand.Lat, cand.Lng);
            if (d >= minKm) return cand;
        }
        return null;
    }

    private static string? ResolveGeoFile(string fileName)
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Data", "GeoData", fileName),
            Path.Combine(Directory.GetCurrentDirectory(), "Data", "GeoData", fileName),
            Path.Combine(Directory.GetCurrentDirectory(), "backend", "SmartRouteAI.Api", "Data", "GeoData", fileName)
        };
        return candidates.FirstOrDefault(File.Exists);
    }

    private static IReadOnlyList<GlobalCitySeed> LoadCities()
    {
        var path = ResolveGeoFile("cities_global.json");
        if (path is null) return [];
        var list = JsonSerializer.Deserialize<List<GlobalCitySeed>>(File.ReadAllText(path)) ?? [];
        return list
            .Where(c => !WorldCountryHubCatalog.IsNorthKorea(c.CountryCode, c.Name, c.Lat, c.Lng))
            .ToList();
    }

    private static IReadOnlyList<GlobalAirportSeed> LoadAirports()
    {
        var path = ResolveGeoFile("airports_global.json");
        if (path is null) return [];
        var list = JsonSerializer.Deserialize<List<GlobalAirportSeed>>(File.ReadAllText(path)) ?? [];
        return list
            .Where(a => !WorldCountryHubCatalog.IsNorthKorea(a.CountryCode, a.Name, a.Lat, a.Lng))
            .ToList();
    }

    private static IReadOnlyList<GlobalSeaportSeed> LoadSeaports()
    {
        var path = ResolveGeoFile("seaports_global.json");
        if (path is null) return [];
        var list = JsonSerializer.Deserialize<List<GlobalSeaportSeed>>(File.ReadAllText(path)) ?? [];
        return list
            .Where(p => !WorldCountryHubCatalog.IsNorthKorea(null, $"{p.Country} {p.Name}", p.Lat, p.Lng))
            .ToList();
    }
}
