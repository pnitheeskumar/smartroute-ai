using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SmartRouteAI.Api.Models;
using SmartRouteAI.Api.Services;

namespace SmartRouteAI.Api.Data;

public static class SeedData
{
    private static string Poly(params (double lng, double lat)[] pts) =>
        JsonSerializer.Serialize(pts.Select(p => new[] { Math.Round(p.lng, 6), Math.Round(p.lat, 6) }));

    private static string FlightArc(params (double lng, double lat)[] hubs)
    {
        var all = new List<double[]>();
        for (var i = 0; i < hubs.Length - 1; i++)
        {
            var seg = GeoMath.GreatCircleArc(hubs[i].lat, hubs[i].lng, hubs[i + 1].lat, hubs[i + 1].lng, 28);
            if (all.Count > 0 && seg.Count > 1) all.AddRange(seg.Skip(1));
            else all.AddRange(seg);
        }
        return JsonSerializer.Serialize(all);
    }

    private static string WaterLane(params (double lng, double lat)[] waypoints)
    {
        var all = new List<double[]>();
        for (var i = 0; i < waypoints.Length - 1; i++)
        {
            var dist = GeoMath.HaversineKm(waypoints[i].lat, waypoints[i].lng, waypoints[i + 1].lat, waypoints[i + 1].lng);
            var steps = Math.Clamp((int)Math.Ceiling(dist / 120.0), 2, 24);
            var seg = GeoMath.GreatCircleArc(waypoints[i].lat, waypoints[i].lng, waypoints[i + 1].lat, waypoints[i + 1].lng, steps);
            if (all.Count > 0 && seg.Count > 1) all.AddRange(seg.Skip(1));
            else all.AddRange(seg);
        }
        return JsonSerializer.Serialize(all);
    }

    private static readonly Lazy<Dictionary<string, string>> VerifiedDbSeaCorridors = new(() =>
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var candidates = new[]
            {
                Path.Combine(AppContext.BaseDirectory, "Data", "GeoData", "db_sea_corridors.json"),
                Path.Combine(Directory.GetCurrentDirectory(), "Data", "GeoData", "db_sea_corridors.json"),
                Path.Combine(Directory.GetCurrentDirectory(), "SmartRouteAI.Api", "Data", "GeoData", "db_sea_corridors.json")
            };
            var file = candidates.FirstOrDefault(File.Exists);
            if (file is null) return map;
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Value.TryGetProperty("path", out var pathProp) && pathProp.ValueKind == JsonValueKind.Array)
                {
                    map[prop.Name] = pathProp.GetRawText();
                }
            }
        }
        catch
        {
            // fallback handled per corridor
        }
        return map;
    });

    private static string VerifiedDbSeaLane(string key, string fallbackJson) =>
        VerifiedDbSeaCorridors.Value.TryGetValue(key, out var json) && !string.IsNullOrWhiteSpace(json)
            ? json
            : fallbackJson;

    public static async Task InitializeAsync(AppDbContext db, ILogger? logger = null)
    {
        if (await db.Users.AnyAsync())
        {
            await EnsureCustomCustomerDeliveryAsync(db, logger);
            return;
        }

        logger?.LogInformation("Seeding SmartRoute AI initial database records...");

        var demoPasswordHash = BCrypt.Net.BCrypt.HashPassword("Demo@1234", workFactor: 10);

        var admin = new User
        {
            FullName = "Elena Vance (Fleet Commander)",
            Email = "admin@smartroute.ai",
            PasswordHash = demoPasswordHash,
            Role = "Admin",
            CreatedAt = DateTime.UtcNow.AddDays(-30)
        };

        var driver1 = new User
        {
            FullName = "Marcus Thorne",
            Email = "driver@smartroute.ai",
            PasswordHash = demoPasswordHash,
            Role = "Driver",
            CreatedAt = DateTime.UtcNow.AddDays(-25)
        };

        var driver2 = new User
        {
            FullName = "Priya Nair",
            Email = "priya.driver@smartroute.ai",
            PasswordHash = demoPasswordHash,
            Role = "Driver",
            CreatedAt = DateTime.UtcNow.AddDays(-20)
        };

        var customer1 = new User
        {
            FullName = "Liam Kensington",
            Email = "customer@smartroute.ai",
            PasswordHash = demoPasswordHash,
            Role = "Customer",
            CreatedAt = DateTime.UtcNow.AddDays(-15)
        };

        var customer2 = new User
        {
            FullName = "Aisha Al-Mansoor",
            Email = "aisha.client@smartroute.ai",
            PasswordHash = demoPasswordHash,
            Role = "Customer",
            CreatedAt = DateTime.UtcNow.AddDays(-10)
        };

        db.Users.AddRange(admin, driver1, driver2, customer1, customer2);
        await db.SaveChangesAsync();

        var operators = new List<Operator>
        {
            new() { UserId = driver1.Id, FullName = "Marcus Thorne", RoleTitle = "Driver", LicenseNumber = "CDL-US-88412", ExperienceYears = 9, Rating = 4.9, AvatarSeed = "MarcusThorne", Status = "InTransit" },
            new() { UserId = driver2.Id, FullName = "Priya Nair", RoleTitle = "Driver", LicenseNumber = "CDL-IN-55129", ExperienceYears = 7, Rating = 4.85, AvatarSeed = "PriyaNair", Status = "InTransit" },
            new() { FullName = "Henrik Lindqvist", RoleTitle = "Driver", LicenseNumber = "CE-EU-33901", ExperienceYears = 12, Rating = 4.95, AvatarSeed = "HenrikLindqvist", Status = "InTransit" },
            new() { FullName = "Mateo Alvarez", RoleTitle = "Driver", LicenseNumber = "CDL-US-41023", ExperienceYears = 5, Rating = 4.7, AvatarSeed = "MateoAlvarez", Status = "OnDuty" },
            new() { FullName = "Kenji Takahashi", RoleTitle = "Driver", LicenseNumber = "HMV-JP-77210", ExperienceYears = 11, Rating = 4.92, AvatarSeed = "KenjiTakahashi", Status = "InTransit" },
            new() { FullName = "Claire Moreau", RoleTitle = "Driver", LicenseNumber = "CE-FR-19822", ExperienceYears = 6, Rating = 4.78, AvatarSeed = "ClaireMoreau", Status = "InTransit" },

            new() { FullName = "Capt. Arjun Verma", RoleTitle = "Captain", LicenseNumber = "MM-IND-9012", ExperienceYears = 18, Rating = 4.96, AvatarSeed = "ArjunVerma", Status = "InTransit" },
            new() { FullName = "Capt. Willem Van Dijk", RoleTitle = "Captain", LicenseNumber = "MM-NLD-4431", ExperienceYears = 21, Rating = 4.98, AvatarSeed = "WillemVanDijk", Status = "InTransit" },
            new() { FullName = "Capt.Mei-Ling Chen", RoleTitle = "Captain", LicenseNumber = "MM-SGP-6120", ExperienceYears = 15, Rating = 4.91, AvatarSeed = "MeiLingChen", Status = "InTransit" },
            new() { FullName = "Capt. Carlos Mendes", RoleTitle = "Captain", LicenseNumber = "MM-PAN-7341", ExperienceYears = 14, Rating = 4.88, AvatarSeed = "CarlosMendes", Status = "InTransit" },
            new() { FullName = "Capt. Jonas Berg", RoleTitle = "Captain", LicenseNumber = "MM-NOR-2099", ExperienceYears = 19, Rating = 4.94, AvatarSeed = "JonasBerg", Status = "InTransit" },
            new() { FullName = "Capt. Omar Farouk", RoleTitle = "Captain", LicenseNumber = "MM-EGY-5184", ExperienceYears = 16, Rating = 4.89, AvatarSeed = "OmarFarouk", Status = "InTransit" },

            new() { FullName = "Capt. Sarah Jenkins", RoleTitle = "Pilot", LicenseNumber = "ATPL-FAA-9921", ExperienceYears = 14, Rating = 4.97, AvatarSeed = "SarahJenkins", Status = "InTransit" },
            new() { FullName = "Capt. Lukas Weber", RoleTitle = "Pilot", LicenseNumber = "ATPL-EASA-3310", ExperienceYears = 12, Rating = 4.93, AvatarSeed = "LukasWeber", Status = "InTransit" },
            new() { FullName = "Capt. Tariq Zayed", RoleTitle = "Pilot", LicenseNumber = "ATPL-GCAA-7781", ExperienceYears = 11, Rating = 4.90, AvatarSeed = "TariqZayed", Status = "InTransit" },
            new() { FullName = "Capt. Wei Zhang", RoleTitle = "Pilot", LicenseNumber = "ATPL-CAAC-6652", ExperienceYears = 13, Rating = 4.92, AvatarSeed = "WeiZhang", Status = "InTransit" },
            new() { FullName = "Capt. Hannah O'Connor", RoleTitle = "Pilot", LicenseNumber = "ATPL-UK-4418", ExperienceYears = 9, Rating = 4.86, AvatarSeed = "HannahOConnor", Status = "InTransit" },
            new() { FullName = "Capt. Vikram Singh", RoleTitle = "Pilot", LicenseNumber = "ATPL-DGCA-8215", ExperienceYears = 10, Rating = 4.91, AvatarSeed = "VikramSingh", Status = "InTransit" }
        };

        db.Operators.AddRange(operators);
        await db.SaveChangesAsync();

        // Pre-cached global corridors (Road, Maritime water-only, Flight great-circle hubs)
        var corridors = new List<RouteCorridor>
        {
            new()
            {
                Name = "US East-Midwest I-80 Freight Corridor",
                Mode = "Truck",
                OriginHub = "Newark Port, NJ",
                DestHub = "Chicago Logistics Hub, IL",
                WaypointsJson = Poly((-74.151, 40.684), (-75.382, 40.608), (-76.886, 40.273), (-79.995, 40.440), (-81.694, 41.499), (-83.537, 41.652), (-86.252, 41.676), (-87.629, 41.878))
            },
            new()
            {
                Name = "Western India NH-48 Express Corridor",
                Mode = "Truck",
                OriginHub = "Nhava Sheva Port, Mumbai",
                DestHub = "Pune Chakan Hub",
                WaypointsJson = Poly((72.949, 18.949), (73.055, 19.019), (73.210, 18.880), (73.405, 18.755), (73.680, 18.670), (73.856, 18.520))
            },
            new()
            {
                Name = "EU Rhine-Alpine Freight Highway",
                Mode = "Truck",
                OriginHub = "Port of Rotterdam",
                DestHub = "Frankfurt Cargo City",
                WaypointsJson = Poly((4.477, 51.924), (5.121, 52.090), (6.773, 51.227), (6.960, 50.937), (7.588, 50.356), (8.247, 49.992), (8.682, 50.110))
            },
            new()
            {
                Name = "US West Coast I-10 Freight Corridor",
                Mode = "Truck",
                OriginHub = "Port of Los Angeles",
                DestHub = "Dallas Distribution Center",
                WaypointsJson = Poly((-118.264, 33.740), (-117.396, 33.980), (-116.545, 33.830), (-112.074, 33.448), (-110.974, 32.222), (-106.485, 31.761), (-102.077, 31.997), (-96.797, 32.776))
            },
            new()
            {
                Name = "Suez-Mediterranean-Rotterdam Maritime Lane",
                Mode = "Ship",
                OriginHub = "Port of Mumbai",
                DestHub = "Port of Rotterdam",
                WaypointsJson = VerifiedDbSeaLane("MAERSK_IN_NL", WaterLane((72.82, 18.92), (65.0, 16.5), (55.0, 14.0), (49.5, 13.0), (43.4, 12.6), (39.2, 20.5), (33.2, 28.4), (32.56, 29.95), (32.31, 31.26), (26.0, 34.2), (14.5, 36.2), (10.5, 37.8), (3.0, 37.5), (-5.6, 35.95), (-10.2, 39.0), (-9.6, 43.5), (-5.2, 49.4), (1.3, 50.9), (3.8, 51.95), (4.47, 51.92)))
            },
            new()
            {
                Name = "Malacca-East Asia Maritime Lane",
                Mode = "Ship",
                OriginHub = "Port of Singapore",
                DestHub = "Port of Shanghai",
                WaypointsJson = VerifiedDbSeaLane("PACIFIC_SG_CN", WaterLane((103.82, 1.26), (104.5, 1.35), (106.5, 5.5), (111.5, 13.5), (114.6, 21.8), (119.5, 24.5), (122.8, 29.8), (122.35, 31.2)))
            },
            new()
            {
                Name = "Trans-Atlantic North Shipping Corridor",
                Mode = "Ship",
                OriginHub = "Port of Rotterdam",
                DestHub = "Port Newark, NY",
                WaypointsJson = VerifiedDbSeaLane("NORDIC_NL_US", WaterLane((4.05, 51.98), (1.3, 50.9), (-5.2, 49.4), (-15.0, 48.0), (-35.0, 44.5), (-52.0, 42.2), (-66.0, 40.8), (-73.8, 40.5), (-74.02, 40.66)))
            },
            new()
            {
                Name = "North Sea-Baltic Maritime Corridor",
                Mode = "Ship",
                OriginHub = "Port of Rotterdam",
                DestHub = "Port of Gdansk",
                WaypointsJson = VerifiedDbSeaLane("BALTIC_NL_PL", WaterLane((4.05, 51.98), (4.2, 53.5), (7.0, 55.6), (8.1, 57.2), (10.65, 57.85), (11.1, 56.5), (11.0, 55.5), (10.9, 54.8), (12.3, 54.45), (14.3, 55.25), (15.6, 55.4), (17.8, 55.2), (18.95, 54.8), (18.75, 54.45)))
            }
        };

        db.RouteCorridors.AddRange(corridors);
        await db.SaveChangesAsync();

        var transports = new List<Transport>
        {
            // 6 Trucks
            new() { Callsign = "TRK-US-101", RegistrationId = "US-NJ-8841", Type = "Truck", OperatorId = operators[0].Id, CurrentLat = 40.684, CurrentLng = -74.151, Heading = 285, SpeedKmh = 84, AltitudeMeters = 15, Status = "EnRoute", BehaviorProfileJson = "{\"cruisingSpeed\":86,\"trafficSensitivity\":0.85,\"restIntervalMin\":240}", DefaultRouteJson = corridors[0].WaypointsJson },
            new() { Callsign = "TRK-IN-204", RegistrationId = "MH-46-TR-204", Type = "Truck", OperatorId = operators[1].Id, CurrentLat = 18.949, CurrentLng = 72.949, Heading = 120, SpeedKmh = 68, AltitudeMeters = 22, Status = "EnRoute", BehaviorProfileJson = "{\"cruisingSpeed\":70,\"trafficSensitivity\":0.92,\"restIntervalMin\":180}", DefaultRouteJson = corridors[1].WaypointsJson },
            new() { Callsign = "TRK-EU-309", RegistrationId = "NL-RT-309X", Type = "Truck", OperatorId = operators[2].Id, CurrentLat = 51.924, CurrentLng = 4.477, Heading = 135, SpeedKmh = 82, AltitudeMeters = 10, Status = "EnRoute", BehaviorProfileJson = "{\"cruisingSpeed\":85,\"trafficSensitivity\":0.72,\"restIntervalMin\":270}", DefaultRouteJson = corridors[2].WaypointsJson },
            new() { Callsign = "TRK-US-412", RegistrationId = "US-CA-4120", Type = "Truck", OperatorId = operators[3].Id, CurrentLat = 33.740, CurrentLng = -118.264, Heading = 92, SpeedKmh = 88, AltitudeMeters = 18, Status = "EnRoute", BehaviorProfileJson = "{\"cruisingSpeed\":90,\"trafficSensitivity\":0.80,\"restIntervalMin\":240}", DefaultRouteJson = corridors[3].WaypointsJson },
            new() { Callsign = "TRK-JP-518", RegistrationId = "JP-TY-5188", Type = "Truck", OperatorId = operators[4].Id, CurrentLat = 35.652, CurrentLng = 139.774, Heading = 240, SpeedKmh = 72, AltitudeMeters = 12, Status = "EnRoute", BehaviorProfileJson = "{\"cruisingSpeed\":74,\"trafficSensitivity\":0.78,\"restIntervalMin\":210}", DefaultRouteJson = Poly((139.774, 35.652), (139.15, 35.25), (138.38, 34.97), (136.90, 35.18), (135.50, 34.69)) },
            new() { Callsign = "TRK-FR-622", RegistrationId = "FR-PA-622K", Type = "Truck", OperatorId = operators[5].Id, CurrentLat = 48.856, CurrentLng = 2.352, Heading = 162, SpeedKmh = 80, AltitudeMeters = 45, Status = "EnRoute", BehaviorProfileJson = "{\"cruisingSpeed\":82,\"trafficSensitivity\":0.75,\"restIntervalMin\":240}", DefaultRouteJson = Poly((2.352, 48.856), (3.10, 47.80), (4.05, 47.02), (4.835, 45.764), (5.369, 43.296)) },

            // 6 Cargo Ships (strictly water coordinates)
            new() { Callsign = "SHP-MAERSK-01", RegistrationId = "IMO-9778801", Type = "Ship", OperatorId = operators[6].Id, CurrentLat = 20.5, CurrentLng = 39.5, Heading = 325, SpeedKmh = 36, AltitudeMeters = 0, Status = "EnRoute", BehaviorProfileJson = "{\"cruisingSpeed\":36,\"stormSensitivity\":0.82,\"portCongestionWaitMin\":45}", DefaultRouteJson = corridors[4].WaypointsJson },
            new() { Callsign = "SHP-NORDIC-02", RegistrationId = "IMO-9811202", Type = "Ship", OperatorId = operators[7].Id, CurrentLat = 45.5, CurrentLng = -32.0, Heading = 262, SpeedKmh = 38, AltitudeMeters = 0, Status = "EnRoute", BehaviorProfileJson = "{\"cruisingSpeed\":38,\"stormSensitivity\":0.76,\"portCongestionWaitMin\":30}", DefaultRouteJson = corridors[6].WaypointsJson },
            new() { Callsign = "SHP-PACIFIC-03", RegistrationId = "IMO-9644103", Type = "Ship", OperatorId = operators[8].Id, CurrentLat = 13.5, CurrentLng = 111.5, Heading = 28, SpeedKmh = 35, AltitudeMeters = 0, Status = "EnRoute", BehaviorProfileJson = "{\"cruisingSpeed\":35,\"stormSensitivity\":0.80,\"portCongestionWaitMin\":40}", DefaultRouteJson = corridors[5].WaypointsJson },
            new() { Callsign = "SHP-PANAMA-04", RegistrationId = "IMO-9533104", Type = "Ship", OperatorId = operators[9].Id, CurrentLat = 14.5, CurrentLng = -76.5, Heading = 215, SpeedKmh = 34, AltitudeMeters = 0, Status = "EnRoute", BehaviorProfileJson = "{\"cruisingSpeed\":34,\"stormSensitivity\":0.74,\"portCongestionWaitMin\":50}", DefaultRouteJson = VerifiedDbSeaLane("PANAMA_JM_LA", WaterLane((-74.5, 19.5), (-76.5, 14.5), (-79.9, 9.35), (-79.55, 8.95), (-79.8, 7.2), (-86.5, 8.2), (-106.0, 18.5), (-118.26, 33.74))) },
            new() { Callsign = "SHP-BALTIC-05", RegistrationId = "IMO-9902305", Type = "Ship", OperatorId = operators[10].Id, CurrentLat = 57.3, CurrentLng = 8.2, Heading = 45, SpeedKmh = 39, AltitudeMeters = 0, Status = "EnRoute", BehaviorProfileJson = "{\"cruisingSpeed\":39,\"stormSensitivity\":0.70,\"portCongestionWaitMin\":25}", DefaultRouteJson = corridors[7].WaypointsJson },
            new() { Callsign = "SHP-ARABIA-06", RegistrationId = "IMO-9721906", Type = "Ship", OperatorId = operators[11].Id, CurrentLat = 11.2, CurrentLng = 64.5, Heading = 115, SpeedKmh = 37, AltitudeMeters = 0, Status = "EnRoute", BehaviorProfileJson = "{\"cruisingSpeed\":37,\"stormSensitivity\":0.85,\"portCongestionWaitMin\":35}", DefaultRouteJson = VerifiedDbSeaLane("ARABIA_AE_SG", WaterLane((55.28, 25.27), (56.45, 26.55), (59.5, 23.8), (64.5, 11.2), (79.82, 5.8), (94.75, 6.25), (103.82, 1.26))) },

            // 6 Cargo Flights (smooth 3D great-circle arcs)
            new() { Callsign = "FLT-SR-701", RegistrationId = "N701SR", Type = "Flight", OperatorId = operators[12].Id, CurrentLat = 48.0, CurrentLng = -38.0, Heading = 68, SpeedKmh = 860, AltitudeMeters = 11200, Status = "EnRoute", BehaviorProfileJson = "{\"cruisingSpeed\":860,\"stormSensitivity\":0.65,\"holdingPatternProb\":0.10}", DefaultRouteJson = FlightArc((-89.976, 35.042), (-73.778, 40.641), (-0.454, 51.470), (8.562, 50.037)) },
            new() { Callsign = "FLT-SR-702", RegistrationId = "D-ASRC", Type = "Flight", OperatorId = operators[13].Id, CurrentLat = 37.5, CurrentLng = 32.0, Heading = 122, SpeedKmh = 845, AltitudeMeters = 10900, Status = "EnRoute", BehaviorProfileJson = "{\"cruisingSpeed\":845,\"stormSensitivity\":0.60,\"holdingPatternProb\":0.08}", DefaultRouteJson = FlightArc((8.562, 50.037), (55.365, 25.253), (72.865, 19.089), (103.991, 1.364)) },
            new() { Callsign = "FLT-SR-703", RegistrationId = "A6-SRF", Type = "Flight", OperatorId = operators[14].Id, CurrentLat = 15.2, CurrentLng = 82.0, Heading = 105, SpeedKmh = 875, AltitudeMeters = 11500, Status = "EnRoute", BehaviorProfileJson = "{\"cruisingSpeed\":875,\"stormSensitivity\":0.62,\"holdingPatternProb\":0.12}", DefaultRouteJson = FlightArc((55.365, 25.253), (72.865, 19.089), (103.991, 1.364)) },
            new() { Callsign = "FLT-SR-704", RegistrationId = "B-704SR", Type = "Flight", OperatorId = operators[15].Id, CurrentLat = 31.2, CurrentLng = 126.5, Heading = 42, SpeedKmh = 890, AltitudeMeters = 11600, Status = "EnRoute", BehaviorProfileJson = "{\"cruisingSpeed\":890,\"stormSensitivity\":0.58,\"holdingPatternProb\":0.10}", DefaultRouteJson = FlightArc((103.991, 1.364), (113.918, 22.308), (121.805, 31.144), (139.779, 35.549)) },
            new() { Callsign = "FLT-SR-705", RegistrationId = "G-SR705", Type = "Flight", OperatorId = operators[16].Id, CurrentLat = 52.8, CurrentLng = -28.0, Heading = 260, SpeedKmh = 835, AltitudeMeters = 11000, Status = "EnRoute", BehaviorProfileJson = "{\"cruisingSpeed\":835,\"stormSensitivity\":0.68,\"holdingPatternProb\":0.14}", DefaultRouteJson = FlightArc((-0.454, 51.470), (-73.778, 40.641)) },
            new() { Callsign = "FLT-SR-706", RegistrationId = "VT-SR6", Type = "Flight", OperatorId = operators[17].Id, CurrentLat = 22.4, CurrentLng = 64.0, Heading = 290, SpeedKmh = 850, AltitudeMeters = 11100, Status = "EnRoute", BehaviorProfileJson = "{\"cruisingSpeed\":850,\"stormSensitivity\":0.64,\"holdingPatternProb\":0.10}", DefaultRouteJson = FlightArc((72.865, 19.089), (55.365, 25.253)) }
        };

        db.Transports.AddRange(transports);
        await db.SaveChangesAsync();

        // Multi-Modal Shipments
        var s1 = new Shipment
        {
            TrackingId = "SR-2026-8841",
            CustomerId = customer1.Id,
            OriginName = "Mumbai Port Hub, IN",
            DestinationName = "Frankfurt Cargo City, DE",
            WeightKg = 1420,
            Status = "InTransit",
            EstimatedDeliveryUtc = DateTime.UtcNow.AddHours(38),
            CustomerAvailability = "Weekdays 09:00 - 18:00 CET",
            CreatedAt = DateTime.UtcNow.AddHours(-14)
        };

        var s2 = new Shipment
        {
            TrackingId = "SR-2026-9104",
            CustomerId = customer1.Id,
            OriginName = "Port of Los Angeles, US",
            DestinationName = "Chicago Logistics Hub, IL",
            WeightKg = 860,
            Status = "InTransit",
            EstimatedDeliveryUtc = DateTime.UtcNow.AddHours(24),
            CustomerAvailability = "Anytime (Dock Bay 4)",
            CreatedAt = DateTime.UtcNow.AddHours(-8)
        };

        var s3 = new Shipment
        {
            TrackingId = "SR-2026-7732",
            CustomerId = customer2.Id,
            OriginName = "Dubai World Central, AE",
            DestinationName = "Singapore Changi Hub, SG",
            WeightKg = 540,
            Status = "InTransit",
            EstimatedDeliveryUtc = DateTime.UtcNow.AddHours(9),
            CustomerAvailability = "08:00 - 20:00 SGT",
            CreatedAt = DateTime.UtcNow.AddHours(-4)
        };

        var s4 = new Shipment
        {
            TrackingId = "SR-2026-6620",
            CustomerId = customer2.Id,
            OriginName = "Port of Rotterdam, NL",
            DestinationName = "Port of Gdansk, PL",
            WeightKg = 2150,
            Status = "InTransit",
            EstimatedDeliveryUtc = DateTime.UtcNow.AddHours(64),
            CreatedAt = DateTime.UtcNow.AddHours(-22)
        };

        var s5 = new Shipment
        {
            TrackingId = "SR-2026-5509",
            CustomerId = customer1.Id,
            OriginName = "Paris North Depot, FR",
            DestinationName = "Marseille Terminal, FR",
            WeightKg = 310,
            Status = "Delivered",
            EstimatedDeliveryUtc = DateTime.UtcNow.AddHours(-2),
            CreatedAt = DateTime.UtcNow.AddDays(-2)
        };

        db.Shipments.AddRange(s1, s2, s3, s4, s5);
        await db.SaveChangesAsync();

        var legs = new List<ShipmentLeg>
        {
            // s1: Truck IN -> Ship Suez -> Truck EU
            new() { ShipmentId = s1.Id, LegOrder = 1, TransportId = transports[1].Id, OriginName = "Pune Chakan Hub", OriginLat = 18.520, OriginLng = 73.856, DestName = "Mumbai Port Hub", DestLat = 18.949, DestLng = 72.949, RoutePolylineJson = Poly((73.856, 18.520), (73.405, 18.755), (73.055, 19.019), (72.949, 18.949)), Status = "Completed", StartedAt = DateTime.UtcNow.AddHours(-14), CompletedAt = DateTime.UtcNow.AddHours(-11) },
            new() { ShipmentId = s1.Id, LegOrder = 2, TransportId = transports[6].Id, OriginName = "Mumbai Port Hub", OriginLat = 18.92, OriginLng = 72.82, DestName = "Port of Rotterdam", DestLat = 51.92, DestLng = 4.47, RoutePolylineJson = corridors[4].WaypointsJson, Status = "EnRoute", StartedAt = DateTime.UtcNow.AddHours(-10) },
            new() { ShipmentId = s1.Id, LegOrder = 3, TransportId = transports[2].Id, OriginName = "Port of Rotterdam", OriginLat = 51.924, OriginLng = 4.477, DestName = "Frankfurt Cargo City", DestLat = 50.110, DestLng = 8.682, RoutePolylineJson = corridors[2].WaypointsJson, Status = "Pending" },

            // s2: Truck LA -> Dallas -> Truck NY-Chicago
            new() { ShipmentId = s2.Id, LegOrder = 1, TransportId = transports[3].Id, OriginName = "Port of Los Angeles", OriginLat = 33.740, OriginLng = -118.264, DestName = "Dallas Distribution Center", DestLat = 32.776, DestLng = -96.797, RoutePolylineJson = corridors[3].WaypointsJson, Status = "EnRoute", StartedAt = DateTime.UtcNow.AddHours(-6) },
            new() { ShipmentId = s2.Id, LegOrder = 2, TransportId = transports[0].Id, OriginName = "Newark Port, NJ", OriginLat = 40.684, OriginLng = -74.151, DestName = "Chicago Logistics Hub", DestLat = 41.878, DestLng = -87.629, RoutePolylineJson = corridors[0].WaypointsJson, Status = "Pending" },

            // s3: Air DXB -> SIN
            new() { ShipmentId = s3.Id, LegOrder = 1, TransportId = transports[14].Id, OriginName = "Dubai World Central", OriginLat = 25.253, OriginLng = 55.365, DestName = "Singapore Changi Hub", DestLat = 1.364, DestLng = 103.991, RoutePolylineJson = FlightArc((55.365, 25.253), (72.865, 19.089), (103.991, 1.364)), Status = "EnRoute", StartedAt = DateTime.UtcNow.AddHours(-3) },

            // s4: Ship Rotterdam -> Baltic -> Gdansk
            new() { ShipmentId = s4.Id, LegOrder = 1, TransportId = transports[10].Id, OriginName = "Port of Rotterdam", OriginLat = 51.92, OriginLng = 4.47, DestName = "Port of Gdansk", DestLat = 54.40, DestLng = 18.65, RoutePolylineJson = corridors[7].WaypointsJson, Status = "EnRoute", StartedAt = DateTime.UtcNow.AddHours(-20) },

            // s5: Completed Truck FR
            new() { ShipmentId = s5.Id, LegOrder = 1, TransportId = transports[5].Id, OriginName = "Paris North Depot", OriginLat = 48.856, OriginLng = 2.352, DestName = "Marseille Terminal", DestLat = 43.296, DestLng = 5.369, RoutePolylineJson = Poly((2.352, 48.856), (4.835, 45.764), (5.369, 43.296)), Status = "Completed", StartedAt = DateTime.UtcNow.AddDays(-2), CompletedAt = DateTime.UtcNow.AddHours(-2) }
        };

        db.ShipmentLegs.AddRange(legs);
        await db.SaveChangesAsync();

        db.DelayPredictions.AddRange(
            new DelayPrediction
            {
                ShipmentId = s1.Id,
                TransportId = transports[6].Id,
                DelayRiskPercent = 28.4,
                PredictedStatus = "OnTime",
                UpdatedEtaUtc = s1.EstimatedDeliveryUtc,
                ReasonsJson = "[\"Nominal Red Sea transit velocity\",\"Low port congestion at Suez Northbound\"]",
                RecommendedActionsJson = "[\"Maintain current maritime corridor\",\"Pre-clear customs manifest at Rotterdam\"]"
            },
            new DelayPrediction
            {
                ShipmentId = s2.Id,
                TransportId = transports[3].Id,
                DelayRiskPercent = 41.5,
                PredictedStatus = "AtRisk",
                UpdatedEtaUtc = s2.EstimatedDeliveryUtc.AddHours(2),
                ReasonsJson = "[\"Moderate I-10 urban corridor congestion\",\"High cargo payload (860 kg)\"]",
                RecommendedActionsJson = "[\"Evaluate I-40 northern bypass if congestion exceeds 70%\",\"Notify Dallas hub dock scheduler\"]"
            },
            new DelayPrediction
            {
                ShipmentId = s3.Id,
                TransportId = transports[14].Id,
                DelayRiskPercent = 14.2,
                PredictedStatus = "OnTime",
                UpdatedEtaUtc = s3.EstimatedDeliveryUtc,
                ReasonsJson = "[\"Favorable jet-stream tailwinds\",\"Clear terminal weather at Changi\"]",
                RecommendedActionsJson = "[\"No intervention required\"]"
            }
        );

        db.NotificationLogs.AddRange(
            new NotificationLog
            {
                UserId = customer1.Id,
                ShipmentId = s1.Id,
                Channel = "InApp",
                EventType = "Dispatched",
                Message = "Shipment SR-2026-8841 handed off to Cargo Ship SHP-MAERSK-01 bound for Port of Rotterdam.",
                SentAt = DateTime.UtcNow.AddHours(-10)
            },
            new NotificationLog
            {
                UserId = customer1.Id,
                ShipmentId = s2.Id,
                Channel = "SMS",
                EventType = "Dispatched",
                Message = "[SmartRoute AI] Parcel SR-2026-9104 departed Los Angeles via TRK-US-412.",
                SentAt = DateTime.UtcNow.AddHours(-6)
            },
            new NotificationLog
            {
                UserId = customer1.Id,
                ShipmentId = s5.Id,
                Channel = "Email",
                EventType = "Delivered",
                Message = "Shipment SR-2026-5509 has arrived at Marseille Terminal.",
                SentAt = DateTime.UtcNow.AddHours(-2),
                IsRead = true
            }
        );

        await db.SaveChangesAsync();

        await EnsureCustomCustomerDeliveryAsync(db, logger);
    }

    /// <summary>
    /// Ensures the dedicated customer account (99230041158@klu.ac.in) and active multi-modal
    /// delivery (SR-2026-9923) exist on both fresh and previously initialized databases.
    /// </summary>
    private static async Task EnsureCustomCustomerDeliveryAsync(AppDbContext db, ILogger? logger = null)
    {
        const string targetEmail = "99230041158@klu.ac.in";
        const string targetTrackingId = "SR-2026-9923";

        var customer = await db.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == targetEmail);
        if (customer is null)
        {
            customer = new User
            {
                FullName = "Nithees Kumar",
                Email = targetEmail,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Demo@1234", workFactor: 10),
                Role = "Customer",
                CreatedAt = DateTime.UtcNow.AddDays(-2)
            };
            db.Users.Add(customer);
            await db.SaveChangesAsync();
            logger?.LogInformation("Seeded customer account {Email}.", targetEmail);
        }

        if (await db.Shipments.AnyAsync(s => s.TrackingId == targetTrackingId))
        {
            return;
        }

        var truck = await db.Transports.FirstOrDefaultAsync(t => t.Callsign == "TRK-IN-204")
                    ?? await db.Transports.FirstOrDefaultAsync(t => t.Type == "Truck");
        var flight = await db.Transports.FirstOrDefaultAsync(t => t.Callsign == "FLT-SR-706")
                     ?? await db.Transports.FirstOrDefaultAsync(t => t.Type == "Flight");
        if (truck is null) return;

        var shipment = new Shipment
        {
            TrackingId = targetTrackingId,
            CustomerId = customer.Id,
            OriginName = "Mumbai Port Hub, IN",
            DestinationName = flight is not null ? "Dubai World Central, AE" : "Pune Chakan Hub, IN",
            WeightKg = 640,
            Status = "InTransit",
            EstimatedDeliveryUtc = DateTime.UtcNow.AddHours(18),
            CustomerAvailability = "Weekdays 09:00 - 19:00 IST (Gate 2)",
            CreatedAt = DateTime.UtcNow.AddHours(-1)
        };
        db.Shipments.Add(shipment);
        await db.SaveChangesAsync();

        var leg1 = new ShipmentLeg
        {
            ShipmentId = shipment.Id,
            LegOrder = 1,
            TransportId = truck.Id,
            OriginName = "Mumbai Port Hub, IN",
            OriginLat = 18.949,
            OriginLng = 72.949,
            DestName = "Pune Chakan Hub, IN",
            DestLat = 18.520,
            DestLng = 73.856,
            RoutePolylineJson = Poly((72.949, 18.949), (73.055, 19.019), (73.210, 18.880), (73.405, 18.755), (73.680, 18.670), (73.856, 18.520)),
            Status = "EnRoute",
            StartedAt = DateTime.UtcNow.AddHours(-1)
        };
        db.ShipmentLegs.Add(leg1);

        if (flight is not null)
        {
            db.ShipmentLegs.Add(new ShipmentLeg
            {
                ShipmentId = shipment.Id,
                LegOrder = 2,
                TransportId = flight.Id,
                OriginName = "Mumbai Cargo Terminal, IN",
                OriginLat = 19.089,
                OriginLng = 72.865,
                DestName = "Dubai World Central, AE",
                DestLat = 25.253,
                DestLng = 55.365,
                RoutePolylineJson = FlightArc((72.865, 19.089), (55.365, 25.253)),
                Status = "Pending"
            });
        }

        db.DelayPredictions.Add(new DelayPrediction
        {
            ShipmentId = shipment.Id,
            TransportId = truck.Id,
            DelayRiskPercent = 24.5,
            PredictedStatus = "OnTime",
            UpdatedEtaUtc = shipment.EstimatedDeliveryUtc,
            ReasonsJson = "[\"Nominal NH-48 expressway traffic\",\"Clear western ghat weather telemetry\"]",
            RecommendedActionsJson = "[\"Maintain current expressway corridor\",\"Pre-clear airport transfer slot\"]",
            CalculatedAt = DateTime.UtcNow.AddMinutes(-15)
        });

        db.NotificationLogs.Add(new NotificationLog
        {
            UserId = customer.Id,
            ShipmentId = shipment.Id,
            Channel = "Email",
            EventType = "Dispatched",
            Message = $"Shipment {targetTrackingId} dispatched from Mumbai Port Hub via {truck.Callsign}. Delay alerts active for {targetEmail}.",
            SentAt = DateTime.UtcNow.AddMinutes(-30)
        });

        await db.SaveChangesAsync();
        logger?.LogInformation("Seeded delivery {TrackingId} for customer {Email}.", targetTrackingId, targetEmail);
    }

    /// <summary>
    /// Upgrades sparse placeholder routes (both fresh and existing databases) to dense OSRM road polylines,
    /// water-only maritime lanes, and great-circle flight arcs.
    /// </summary>
    public static async Task EnsureRealRoutesAsync(
        AppDbContext db,
        IRouteOptimizationService optimizer,
        ILogger? logger = null)
    {
        var updated = 0;

        // 1. Upgrade RouteCorridors (Truck roads via OSRM, Ship water lanes)
        var corridors = await db.RouteCorridors.ToListAsync();
        foreach (var c in corridors)
        {
            var pts = MappingHelpers.ParsePolyline(c.WaypointsJson);
            if (c.Mode == "Truck" && pts.Count is >= 2 and < 40)
            {
                var (primary, _, engine) = await optimizer.ComputeSegmentAsync(
                    "Truck", pts[0][1], pts[0][0], pts[^1][1], pts[^1][0]);
                if (engine == "OSRM" && primary.Count >= 40)
                {
                    c.WaypointsJson = JsonSerializer.Serialize(primary);
                    updated++;
                }
            }
            else if (c.Mode == "Ship")
            {
                var seaKey = c.Name switch
                {
                    "Suez-Mediterranean-Rotterdam Maritime Lane" => "MAERSK_IN_NL",
                    "Malacca-East Asia Maritime Lane" => "PACIFIC_SG_CN",
                    "Trans-Atlantic North Shipping Corridor" => "NORDIC_NL_US",
                    "North Sea-Baltic Maritime Corridor" => "BALTIC_NL_PL",
                    _ => null
                };
                if (seaKey is not null && VerifiedDbSeaCorridors.Value.TryGetValue(seaKey, out var verifiedSea))
                {
                    if (!string.Equals(c.WaypointsJson, verifiedSea, StringComparison.Ordinal))
                    {
                        c.WaypointsJson = verifiedSea;
                        updated++;
                    }
                }
                else if (pts.Count is >= 2 and < 35)
                {
                    c.WaypointsJson = WaterLane(pts.Select(p => (p[0], p[1])).ToArray());
                    updated++;
                }
            }
        }

        // 1b. Clean up legacy -GLB- DB rows if not tied to any shipment (high-scale 250 OSRM fleet now runs in-memory)
        var legacyGlb = await db.Transports
            .Where(t => t.Callsign.Contains("-GLB-") && !db.ShipmentLegs.Any(l => l.TransportId == t.Id))
            .ToListAsync();
        if (legacyGlb.Count > 0)
        {
            db.Transports.RemoveRange(legacyGlb);
            await db.SaveChangesAsync();
            logger?.LogInformation("Removed {Count} legacy synthetic -GLB- DB transports so real-road cache governs fleet.", legacyGlb.Count);
        }

        // 2. Upgrade Transports DefaultRouteJson
        var transports = await db.Transports.ToListAsync();
        foreach (var t in transports)
        {
            var pts = MappingHelpers.ParsePolyline(t.DefaultRouteJson);
            if (pts.Count < 2) continue;

            if (t.Type == "Truck" && pts.Count < 40)
            {
                var (primary, _, engine) = await optimizer.ComputeSegmentAsync(
                    "Truck", pts[0][1], pts[0][0], pts[^1][1], pts[^1][0]);
                if (engine == "OSRM" && primary.Count >= 40)
                {
                    t.DefaultRouteJson = JsonSerializer.Serialize(primary);
                    t.CurrentLng = primary[0][0];
                    t.CurrentLat = primary[0][1];
                    updated++;
                }
            }
            else if (t.Type == "Ship")
            {
                var shipKey = t.Callsign switch
                {
                    "SHP-MAERSK-01" => "MAERSK_IN_NL",
                    "SHP-NORDIC-02" => "NORDIC_NL_US",
                    "SHP-PACIFIC-03" => "PACIFIC_SG_CN",
                    "SHP-PANAMA-04" => "PANAMA_JM_LA",
                    "SHP-BALTIC-05" => "BALTIC_NL_PL",
                    "SHP-ARABIA-06" => "ARABIA_AE_SG",
                    _ => null
                };
                if (shipKey is not null && VerifiedDbSeaCorridors.Value.TryGetValue(shipKey, out var verifiedShipJson))
                {
                    if (!string.Equals(t.DefaultRouteJson, verifiedShipJson, StringComparison.Ordinal))
                    {
                        t.DefaultRouteJson = verifiedShipJson;
                        var vPts = MappingHelpers.ParsePolyline(verifiedShipJson);
                        if (vPts.Count >= 2)
                        {
                            var mid = vPts[vPts.Count / 3];
                            t.CurrentLng = mid[0];
                            t.CurrentLat = mid[1];
                        }
                        updated++;
                    }
                }
                else if (pts.Count < 35)
                {
                    t.DefaultRouteJson = WaterLane(pts.Select(p => (p[0], p[1])).ToArray());
                    updated++;
                }
            }
            else if (t.Type == "Flight" && pts.Count < 25)
            {
                t.DefaultRouteJson = FlightArc(pts.Select(p => (p[0], p[1])).ToArray());
                updated++;
            }
        }

        // 3. Upgrade ShipmentLegs RoutePolylineJson & AlternativeRouteJson
        var legs = await db.ShipmentLegs.Include(l => l.Transport).ToListAsync();
        foreach (var leg in legs)
        {
            var mode = leg.Transport?.Type ?? "Truck";
            var pts = MappingHelpers.ParsePolyline(leg.RoutePolylineJson);

            if (mode == "Truck" && pts.Count < 40)
            {
                var (primary, alt, engine) = await optimizer.ComputeSegmentAsync(
                    "Truck", leg.OriginLat, leg.OriginLng, leg.DestLat, leg.DestLng);
                if (engine == "OSRM" && primary.Count >= 40)
                {
                    leg.RoutePolylineJson = JsonSerializer.Serialize(primary);
                    if (alt is not null) leg.AlternativeRouteJson = JsonSerializer.Serialize(alt);
                    if (leg.Status == "EnRoute" && leg.Transport is not null)
                    {
                        leg.Transport.CurrentLng = primary[0][0];
                        leg.Transport.CurrentLat = primary[0][1];
                    }
                    updated++;
                }
            }
            else if (mode == "Ship")
            {
                var legKey = leg.Transport?.Callsign switch
                {
                    "SHP-MAERSK-01" => "MAERSK_IN_NL",
                    "SHP-NORDIC-02" => "NORDIC_NL_US",
                    "SHP-PACIFIC-03" => "PACIFIC_SG_CN",
                    "SHP-PANAMA-04" => "PANAMA_JM_LA",
                    "SHP-BALTIC-05" => "BALTIC_NL_PL",
                    "SHP-ARABIA-06" => "ARABIA_AE_SG",
                    _ => null
                };
                if (legKey is not null && VerifiedDbSeaCorridors.Value.TryGetValue(legKey, out var verifiedLegJson))
                {
                    if (!string.Equals(leg.RoutePolylineJson, verifiedLegJson, StringComparison.Ordinal))
                    {
                        leg.RoutePolylineJson = verifiedLegJson;
                        updated++;
                    }
                }
                else if (pts.Count < 35)
                {
                    var (primary, alt, _) = await optimizer.ComputeSegmentAsync(
                        "Ship", leg.OriginLat, leg.OriginLng, leg.DestLat, leg.DestLng);
                    leg.RoutePolylineJson = WaterLane(primary.Select(p => (p[0], p[1])).ToArray());
                    if (alt is not null) leg.AlternativeRouteJson = JsonSerializer.Serialize(alt);
                    updated++;
                }
            }
            else if (mode == "Flight" && pts.Count < 25)
            {
                var (primary, alt, _) = await optimizer.ComputeSegmentAsync(
                    "Flight", leg.OriginLat, leg.OriginLng, leg.DestLat, leg.DestLng);
                leg.RoutePolylineJson = JsonSerializer.Serialize(primary);
                if (alt is not null) leg.AlternativeRouteJson = JsonSerializer.Serialize(alt);
                updated++;
            }
        }

        // Upgrade any antimeridian-crossing routes so flat Mercator map never draws backwards lines
        foreach (var t in transports)
        {
            var pts = MappingHelpers.ParsePolyline(t.DefaultRouteJson);
            var crossesDateline = false;
            for (var i = 0; i < pts.Count - 1; i++)
            {
                if (Math.Abs(pts[i + 1][0] - pts[i][0]) > 180) { crossesDateline = true; break; }
            }
            if (crossesDateline && t.Callsign == "SHP-BALTIC-05")
            {
                var baltic = WaterLane((4.47, 51.92), (4.6, 53.5), (7.5, 55.5), (8.2, 57.3), (10.6, 57.8), (11.6, 56.5), (12.65, 55.65), (12.8, 55.2), (14.5, 55.1), (18.65, 54.40));
                t.DefaultRouteJson = baltic;
                t.CurrentLat = 57.3;
                t.CurrentLng = 8.2;
                var leg = await db.ShipmentLegs.FirstOrDefaultAsync(l => l.TransportId == t.Id && l.Status == "EnRoute");
                if (leg is not null)
                {
                    leg.OriginName = "Port of Rotterdam"; leg.OriginLat = 51.92; leg.OriginLng = 4.47;
                    leg.DestName = "Port of Gdansk"; leg.DestLat = 54.40; leg.DestLng = 18.65;
                    leg.RoutePolylineJson = baltic;
                }
                updated++;
            }
            else if (crossesDateline && t.Callsign == "FLT-SR-704")
            {
                t.DefaultRouteJson = FlightArc((103.991, 1.364), (113.918, 22.308), (121.805, 31.144), (139.779, 35.549));
                t.CurrentLat = 31.2;
                t.CurrentLng = 126.5;
                updated++;
            }
        }

        if (updated > 0)
        {
            await db.SaveChangesAsync();
            logger?.LogInformation("Upgraded {Count} route polylines to real OSRM roads / water lanes / great-circle arcs.", updated);
        }

        // Seed MSSQL CachedRoutes table from local verified OSRM cache on first boot (avoids rate limits)
        if (!await db.CachedRoutes.AnyAsync())
        {
            var preCached = ScaleFleetGenerator.LoadRealOsrmRoadCache();
            if (preCached.Count > 0)
            {
                var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var batch = new List<CachedRoute>(preCached.Count);
                foreach (var r in preCached)
                {
                    if (r.path is null || r.path.Count < 4) continue;
                    var oLat = r.path[0][1];
                    var oLng = r.path[0][0];
                    var dLat = r.path[^1][1];
                    var dLng = r.path[^1][0];
                    var key = OsrmRouteQueueService.BuildRouteKey(oLat, oLng, dLat, dLng);
                    if (!seenKeys.Add(key)) continue;

                    batch.Add(new CachedRoute
                    {
                        RouteKey = key,
                        Mode = "Truck",
                        OriginName = r.originName,
                        DestName = r.destinationName,
                        OriginLat = oLat,
                        OriginLng = oLng,
                        DestLat = dLat,
                        DestLng = dLng,
                        DistanceKm = Math.Round(r.distanceKm, 2),
                        IsVerifiedOsrm = true,
                        PolylineJson = JsonSerializer.Serialize(r.path),
                        CreatedAt = DateTime.UtcNow
                    });
                }

                if (batch.Count > 0)
                {
                    db.CachedRoutes.AddRange(batch);
                    await db.SaveChangesAsync();
                    logger?.LogInformation("Seeded {Count} verified OSRM driving routes into MSSQL CachedRoutes.", batch.Count);
                }
            }
        }
    }

    public static async Task EnsureGlobalScaleFleetAsync(AppDbContext db, ILogger? logger = null)
    {
        const int targetTrucks = 250;
        const int targetShips = 20;
        const int targetFlights = 50;

        var existingTransports = await db.Transports
            .AsNoTracking()
            .Select(t => new { t.Callsign, t.Type })
            .ToListAsync();

        var existingCallsigns = existingTransports
            .Select(t => t.Callsign)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var trucksNeeded = Math.Max(0, targetTrucks - existingTransports.Count(t => t.Type == "Truck"));
        var shipsNeeded = Math.Max(0, targetShips - existingTransports.Count(t => t.Type == "Ship"));
        var flightsNeeded = Math.Max(0, targetFlights - existingTransports.Count(t => t.Type == "Flight"));

        if (trucksNeeded == 0 && shipsNeeded == 0 && flightsNeeded == 0)
        {
            return;
        }

        var operators = await db.Operators.AsNoTracking().OrderBy(o => o.Id).ToListAsync();
        if (operators.Count == 0) return;

        var truckOps = operators.Where(o => o.RoleTitle == "Driver").ToList();
        var shipOps = operators.Where(o => o.RoleTitle == "Captain").ToList();
        var flightOps = operators.Where(o => o.RoleTitle == "Pilot").ToList();
        if (truckOps.Count == 0) truckOps = operators;
        if (shipOps.Count == 0) shipOps = operators;
        if (flightOps.Count == 0) flightOps = operators;

        var toAdd = new List<Transport>(trucksNeeded + shipsNeeded + flightsNeeded);

        // 1. Expand Trucks across same-continent regional highway corridors
        if (trucksNeeded > 0)
        {
            var truckHubsByRegion = TransportModeCatalog.GlobalHubs
                .Where(h => h.Modes.Contains("Truck"))
                .GroupBy(h => h.Region)
                .ToList();

            var regionalPairs = new List<(GlobalHubDefinition A, GlobalHubDefinition B)>();
            foreach (var group in truckHubsByRegion)
            {
                var list = group.ToList();
                for (var i = 0; i < list.Count; i++)
                {
                    for (var j = i + 1; j < list.Count; j++)
                    {
                        var dist = GeoMath.HaversineKm(list[i].Lat, list[i].Lng, list[j].Lat, list[j].Lng);
                        if (dist is >= 80 and <= 3600)
                        {
                            regionalPairs.Add((list[i], list[j]));
                        }
                    }
                }
            }

            var truckDef = TransportModeCatalog.Resolve("Truck");
            var added = 0;
            var seq = 1;
            while (added < trucksNeeded && regionalPairs.Count > 0)
            {
                var callsign = $"TRK-GLB-{seq:D3}";
                seq++;
                if (existingCallsigns.Contains(callsign)) continue;
                existingCallsigns.Add(callsign);

                var (hubA, hubB) = regionalPairs[added % regionalPairs.Count];
                var jitter = ((added % 7) - 3) * 0.04;
                var pts = BuildSmoothSurfacePolyline(hubA.Lat, hubA.Lng, hubB.Lat, hubB.Lng, jitter, steps: 14);
                var (startLat, startLng, heading) = PickStaggeredPoint(pts, added);
                var op = truckOps[added % truckOps.Count];
                var speed = Math.Round(truckDef.DefaultSpeedKmh + ((added % 5) - 2) * 3.5, 1);

                toAdd.Add(new Transport
                {
                    Callsign = callsign,
                    RegistrationId = $"REG-TRK-{seq:D4}",
                    Type = truckDef.Key,
                    OperatorId = op.Id,
                    CurrentLat = startLat,
                    CurrentLng = startLng,
                    Heading = heading,
                    SpeedKmh = speed,
                    AltitudeMeters = truckDef.DefaultAltitudeMeters,
                    Status = "EnRoute",
                    BehaviorProfileJson = $"{{\"cruisingSpeed\":{speed},\"sensitivity\":{truckDef.HazardSensitivity}}}",
                    DefaultRouteJson = JsonSerializer.Serialize(pts)
                });
                added++;
            }
        }

        // 2. Expand Ships along water-only MaritimeGraph lanes (avoiding dateline wrap-around)
        if (shipsNeeded > 0)
        {
            var seaHubs = TransportModeCatalog.GlobalHubs.Where(h => h.Modes.Contains("Ship")).ToList();
            var seaPairs = new List<(GlobalHubDefinition A, GlobalHubDefinition B)>();
            for (var i = 0; i < seaHubs.Count; i++)
            {
                for (var j = i + 1; j < seaHubs.Count; j++)
                {
                    if (Math.Abs(seaHubs[i].Lng - seaHubs[j].Lng) > 155) continue;
                    var dist = GeoMath.HaversineKm(seaHubs[i].Lat, seaHubs[i].Lng, seaHubs[j].Lat, seaHubs[j].Lng);
                    if (dist >= 400) seaPairs.Add((seaHubs[i], seaHubs[j]));
                }
            }

            var shipDef = TransportModeCatalog.Resolve("Ship");
            var added = 0;
            var seq = 1;
            while (added < shipsNeeded && seaPairs.Count > 0)
            {
                var callsign = $"SHP-GLB-{seq:D3}";
                seq++;
                if (existingCallsigns.Contains(callsign)) continue;
                existingCallsigns.Add(callsign);

                var (hubA, hubB) = seaPairs[added % seaPairs.Count];
                var (rawPrimary, _, _) = RouteOptimizationService.ComputeMaritimeRoute(hubA.Lat, hubA.Lng, hubB.Lat, hubB.Lng);
                var pts = rawPrimary.Count >= 2 && !CrossesDateline(rawPrimary)
                    ? DensifyWaterPath(rawPrimary)
                    : [new[] { hubA.Lng, hubA.Lat }, new[] { hubB.Lng, hubB.Lat }];
                var (startLat, startLng, heading) = PickStaggeredPoint(pts, added);
                var op = shipOps[added % shipOps.Count];
                var speed = Math.Round(shipDef.DefaultSpeedKmh + ((added % 5) - 2) * 1.5, 1);

                toAdd.Add(new Transport
                {
                    Callsign = callsign,
                    RegistrationId = $"IMO-88{seq:D5}",
                    Type = shipDef.Key,
                    OperatorId = op.Id,
                    CurrentLat = startLat,
                    CurrentLng = startLng,
                    Heading = heading,
                    SpeedKmh = speed,
                    AltitudeMeters = shipDef.DefaultAltitudeMeters,
                    Status = "EnRoute",
                    BehaviorProfileJson = $"{{\"cruisingSpeed\":{speed},\"sensitivity\":{shipDef.HazardSensitivity}}}",
                    DefaultRouteJson = JsonSerializer.Serialize(pts)
                });
                added++;
            }
        }

        // 3. Expand Cargo Flights along GreatCircle arcs across international air cargo hubs
        if (flightsNeeded > 0)
        {
            var airHubs = TransportModeCatalog.GlobalHubs.Where(h => h.Modes.Contains("Flight")).ToList();
            var airPairs = new List<(GlobalHubDefinition A, GlobalHubDefinition B)>();
            for (var i = 0; i < airHubs.Count; i++)
            {
                for (var j = i + 1; j < airHubs.Count; j++)
                {
                    if (Math.Abs(airHubs[i].Lng - airHubs[j].Lng) > 165) continue;
                    var dist = GeoMath.HaversineKm(airHubs[i].Lat, airHubs[i].Lng, airHubs[j].Lat, airHubs[j].Lng);
                    if (dist >= 550) airPairs.Add((airHubs[i], airHubs[j]));
                }
            }

            var flightDef = TransportModeCatalog.Resolve("Flight");
            var added = 0;
            var seq = 1;
            while (added < flightsNeeded && airPairs.Count > 0)
            {
                var callsign = $"FLT-GLB-{seq:D3}";
                seq++;
                if (existingCallsigns.Contains(callsign)) continue;
                existingCallsigns.Add(callsign);

                var (hubA, hubB) = airPairs[added % airPairs.Count];
                var latOffset = ((added % 5) - 2) * 0.45;
                var pts = GeoMath.GreatCircleArc(hubA.Lat, hubA.Lng, hubB.Lat, hubB.Lng, 22, lateralOffsetDeg: latOffset);
                var (startLat, startLng, heading) = PickStaggeredPoint(pts, added);
                var op = flightOps[added % flightOps.Count];
                var speed = Math.Round(flightDef.DefaultSpeedKmh + ((added % 5) - 2) * 14.0, 1);

                toAdd.Add(new Transport
                {
                    Callsign = callsign,
                    RegistrationId = $"N{seq:D3}GL",
                    Type = flightDef.Key,
                    OperatorId = op.Id,
                    CurrentLat = startLat,
                    CurrentLng = startLng,
                    Heading = heading,
                    SpeedKmh = speed,
                    AltitudeMeters = flightDef.DefaultAltitudeMeters + (added % 6) * 200,
                    Status = "EnRoute",
                    BehaviorProfileJson = $"{{\"cruisingSpeed\":{speed},\"sensitivity\":{flightDef.HazardSensitivity}}}",
                    DefaultRouteJson = JsonSerializer.Serialize(pts)
                });
                added++;
            }
        }

        if (toAdd.Count > 0)
        {
            db.Transports.AddRange(toAdd);
            await db.SaveChangesAsync();
            logger?.LogInformation("Provisioned {Count} additional global fleet agents (target: 250 Trucks, 50 Flights, 20 Ships).", toAdd.Count);
        }
    }

    private static List<double[]> BuildSmoothSurfacePolyline(
        double lat1, double lng1, double lat2, double lng2, double curveDeg, int steps)
    {
        var pts = new List<double[]>(steps + 1);
        for (var i = 0; i <= steps; i++)
        {
            var t = i / (double)steps;
            var bow = Math.Sin(t * Math.PI) * curveDeg;
            pts.Add([
                Math.Round(lng1 + (lng2 - lng1) * t + bow, 5),
                Math.Round(lat1 + (lat2 - lat1) * t - bow * 0.5, 5)
            ]);
        }
        return pts;
    }

    private static List<double[]> DensifyWaterPath(List<double[]> raw)
    {
        var all = new List<double[]>();
        for (var i = 0; i < raw.Count - 1; i++)
        {
            var dist = GeoMath.HaversineKm(raw[i][1], raw[i][0], raw[i + 1][1], raw[i + 1][0]);
            var steps = Math.Clamp((int)Math.Ceiling(dist / 220.0), 2, 12);
            var seg = GeoMath.GreatCircleArc(raw[i][1], raw[i][0], raw[i + 1][1], raw[i + 1][0], steps);
            if (all.Count > 0 && seg.Count > 1) all.AddRange(seg.Skip(1));
            else all.AddRange(seg);
        }
        return all;
    }

    private static bool CrossesDateline(List<double[]> pts)
    {
        for (var i = 0; i < pts.Count - 1; i++)
        {
            if (Math.Abs(pts[i + 1][0] - pts[i][0]) > 170) return true;
        }
        return false;
    }

    private static (double Lat, double Lng, double Heading) PickStaggeredPoint(List<double[]> pts, int seed)
    {
        if (pts.Count < 2) return (pts[0][1], pts[0][0], 0);
        var idx = Math.Abs(seed * 3) % (pts.Count - 1);
        var a = pts[idx];
        var b = pts[idx + 1];
        var heading = Math.Round(GeoMath.BearingDegrees(a[1], a[0], b[1], b[0]), 1);
        return (Math.Round(a[1], 5), Math.Round(a[0], 5), heading);
    }
}
