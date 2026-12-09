using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace SmartRouteAI.Api.Services;

public static partial class InputValidation
{
    public static readonly HashSet<string> PublicRegisterRoles = new(StringComparer.Ordinal)
    {
        "Customer",
        "Driver"
    };

    public static readonly HashSet<string> OperatorRoles = new(StringComparer.Ordinal)
    {
        "Driver",
        "Pilot",
        "Captain"
    };

    public static readonly HashSet<string> OperatorStatuses = new(StringComparer.Ordinal)
    {
        "OnDuty",
        "OffDuty",
        "InTransit",
        "Resting"
    };

    public static readonly HashSet<string> TransportStatuses = new(StringComparer.Ordinal)
    {
        "Idle",
        "Loading",
        "EnRoute",
        "Delayed",
        "Rerouting",
        "Arrived"
    };

    public static readonly HashSet<string> ShipmentStatuses = new(StringComparer.Ordinal)
    {
        "Pending",
        "InTransit",
        "EnRoute",
        "Delayed",
        "Completed",
        "Arrived",
        "Delivered"
    };

    public static readonly HashSet<string> ChaosZoneTypes = new(StringComparer.Ordinal)
    {
        "Storm",
        "TrafficJam"
    };

    public static bool IsValidPassword(string? password, out string? error)
    {
        if (string.IsNullOrWhiteSpace(password))
        {
            error = "Password is required and cannot be blank.";
            return false;
        }

        if (password.Length < 6 || password.Length > 100)
        {
            error = "Password must be between 6 and 100 characters.";
            return false;
        }

        if (password != password.Trim())
        {
            error = "Password cannot start or end with spaces.";
            return false;
        }

        var hasLetter = password.Any(char.IsLetter);
        var hasDigit = password.Any(char.IsDigit);
        if (!hasLetter || !hasDigit)
        {
            error = "Password must include at least one letter and one number.";
            return false;
        }

        error = null;
        return true;
    }

    public static bool IsValidTrackingId(string? trackingId)
    {
        if (string.IsNullOrWhiteSpace(trackingId)) return false;
        return TrackingIdRegex().IsMatch(trackingId.Trim());
    }

    public static bool IsValidCallsign(string? callsign)
    {
        if (string.IsNullOrWhiteSpace(callsign)) return false;
        return CallsignRegex().IsMatch(callsign.Trim());
    }

    [GeneratedRegex(@"^[A-Za-z0-9\-]{3,32}$")]
    private static partial Regex TrackingIdRegex();

    [GeneratedRegex(@"^[A-Za-z0-9\-_]{2,48}$")]
    private static partial Regex CallsignRegex();
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class NotBlankAttribute : ValidationAttribute
{
    public int MinLength { get; set; } = 1;
    public int MaxLength { get; set; } = int.MaxValue;

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        if (value is null) return ValidationResult.Success; // Let [Required] handle nulls
        if (value is not string s) return new ValidationResult($"{validationContext.DisplayName} must be text.");

        var trimmed = s.Trim();
        if (trimmed.Length == 0)
        {
            return new ValidationResult($"{validationContext.DisplayName} cannot be blank or whitespace.");
        }
        if (trimmed.Length < MinLength)
        {
            return new ValidationResult($"{validationContext.DisplayName} must be at least {MinLength} characters.");
        }
        if (trimmed.Length > MaxLength)
        {
            return new ValidationResult($"{validationContext.DisplayName} must be at most {MaxLength} characters.");
        }

        return ValidationResult.Success;
    }
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class StrongPasswordAttribute : ValidationAttribute
{
    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        if (value is null) return ValidationResult.Success; // Optional unless [Required] is also set
        if (value is string s && s.Length == 0) return ValidationResult.Success;

        return InputValidation.IsValidPassword(value as string, out var error)
            ? ValidationResult.Success
            : new ValidationResult(error ?? "Invalid password.");
    }
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class AllowedSetAttribute(params string[] allowedValues) : ValidationAttribute
{
    public bool AllowNullOrEmpty { get; set; }

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        if (value is null || (value is string s && string.IsNullOrWhiteSpace(s)))
        {
            return AllowNullOrEmpty
                ? ValidationResult.Success
                : new ValidationResult($"{validationContext.DisplayName} is required.");
        }

        var str = value.ToString()!.Trim();
        if (allowedValues.Contains(str, StringComparer.Ordinal))
        {
            return ValidationResult.Success;
        }

        return new ValidationResult(
            $"{validationContext.DisplayName} must be one of: {string.Join(", ", allowedValues)}.");
    }
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class ValidTransportModeAttribute : ValidationAttribute
{
    public bool AllowNullOrEmpty { get; set; }

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        if (value is null || (value is string s && string.IsNullOrWhiteSpace(s)))
        {
            return AllowNullOrEmpty
                ? ValidationResult.Success
                : new ValidationResult("Transport mode is required.");
        }

        var str = value.ToString()!.Trim();
        if (TransportModeCatalog.All.Any(m => m.Key.Equals(str, StringComparison.OrdinalIgnoreCase)))
        {
            return ValidationResult.Success;
        }

        var validModes = string.Join(", ", TransportModeCatalog.All.Select(m => m.Key));
        return new ValidationResult($"Invalid transport mode '{str}'. Valid modes: {validModes}.");
    }
}
