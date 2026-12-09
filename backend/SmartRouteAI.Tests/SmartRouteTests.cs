using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using SmartRouteAI.Api.Data;
using SmartRouteAI.Api.ML;
using SmartRouteAI.Api.Models;
using SmartRouteAI.Api.Services;

namespace SmartRouteAI.Tests;

public class SmartRouteWebFactory : WebApplicationFactory<Program>
{
    private readonly string _dbName = $"SmartRouteTestDb_{Guid.NewGuid():N}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<AppDbContext>();
            services.RemoveAll(typeof(Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<AppDbContext>));

            services.AddDbContext<AppDbContext>(options =>
                options.UseInMemoryDatabase(_dbName));
        });
    }
}

public class UnitTests
{
    [Fact]
    public void DelayPrediction_TrainsAndProducesBoundedRisk()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"sr_ml_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        try
        {
            var env = new TestHostEnvironment(tempRoot);
            var svc = new DelayPredictionService(env, NullLogger<DelayPredictionService>.Instance);

            var low = svc.Predict(new PredictDelayRequest(null, null, "Flight", 1200, 0.05, 0.05, 200, 14, 1, 15));
            var high = svc.Predict(new PredictDelayRequest(null, null, "Truck", 1200, 0.95, 0.90, 2800, 18, 8, 1));

            Assert.InRange(low.DelayRiskPercent, 0, 100);
            Assert.InRange(high.DelayRiskPercent, 0, 100);
            Assert.True(high.DelayRiskPercent > low.DelayRiskPercent,
                $"Expected high risk ({high.DelayRiskPercent}) > low risk ({low.DelayRiskPercent})");
            Assert.NotEmpty(high.Reasons);
            Assert.NotEmpty(high.RecommendedActions);
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
        }
    }

    [Fact]
    public void TwoOptTsp_OptimizesStopSequence()
    {
        var dbOpts = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"tsp_{Guid.NewGuid():N}").Options;
        using var db = new AppDbContext(dbOpts);
        var svc = new RouteOptimizationService(new HttpClient(), db, NullLogger<RouteOptimizationService>.Instance);

        var origin = new WaypointInput("Depot", 40.7128, -74.0060); // NYC
        var stops = new List<WaypointInput>
        {
            new("LA", 34.0522, -118.2437),
            new("Philly", 39.9526, -75.1652),
            new("Chicago", 41.8781, -87.6298),
            new("Denver", 39.7392, -104.9903)
        };

        var ordered = svc.SolveTwoOptTsp(origin, stops);
        Assert.Equal(4, ordered.Count);
        Assert.Equal("Philly", ordered[0].Name);
        Assert.Equal("Chicago", ordered[1].Name);
        Assert.Equal("Denver", ordered[2].Name);
        Assert.Equal("LA", ordered[3].Name);
    }

    [Fact]
    public async Task MaritimeAndFlightRouting_RespectsDomainConstraints()
    {
        var dbOpts = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"route_{Guid.NewGuid():N}").Options;
        using var db = new AppDbContext(dbOpts);
        var svc = new RouteOptimizationService(new HttpClient(), db, NullLogger<RouteOptimizationService>.Instance);

        var (shipPrimary, _, shipEngine) = await svc.ComputeSegmentAsync("Ship", 18.92, 72.82, 51.92, 4.47);
        Assert.Equal("MaritimeGraph", shipEngine);
        Assert.True(shipPrimary.Count >= 8, "Maritime route should follow multi-waypoint sea lanes.");

        var (flightPrimary, flightAlt, flightEngine) = await svc.ComputeSegmentAsync("Flight", 40.641, -73.778, 51.470, -0.454);
        Assert.Equal("GreatCircle", flightEngine);
        Assert.Equal(33, flightPrimary.Count);
        Assert.NotNull(flightAlt);
    }

    [Fact]
    public void WorldCountryHubs_CoverGlobeExcludingNorthKorea()
    {
        var distinctCountries = WorldCountryHubCatalog.All
            .Select(h => h.CountryCode)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        Assert.True(distinctCountries.Count >= 190, $"Expected >= 190 countries worldwide, got {distinctCountries.Count}");
        Assert.DoesNotContain(
            WorldCountryHubCatalog.All,
            h => WorldCountryHubCatalog.IsNorthKorea(h.CountryCode, h.CountryName, h.Lat, h.Lng));
    }

    [Fact]
    public void GlobalHubs_ContainAllUniqueCitiesWithoutDuplicatesOrNorthKorea()
    {
        var hubs = TransportModeCatalog.GlobalHubs;
        Assert.True(hubs.Count >= 340, $"Expected >= 340 unique city hubs globally, got {hubs.Count}");

        var distinctNames = hubs.Select(h => h.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        Assert.Equal(hubs.Count, distinctNames);

        var distinctCities = hubs
            .Select(h => h.Name.Split(',')[0].Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();
        Assert.Equal(hubs.Count, distinctCities);

        Assert.Contains(hubs, h => h.Name == "Newark Port, NJ");
        Assert.Contains(hubs, h => h.Name == "Chicago Logistics Hub, IL");
        Assert.DoesNotContain(
            hubs,
            h => WorldCountryHubCatalog.IsNorthKorea(
                h.Name.Split(',').LastOrDefault()?.Trim(),
                h.Name,
                h.Lat,
                h.Lng));
    }

    [Fact]
    public void GlobalGeoData_LoadsCitiesAirportsSeaportsWithoutNorthKorea()
    {
        Assert.True(GlobalGeoDataCatalog.Cities.Count >= 25_000, $"Expected >= 25,000 GeoNames cities, got {GlobalGeoDataCatalog.Cities.Count}");
        Assert.True(GlobalGeoDataCatalog.Airports.Count >= 2_500, $"Expected >= 2,500 airports, got {GlobalGeoDataCatalog.Airports.Count}");
        Assert.True(GlobalGeoDataCatalog.Seaports.Count >= 2_500, $"Expected >= 2,500 coastal seaports, got {GlobalGeoDataCatalog.Seaports.Count}");

        Assert.DoesNotContain(GlobalGeoDataCatalog.Cities, c => c.CountryCode == "KP");
        Assert.DoesNotContain(GlobalGeoDataCatalog.Airports, a => a.CountryCode == "KP");
        Assert.DoesNotContain(GlobalGeoDataCatalog.Seaports, p =>
            WorldCountryHubCatalog.IsNorthKorea(null, $"{p.Country} {p.Name}", p.Lat, p.Lng));
    }

    private sealed class TestHostEnvironment(string contentRootPath) : IWebHostEnvironment
    {
        public string WebRootPath { get; set; } = contentRootPath;
        public Microsoft.Extensions.FileProviders.IFileProvider WebRootFileProvider { get; set; } = null!;
        public string ApplicationName { get; set; } = "SmartRouteAI.Tests";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
        public string ContentRootPath { get; set; } = contentRootPath;
        public string EnvironmentName { get; set; } = "Development";
    }
}

public class IntegrationTests : IClassFixture<SmartRouteWebFactory>
{
    private readonly HttpClient _client;

    public IntegrationTests(SmartRouteWebFactory factory)
    {
        _client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = true
        });
    }

    [Fact]
    public async Task HealthAndRoleAuthorization_WorkEndToEnd()
    {
        var health = await _client.GetAsync("/api/health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);

        // Customer login
        var custLogin = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest("customer@smartroute.ai", "Demo@1234"));
        Assert.Equal(HttpStatusCode.OK, custLogin.StatusCode);
        var custAuth = await custLogin.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(custAuth);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", custAuth!.AccessToken);
        var forbiddenKpi = await _client.GetAsync("/api/admin/kpis");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenKpi.StatusCode);

        // Admin login
        var adminLogin = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest("admin@smartroute.ai", "Demo@1234"));
        Assert.Equal(HttpStatusCode.OK, adminLogin.StatusCode);
        var adminAuth = await adminLogin.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(adminAuth);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminAuth!.AccessToken);

        // Allow hosted simulation worker a brief moment to finish initial 320-agent load (250 real OSRM trucks + 50 flights + 20 water ships)
        AdminKpisDto? kpis = null;
        for (var i = 0; i < 15; i++)
        {
            var okKpi = await _client.GetAsync("/api/admin/kpis");
            Assert.Equal(HttpStatusCode.OK, okKpi.StatusCode);
            kpis = await okKpi.Content.ReadFromJsonAsync<AdminKpisDto>();
            if (kpis is not null && kpis.ActiveTransports >= 320) break;
            await Task.Delay(200);
        }

        Assert.NotNull(kpis);
        Assert.InRange(kpis!.ActiveTransports, 320, 325);
        Assert.Equal(250, kpis.TrucksCount);
        Assert.Equal(20, kpis.ShipsCount);
        Assert.Equal(50, kpis.FlightsCount);

        // Search across 320 vehicles & verify 100% distinct routes + real multi-vertex OSRM road geometry + zero North Korea
        var searchResp = await _client.GetFromJsonAsync<List<TransportTelemetryDto>>("/api/simulation/search?q=TRK-UPS-&limit=50");
        Assert.NotNull(searchResp);
        Assert.NotEmpty(searchResp!);
        var distinctRoutes = searchResp.Select(v => $"{v.OriginName}->{v.DestinationName}").Distinct().Count();
        Assert.Equal(searchResp.Count, distinctRoutes);
        var distinctCoords = searchResp.Select(v => $"{v.Lat:F3},{v.Lng:F3}").Distinct().Count();
        Assert.True(distinctCoords >= 45, $"Expected dispersed unique coordinates across trucks, got {distinctCoords}/{searchResp.Count}");

        var nkSearch = await _client.GetFromJsonAsync<List<TransportTelemetryDto>>("/api/simulation/search?q=North Korea");
        Assert.NotNull(nkSearch);
        Assert.Empty(nkSearch!);
        var pyongyangSearch = await _client.GetFromJsonAsync<List<TransportTelemetryDto>>("/api/simulation/search?q=Pyongyang");
        Assert.NotNull(pyongyangSearch);
        Assert.Empty(pyongyangSearch!);

        var singleVehicle = await _client.GetFromJsonAsync<TransportTelemetryDto>($"/api/transports/{searchResp[0].Id}");
        Assert.NotNull(singleVehicle);
        Assert.NotNull(singleVehicle!.ActiveRoute);
        Assert.True(singleVehicle.ActiveRoute!.Count >= 20, $"Expected >= 20 verified OSRM road vertices, got {singleVehicle.ActiveRoute.Count}");

        // Verify Flight SLERP (>= 80 waypoints) & MARNET Ship ocean route (>= 8 waypoints) endpoints on demand
        var flightSample = await _client.GetFromJsonAsync<List<TransportTelemetryDto>>("/api/simulation/search?q=FLT-UPS-&mode=Flight&limit=3");
        Assert.NotNull(flightSample);
        Assert.NotEmpty(flightSample!);
        var flightDetail = await _client.GetFromJsonAsync<TransportTelemetryDto>($"/api/transports/{flightSample[0].Id}");
        Assert.NotNull(flightDetail?.ActiveRoute);
        Assert.True(flightDetail!.ActiveRoute!.Count >= 80, $"Expected >= 80 SLERP flight waypoints, got {flightDetail.ActiveRoute.Count}");

        var shipSample = await _client.GetFromJsonAsync<List<TransportTelemetryDto>>("/api/simulation/search?q=SHP-OCN-&mode=Ship&limit=3");
        Assert.NotNull(shipSample);
        Assert.NotEmpty(shipSample!);
        var shipDetail = await _client.GetFromJsonAsync<TransportTelemetryDto>($"/api/transports/{shipSample[0].Id}");
        Assert.NotNull(shipDetail?.ActiveRoute);
        Assert.True(shipDetail!.ActiveRoute!.Count >= 8, $"Expected >= 8 verified MARNET ocean waypoints, got {shipDetail.ActiveRoute.Count}");

        var frameResp = await _client.GetFromJsonAsync<TelemetryFrameDto>("/api/simulation/frame?west=-90&south=30&east=-70&north=45&zoom=7");
        Assert.NotNull(frameResp);
        Assert.InRange(frameResp!.Stats.TotalTransports, 320, 325);
        Assert.True(frameResp.Vehicles.Count <= 620);

        // Verify bounded dynamic incidents: 10 Trucks, 5 Flights, 3 Ships (18 total before manual zone) with explicit hazard details
        var delayedFleet = await _client.GetFromJsonAsync<List<TransportTelemetryDto>>("/api/simulation/search?mode=Delayed&limit=50");
        Assert.NotNull(delayedFleet);
        Assert.Equal(10, delayedFleet!.Count(v => v.Type == "Truck" && !string.IsNullOrWhiteSpace(v.ActiveHazardType)));
        Assert.Equal(5, delayedFleet.Count(v => v.Type == "Flight" && !string.IsNullOrWhiteSpace(v.ActiveHazardType)));
        Assert.Equal(3, delayedFleet.Count(v => v.Type == "Ship" && !string.IsNullOrWhiteSpace(v.ActiveHazardType)));

        // Verify Shipments & Admin Transports endpoints expose enriched operator, route, speed and hub catalog
        var shipments = await _client.GetFromJsonAsync<List<ShipmentDto>>("/api/shipment");
        Assert.NotNull(shipments);
        Assert.NotEmpty(shipments!);
        Assert.Contains(shipments[0].Legs, l => !string.IsNullOrWhiteSpace(l.OperatorName) && l.CurrentSpeedKmh is > 0);

        var hubs = await _client.GetFromJsonAsync<List<GlobalHubDefinition>>("/api/simulation/hubs");
        Assert.NotNull(hubs);
        Assert.True(hubs!.Count >= 340);

        // Chaos zone creation & simulation speed
        var speedResp = await _client.PostAsJsonAsync("/api/simulation/speed", new SimulationSpeedRequest(20));
        Assert.Equal(HttpStatusCode.OK, speedResp.StatusCode);

        var chaosResp = await _client.PostAsJsonAsync("/api/simulation/chaos-zone",
            new CreateChaosZoneRequest("Storm", 20.5, 39.5, 250, 0.8));
        Assert.Equal(HttpStatusCode.OK, chaosResp.StatusCode);

        // Driver login -> meta + extensible mode shift start
        var drvLogin = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest("driver@smartroute.ai", "Demo@1234"));
        Assert.Equal(HttpStatusCode.OK, drvLogin.StatusCode);
        var drvAuth = await drvLogin.Content.ReadFromJsonAsync<AuthResponse>();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", drvAuth!.AccessToken);

        var metaResp = await _client.GetAsync("/api/driver/meta");
        Assert.Equal(HttpStatusCode.OK, metaResp.StatusCode);

        var shiftResp = await _client.PostAsJsonAsync("/api/driver/shift/start", new DriverShiftStartRequest(
            Mode: "Rail",
            Callsign: "RAIL-TST-01",
            RegistrationId: "RL-001",
            OriginName: "Newark Port, NJ",
            OriginLat: null,
            OriginLng: null,
            DestName: "Chicago Logistics Hub, IL",
            DestLat: null,
            DestLng: null,
            SpeedKmh: null));
        Assert.Equal(HttpStatusCode.OK, shiftResp.StatusCode);

        // OpenAPI spec + public tracking endpoint (anonymous)
        var openApiResp = await _client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, openApiResp.StatusCode);

        _client.DefaultRequestHeaders.Authorization = null;
        var publicResp = await _client.GetAsync("/api/shipment/public/SR-2026-8841");
        Assert.Equal(HttpStatusCode.OK, publicResp.StatusCode);
        var publicDto = await publicResp.Content.ReadFromJsonAsync<PublicShipmentDto>();
        Assert.NotNull(publicDto);
        Assert.Equal("SR-2026-8841", publicDto!.TrackingId);
    }
}
