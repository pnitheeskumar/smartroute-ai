using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SmartRouteAI.Api.Models;

public class User
{
    public int Id { get; set; }

    [Required, MaxLength(120)]
    public string FullName { get; set; } = string.Empty;

    [Required, MaxLength(180)]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string PasswordHash { get; set; } = string.Empty;

    [Required, MaxLength(32)]
    public string Role { get; set; } = "Customer"; // Admin | Driver | Customer

    [MaxLength(256)]
    public string? RefreshToken { get; set; }

    public DateTime? RefreshTokenExpiry { get; set; }

    [MaxLength(256)]
    public string? ResetToken { get; set; }

    public DateTime? ResetTokenExpiry { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public Operator? OperatorProfile { get; set; }
    public ICollection<Shipment> Shipments { get; set; } = new List<Shipment>();
    public ICollection<NotificationLog> Notifications { get; set; } = new List<NotificationLog>();
}

public class Operator
{
    public int Id { get; set; }

    public int? UserId { get; set; }
    public User? User { get; set; }

    [Required, MaxLength(120)]
    public string FullName { get; set; } = string.Empty;

    [Required, MaxLength(32)]
    public string RoleTitle { get; set; } = "Driver"; // Driver | Pilot | Captain

    [Required, MaxLength(48)]
    public string LicenseNumber { get; set; } = string.Empty;

    public int ExperienceYears { get; set; }

    public double Rating { get; set; } = 4.8;

    [Required, MaxLength(80)]
    public string AvatarSeed { get; set; } = string.Empty;

    [Required, MaxLength(32)]
    public string Status { get; set; } = "OnDuty"; // OnDuty | OffDuty | InTransit | Resting

    public ICollection<Transport> Transports { get; set; } = new List<Transport>();
}

public class Transport
{
    public int Id { get; set; }

    [Required, MaxLength(48)]
    public string Callsign { get; set; } = string.Empty;

    [Required, MaxLength(48)]
    public string RegistrationId { get; set; } = string.Empty;

    [Required, MaxLength(24)]
    public string Type { get; set; } = "Truck"; // Truck | Ship | Flight

    public int OperatorId { get; set; }
    public Operator? Operator { get; set; }

    public double CurrentLat { get; set; }
    public double CurrentLng { get; set; }
    public double Heading { get; set; }
    public double SpeedKmh { get; set; }
    public double AltitudeMeters { get; set; }

    [Required, MaxLength(32)]
    public string Status { get; set; } = "EnRoute"; // Idle | Loading | EnRoute | Delayed | Rerouting | Arrived

    [Required]
    public string BehaviorProfileJson { get; set; } = "{}";

    /// <summary>
    /// Pre-cached corridor coordinates [[lng, lat], ...] so idle/roaming vehicles continue realistic movement.
    /// </summary>
    [Required]
    public string DefaultRouteJson { get; set; } = "[]";

    public ICollection<ShipmentLeg> ShipmentLegs { get; set; } = new List<ShipmentLeg>();
    public ICollection<DelayPrediction> DelayPredictions { get; set; } = new List<DelayPrediction>();
}

public class Shipment
{
    public int Id { get; set; }

    [Required, MaxLength(32)]
    public string TrackingId { get; set; } = string.Empty;

    public int CustomerId { get; set; }
    public User? Customer { get; set; }

    [Required, MaxLength(120)]
    public string OriginName { get; set; } = string.Empty;

    [Required, MaxLength(120)]
    public string DestinationName { get; set; } = string.Empty;

    public double WeightKg { get; set; }

    [Required, MaxLength(32)]
    public string Status { get; set; } = "Pending"; // Pending | InTransit | Delayed | Delivered

    public DateTime EstimatedDeliveryUtc { get; set; } = DateTime.UtcNow.AddDays(3);

    [MaxLength(160)]
    public string? CustomerAvailability { get; set; }

    public DateTime? RescheduleRequestedUtc { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<ShipmentLeg> Legs { get; set; } = new List<ShipmentLeg>();
    public ICollection<DelayPrediction> DelayPredictions { get; set; } = new List<DelayPrediction>();
    public ICollection<NotificationLog> Notifications { get; set; } = new List<NotificationLog>();
}

public class ShipmentLeg
{
    public int Id { get; set; }

    public int ShipmentId { get; set; }
    public Shipment? Shipment { get; set; }

    public int LegOrder { get; set; }

    public int TransportId { get; set; }
    public Transport? Transport { get; set; }

    [MaxLength(120)]
    public string OriginName { get; set; } = string.Empty;
    public double OriginLat { get; set; }
    public double OriginLng { get; set; }

    [MaxLength(120)]
    public string DestName { get; set; } = string.Empty;
    public double DestLat { get; set; }
    public double DestLng { get; set; }

    [Required]
    public string RoutePolylineJson { get; set; } = "[]";

    public string? AlternativeRouteJson { get; set; }

    [Required, MaxLength(32)]
    public string Status { get; set; } = "Pending"; // Pending | EnRoute | Delayed | Completed

    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}

public class DelayPrediction
{
    public int Id { get; set; }

    public int ShipmentId { get; set; }
    public Shipment? Shipment { get; set; }

    public int TransportId { get; set; }
    public Transport? Transport { get; set; }

    public double DelayRiskPercent { get; set; }

    [Required, MaxLength(32)]
    public string PredictedStatus { get; set; } = "OnTime"; // OnTime | AtRisk | Delayed

    public DateTime UpdatedEtaUtc { get; set; }

    [Required]
    public string ReasonsJson { get; set; } = "[]";

    [Required]
    public string RecommendedActionsJson { get; set; } = "[]";

    public DateTime CalculatedAt { get; set; } = DateTime.UtcNow;
}

public class ChaosZone
{
    public int Id { get; set; }

    [Required, MaxLength(32)]
    public string Type { get; set; } = "Storm"; // Storm | TrafficJam

    public double CenterLat { get; set; }
    public double CenterLng { get; set; }
    public double RadiusKm { get; set; } = 150;
    public double Severity { get; set; } = 0.75; // 0.1 - 1.0
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class NotificationLog
{
    public int Id { get; set; }

    public int UserId { get; set; }
    public User? User { get; set; }

    public int? ShipmentId { get; set; }
    public Shipment? Shipment { get; set; }

    [Required, MaxLength(24)]
    public string Channel { get; set; } = "InApp"; // Email | SMS | InApp

    [Required, MaxLength(32)]
    public string EventType { get; set; } = "Dispatched"; // Dispatched | Delayed | Delivered | Rescheduled | PasswordReset

    [Required, MaxLength(600)]
    public string Message { get; set; } = string.Empty;

    public DateTime SentAt { get; set; } = DateTime.UtcNow;
    public bool IsRead { get; set; }
}

public class RouteCorridor
{
    public int Id { get; set; }

    [Required, MaxLength(120)]
    public string Name { get; set; } = string.Empty;

    [Required, MaxLength(24)]
    public string Mode { get; set; } = "Truck"; // Truck | Ship | Flight

    [Required, MaxLength(80)]
    public string OriginHub { get; set; } = string.Empty;

    [Required, MaxLength(80)]
    public string DestHub { get; set; } = string.Empty;

    [Required]
    public string WaypointsJson { get; set; } = "[]";
}

public class CachedRoute
{
    public int Id { get; set; }

    [Required, MaxLength(180)]
    public string RouteKey { get; set; } = string.Empty;

    [Required, MaxLength(24)]
    public string Mode { get; set; } = "Truck";

    [Required, MaxLength(140)]
    public string OriginName { get; set; } = string.Empty;

    [Required, MaxLength(140)]
    public string DestName { get; set; } = string.Empty;

    public double OriginLat { get; set; }
    public double OriginLng { get; set; }
    public double DestLat { get; set; }
    public double DestLng { get; set; }
    public double DistanceKm { get; set; }
    public bool IsVerifiedOsrm { get; set; }

    [Required]
    public string PolylineJson { get; set; } = "[]";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
