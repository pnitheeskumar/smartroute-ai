using System.ComponentModel.DataAnnotations;
using SmartRouteAI.Api.Services;

namespace SmartRouteAI.Api.Models;

// Auth DTOs
public record RegisterRequest(
    [Required, NotBlank(MinLength = 2, MaxLength = 120)] string FullName,
    [Required, EmailAddress, MaxLength(180)] string Email,
    [Required, StrongPassword] string Password,
    [AllowedSet("Customer", "Driver", AllowNullOrEmpty = true)] string Role = "Customer"
);

public record LoginRequest(
    [Required, EmailAddress, MaxLength(180)] string Email,
    [Required, MinLength(1), MaxLength(100)] string Password
);

public record ForgotPasswordRequest([Required, EmailAddress, MaxLength(180)] string Email);

public record ResetPasswordRequest(
    [Required, NotBlank(MinLength = 8, MaxLength = 256)] string Token,
    [Required, StrongPassword] string NewPassword
);

public record AuthUserDto(int Id, string FullName, string Email, string Role);

public record RefreshTokenRequest(string? RefreshToken = null);

public record AuthResponse(string AccessToken, DateTime ExpiresAtUtc, AuthUserDto User, string? RefreshToken = null);

// Admin & CRUD DTOs
public record AdminKpisDto(
    int ActiveTransports,
    int TrucksCount,
    int ShipsCount,
    int FlightsCount,
    int TotalShipments,
    int InTransitShipments,
    int DelayedShipments,
    int DeliveredShipments,
    double AverageDelayRiskPercent,
    double OnTimeRatePercent,
    int ActiveChaosZones,
    Dictionary<string, int>? ModeCounts = null
);

public record DriverShiftStartRequest(
    [ValidTransportMode(AllowNullOrEmpty = true)] string? Mode,
    [MaxLength(48)] string? Callsign,
    [MaxLength(48)] string? RegistrationId,
    [MaxLength(140)] string? OriginName,
    [Range(-90.0, 90.0)] double? OriginLat,
    [Range(-180.0, 180.0)] double? OriginLng,
    [MaxLength(140)] string? DestName,
    [Range(-90.0, 90.0)] double? DestLat,
    [Range(-180.0, 180.0)] double? DestLng,
    [Range(1.0, 2000.0)] double? SpeedKmh
);

public record DriverShiftEndRequest([Range(1, int.MaxValue)] int TransportId);

public record DriverIncidentRequest(
    [Range(1, int.MaxValue)] int TransportId,
    [AllowedSet("Storm", "TrafficJam", AllowNullOrEmpty = true)] string? Type,
    [Range(0.1, 1.0)] double? Severity,
    [Range(10.0, 1200.0)] double? RadiusKm
);

public record DriverUpsertRequest(
    [Required, NotBlank(MinLength = 2, MaxLength = 120)] string FullName,
    [Required, EmailAddress, MaxLength(180)] string Email,
    [StrongPassword] string? Password,
    [Required, AllowedSet("Driver", "Pilot", "Captain")] string RoleTitle,
    [Required, NotBlank(MinLength = 3, MaxLength = 48)] string LicenseNumber,
    [Range(0, 60)] int ExperienceYears,
    [Range(1.0, 5.0)] double Rating,
    [AllowedSet("OnDuty", "OffDuty", "InTransit", "Resting", AllowNullOrEmpty = true)] string Status
);

public record CustomerUpsertRequest(
    [Required, NotBlank(MinLength = 2, MaxLength = 120)] string FullName,
    [Required, EmailAddress, MaxLength(180)] string Email,
    [StrongPassword] string? Password
);

public record TransportUpsertRequest(
    [Required, NotBlank(MinLength = 2, MaxLength = 48)] string Callsign,
    [Required, NotBlank(MinLength = 2, MaxLength = 48)] string RegistrationId,
    [Required, ValidTransportMode] string Type,
    [Range(1, int.MaxValue)] int OperatorId,
    [Range(-90.0, 90.0)] double CurrentLat,
    [Range(-180.0, 180.0)] double CurrentLng,
    [Range(0.0, 2000.0)] double SpeedKmh,
    [Range(-500.0, 30000.0)] double AltitudeMeters,
    [AllowedSet("Idle", "Loading", "EnRoute", "Delayed", "Rerouting", "Arrived", AllowNullOrEmpty = true)] string Status
);

// Shipment & Leg DTOs
public record CreateShipmentLegInput(
    [Range(1, int.MaxValue)] int TransportId,
    [Required, NotBlank(MinLength = 2, MaxLength = 120)] string OriginName,
    [Range(-90.0, 90.0)] double OriginLat,
    [Range(-180.0, 180.0)] double OriginLng,
    [Required, NotBlank(MinLength = 2, MaxLength = 120)] string DestName,
    [Range(-90.0, 90.0)] double DestLat,
    [Range(-180.0, 180.0)] double DestLng
);

public record CreateShipmentRequest(
    [Range(1, int.MaxValue)] int CustomerId,
    [Required, NotBlank(MinLength = 2, MaxLength = 120)] string OriginName,
    [Required, NotBlank(MinLength = 2, MaxLength = 120)] string DestinationName,
    [Range(0.1, 500000.0)] double WeightKg,
    [Required, MinLength(1), MaxLength(20)] List<CreateShipmentLegInput> Legs
);

public record UpdateShipmentStatusRequest(
    [Required, AllowedSet("Pending", "InTransit", "EnRoute", "Delayed", "Completed", "Arrived", "Delivered")] string Status,
    int? LegId = null,
    [MaxLength(400)] string? Reason = null
);

public record AvailabilityRequest([Required, NotBlank(MinLength = 3, MaxLength = 160)] string AvailabilityWindow);
public record RescheduleRequest(
    DateTime RequestedDeliveryUtc,
    [MaxLength(160)] string? Note = null
);

public record OperatorSummaryDto(
    int Id,
    string FullName,
    string RoleTitle,
    string LicenseNumber,
    int ExperienceYears,
    double Rating,
    string AvatarSeed,
    string Status
);

public record DelayPredictionDto(
    int Id,
    int ShipmentId,
    int TransportId,
    double DelayRiskPercent,
    string PredictedStatus,
    DateTime UpdatedEtaUtc,
    List<string> Reasons,
    List<string> RecommendedActions,
    DateTime CalculatedAt
);

public record ShipmentLegDto(
    int Id,
    int LegOrder,
    int TransportId,
    string TransportCallsign,
    string TransportType,
    string OriginName,
    double OriginLat,
    double OriginLng,
    string DestName,
    double DestLat,
    double DestLng,
    List<double[]> RoutePolyline,
    List<double[]>? AlternativeRoute,
    string Status,
    DateTime? StartedAt,
    DateTime? CompletedAt,
    string? OperatorName = null,
    string? OperatorLicense = null,
    double? CurrentSpeedKmh = null,
    double? ProgressPercent = null,
    string? ActiveHazardType = null,
    string? ActiveHazardReason = null
);

public record ShipmentDto(
    int Id,
    string TrackingId,
    int CustomerId,
    string CustomerName,
    string CustomerEmail,
    string OriginName,
    string DestinationName,
    double WeightKg,
    string Status,
    DateTime EstimatedDeliveryUtc,
    string? CustomerAvailability,
    DateTime? RescheduleRequestedUtc,
    DateTime CreatedAt,
    List<ShipmentLegDto> Legs,
    DelayPredictionDto? LatestPrediction
);

// Route Optimization DTOs
public record WaypointInput(
    [Required, NotBlank(MinLength = 1, MaxLength = 140)] string Name,
    [Range(-90.0, 90.0)] double Lat,
    [Range(-180.0, 180.0)] double Lng
);

public record RouteOptimizeRequest(
    [ValidTransportMode(AllowNullOrEmpty = true)] string Mode, // Truck | Ship | Flight | Rail | CargoDrone
    [Required] WaypointInput Origin,
    [Required, MinLength(1), MaxLength(30)] List<WaypointInput> Stops,
    bool ReturnToOrigin = false
);

public record RouteOptimizeResponse(
    string Mode,
    List<WaypointInput> OrderedStops,
    double TotalDistanceKm,
    double EstimatedDurationMinutes,
    List<double[]> PrimaryPolyline,
    List<double[]>? AlternativePolyline,
    string SourceEngine, // OSRM | MaritimeGraph | GreatCircle | CachedCorridor
    double UnoptimizedDistanceKm = 0,
    double DistanceSavedKm = 0
);

public record PublicShipmentDto(
    string TrackingId,
    string OriginName,
    string DestinationName,
    double WeightKg,
    string Status,
    DateTime EstimatedDeliveryUtc,
    List<ShipmentLegDto> Legs,
    DelayPredictionDto? LatestPrediction,
    TransportTelemetryDto? ActiveCarrier
);

// ML.NET Inference DTOs
public record PredictDelayRequest(
    int? ShipmentId,
    int? TransportId,
    [Required, ValidTransportMode] string TransportType,
    [Range(0.1, 50000.0)] double DistanceKm,
    [Range(0.0, 1.0)] double TrafficOrCongestionIndex,
    [Range(0.0, 1.0)] double WeatherSeverity,
    [Range(0.1, 500000.0)] double CargoWeightKg,
    [Range(0, 23)] int TimeOfDayHour,
    [Range(0, 100)] int StopsRemaining,
    [Range(0, 60)] int OperatorExperienceYears
);

// Simulation & SignalR Telemetry DTOs
public record SimulationSpeedRequest(int Multiplier); // 1, 5, 20, 50

public record CreateChaosZoneRequest(
    [Required, AllowedSet("Storm", "TrafficJam")] string Type, // Storm | TrafficJam
    [Range(-90.0, 90.0)] double CenterLat,
    [Range(-180.0, 180.0)] double CenterLng,
    [Range(10.0, 1200.0)] double RadiusKm = 180,
    [Range(0.1, 1.0)] double Severity = 0.75
);

public record SimulationStateDto(
    bool IsRunning,
    int TimeMultiplier,
    long TickCount,
    List<ChaosZoneDto> ActiveChaosZones
);

public record ChaosZoneDto(
    int Id,
    string Type,
    double CenterLat,
    double CenterLng,
    double RadiusKm,
    double Severity,
    bool IsActive,
    DateTime CreatedAt
);

public record TransportTelemetryDto(
    int Id,
    string Callsign,
    string RegistrationId,
    string Type,
    double Lat,
    double Lng,
    double Heading,
    double SpeedKmh,
    double AltitudeMeters,
    string Status,
    int? ActiveShipmentId,
    string? ActiveTrackingId,
    string? OriginName,
    string? DestinationName,
    double TotalDistanceKm,
    double RemainingDistanceKm,
    double ProgressPercent,
    double EstimatedMinutesRemaining,
    DateTime EstimatedArrivalUtc,
    double CargoWeightKg,
    OperatorSummaryDto? Operator,
    DelayPredictionDto? LatestPrediction,
    List<double[]>? ActiveRoute,
    List<double[]>? AlternativeRoute,
    string? ActiveHazardType = null,
    string? ActiveHazardReason = null
);

public record NotificationDto(
    int Id,
    int UserId,
    int? ShipmentId,
    string Channel,
    string EventType,
    string Message,
    DateTime SentAt,
    bool IsRead
);

public record FleetClusterDto(
    double Lat,
    double Lng,
    int TotalCount,
    int TruckCount,
    int ShipCount,
    int FlightCount,
    int DelayedCount,
    string Label
);

public record FleetStatsDto(
    int TotalTransports,
    int TruckCount,
    int ShipCount,
    int FlightCount,
    int DelayedCount,
    Dictionary<string, int> ModeCounts,
    Dictionary<string, double> AvgSpeedByMode,
    Dictionary<string, int> DelayedByMode
);

public record TelemetryFrameDto(
    FleetStatsDto Stats,
    List<FleetClusterDto> Clusters,
    List<TransportTelemetryDto> Vehicles,
    List<TransportTelemetryDto> DisruptedSample
);

public record ViewportSubscription(
    double West,
    double South,
    double East,
    double North,
    double Zoom,
    string ModeFilter = "All",
    int? SelectedId = null
);
