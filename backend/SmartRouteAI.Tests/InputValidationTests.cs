using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using SmartRouteAI.Api.Models;
using SmartRouteAI.Api.Services;

namespace SmartRouteAI.Tests;

public class InputValidationUnitTests
{
    private static IList<ValidationResult> ValidateDto(object dto)
    {
        var results = new List<ValidationResult>();
        var type = dto.GetType();
        var ctor = type.GetConstructors().FirstOrDefault();
        if (ctor is not null)
        {
            foreach (var param in ctor.GetParameters())
            {
                var prop = type.GetProperty(param.Name!);
                if (prop is null) continue;
                var value = prop.GetValue(dto);
                var attrs = param.GetCustomAttributes(typeof(ValidationAttribute), inherit: true)
                    .Cast<ValidationAttribute>()
                    .ToList();
                if (attrs.Count == 0) continue;
                var ctx = new ValidationContext(dto) { MemberName = param.Name, DisplayName = param.Name! };
                Validator.TryValidateValue(value!, ctx, results, attrs);
            }
        }
        return results;
    }

    [Fact]
    public void PasswordValidation_RejectsWeakOrWhitespacePasswords()
    {
        Assert.False(InputValidation.IsValidPassword("", out _));
        Assert.False(InputValidation.IsValidPassword("      ", out _));
        Assert.False(InputValidation.IsValidPassword("abc12", out _));
        Assert.False(InputValidation.IsValidPassword("abcdef", out _));
        Assert.False(InputValidation.IsValidPassword("123456", out _));
        Assert.False(InputValidation.IsValidPassword(" Demo12", out _));
        Assert.True(InputValidation.IsValidPassword("Demo@1234", out _));
        Assert.True(InputValidation.IsValidPassword("pass12", out _));
    }

    [Fact]
    public void TrackingIdAndCallsignValidation_EnforceFormatRules()
    {
        Assert.True(InputValidation.IsValidTrackingId("SR-2026-8841"));
        Assert.False(InputValidation.IsValidTrackingId(""));
        Assert.False(InputValidation.IsValidTrackingId("AB"));
        Assert.False(InputValidation.IsValidTrackingId("SR 2026!"));

        Assert.True(InputValidation.IsValidCallsign("TRK-UPS-01"));
        Assert.False(InputValidation.IsValidCallsign("X"));
        Assert.False(InputValidation.IsValidCallsign("TRK 01!"));
    }

    [Fact]
    public void DtoDataAnnotations_CatchInvalidInputs()
    {
        var badRegister = new RegisterRequest(" ", "not-an-email", "weak", "Admin");
        var regErrors = ValidateDto(badRegister);
        Assert.True(regErrors.Count >= 3);

        var badTransport = new TransportUpsertRequest("X", "R", "Spaceship", 0, 95, 190, -10, 0, "Exploded");
        var trErrors = ValidateDto(badTransport);
        Assert.True(trErrors.Count >= 5);

        var badPredict = new PredictDelayRequest(null, null, "Teleport", -5, 1.5, -0.2, 0, 29, -1, 90);
        var predErrors = ValidateDto(badPredict);
        Assert.True(predErrors.Count >= 6);
    }
}

public class InputValidationIntegrationTests : IClassFixture<SmartRouteWebFactory>
{
    private readonly HttpClient _client;

    public InputValidationIntegrationTests(SmartRouteWebFactory factory)
    {
        _client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = true
        });
    }

    private async Task<string> AuthenticateAsAsync(string email, string password)
    {
        var resp = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        resp.EnsureSuccessStatusCode();
        var auth = await resp.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(auth);
        return auth!.AccessToken;
    }

    private static async Task AssertBadRequestWithMessageAsync(HttpResponseMessage resp)
    {
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        var body = await resp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.TryGetProperty("message", out var msgProp));
        Assert.False(string.IsNullOrWhiteSpace(msgProp.GetString()));
    }

    [Fact]
    public async Task RegisterAndResetPassword_RejectInvalidUserInputs()
    {
        // Admin role escalation attempt on public register
        var adminReg = await _client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest("Hacker User", "hacker@example.com", "Pass1234", "Admin"));
        await AssertBadRequestWithMessageAsync(adminReg);

        // Invalid email + weak password + blank name
        var badReg = await _client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest("   ", "bad-email", "123456", "Customer"));
        await AssertBadRequestWithMessageAsync(badReg);

        // Valid registration succeeds
        var uniqueEmail = $"valid_{Guid.NewGuid():N}@example.com";
        var goodReg = await _client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest("Valid Customer", uniqueEmail, "ValidPass1", "Customer"));
        Assert.Equal(HttpStatusCode.OK, goodReg.StatusCode);

        // Reset password rejects weak password or short token
        var badReset = await _client.PostAsJsonAsync("/api/auth/reset-password",
            new ResetPasswordRequest("short", "weak"));
        await AssertBadRequestWithMessageAsync(badReset);
    }

    [Fact]
    public async Task TrackingAndCustomerPreferences_RejectMalformedOrPastInputs()
    {
        var badPublicTrack = await _client.GetAsync("/api/shipment/public/!bad!");
        await AssertBadRequestWithMessageAsync(badPublicTrack);

        var token = await AuthenticateAsAsync("customer@smartroute.ai", "Demo@1234");
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var badAuthTrack = await _client.GetAsync("/api/shipment/track/X");
        await AssertBadRequestWithMessageAsync(badAuthTrack);

        var shipments = await _client.GetFromJsonAsync<List<ShipmentDto>>("/api/shipment");
        Assert.NotNull(shipments);
        Assert.NotEmpty(shipments!);
        var shipmentId = shipments[0].Id;

        var badAvail = await _client.PostAsJsonAsync($"/api/shipment/{shipmentId}/availability",
            new AvailabilityRequest("   "));
        await AssertBadRequestWithMessageAsync(badAvail);

        var pastReschedule = await _client.PostAsJsonAsync($"/api/shipment/{shipmentId}/reschedule",
            new RescheduleRequest(DateTime.UtcNow.AddDays(-2), "Past date"));
        await AssertBadRequestWithMessageAsync(pastReschedule);

        var farFutureReschedule = await _client.PostAsJsonAsync($"/api/shipment/{shipmentId}/reschedule",
            new RescheduleRequest(DateTime.UtcNow.AddDays(365), "Too far"));
        await AssertBadRequestWithMessageAsync(farFutureReschedule);

        var validReschedule = await _client.PostAsJsonAsync($"/api/shipment/{shipmentId}/reschedule",
            new RescheduleRequest(DateTime.UtcNow.AddDays(3), "Weekdays 10:00 - 14:00"));
        Assert.Equal(HttpStatusCode.OK, validReschedule.StatusCode);
    }

    [Fact]
    public async Task AdminSimulationAndCrud_RejectInvalidInputs()
    {
        var token = await AuthenticateAsAsync("admin@smartroute.ai", "Demo@1234");
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Simulation speed & chaos zone validation
        var badSpeed = await _client.PostAsJsonAsync("/api/simulation/speed", new SimulationSpeedRequest(99));
        await AssertBadRequestWithMessageAsync(badSpeed);

        var badChaosType = await _client.PostAsJsonAsync("/api/simulation/chaos-zone",
            new CreateChaosZoneRequest("Volcano", 20.0, 30.0, 200, 0.8));
        await AssertBadRequestWithMessageAsync(badChaosType);

        var badChaosCoords = await _client.PostAsJsonAsync("/api/simulation/chaos-zone",
            new CreateChaosZoneRequest("Storm", 120.0, 30.0, 200, 0.8));
        await AssertBadRequestWithMessageAsync(badChaosCoords);

        // Driver CRUD validation
        var badDriver = await _client.PostAsJsonAsync("/api/admin/drivers",
            new DriverUpsertRequest("Jane", "not-an-email", null, "Astronaut", "LC", -2, 8.0, "OnDuty"));
        await AssertBadRequestWithMessageAsync(badDriver);

        // Transport CRUD validation
        var badTransport = await _client.PostAsJsonAsync("/api/admin/transports",
            new TransportUpsertRequest("TRK-BAD", "REG-1", "Hovercraft", 1, 95.0, 0.0, -50.0, 0, "Idle"));
        await AssertBadRequestWithMessageAsync(badTransport);

        // Shipment creation & status validation
        var badShipmentWeight = await _client.PostAsJsonAsync("/api/shipment",
            new CreateShipmentRequest(1, "Newark", "Chicago", -10,
                [new CreateShipmentLegInput(1, "Newark", 40.68, -74.15, "Chicago", 41.87, -87.62)]));
        await AssertBadRequestWithMessageAsync(badShipmentWeight);

        var sameEndpointLeg = await _client.PostAsJsonAsync("/api/shipment",
            new CreateShipmentRequest(1, "Newark", "Newark", 50,
                [new CreateShipmentLegInput(1, "Newark", 40.684, -74.151, "Newark", 40.684, -74.151)]));
        await AssertBadRequestWithMessageAsync(sameEndpointLeg);

        var shipments = await _client.GetFromJsonAsync<List<ShipmentDto>>("/api/shipment");
        Assert.NotNull(shipments);
        var badStatus = await _client.PatchAsJsonAsync($"/api/shipment/{shipments![0].Id}/status",
            new UpdateShipmentStatusRequest("Teleported"));
        await AssertBadRequestWithMessageAsync(badStatus);

        // Route optimizer & ML prediction validation
        var badOptimize = await _client.PostAsJsonAsync("/api/routeoptimization/optimize",
            new RouteOptimizeRequest("Submarine", new WaypointInput("Origin", 40.0, -74.0), []));
        await AssertBadRequestWithMessageAsync(badOptimize);

        var badPredict = await _client.PostAsJsonAsync("/api/delayprediction/predict",
            new PredictDelayRequest(null, null, "Truck", -10, 2.0, 0.5, 100, 12, 1, 5));
        await AssertBadRequestWithMessageAsync(badPredict);
    }

    [Fact]
    public async Task DriverShiftAndIncident_RejectInvalidInputs()
    {
        var token = await AuthenticateAsAsync("driver@smartroute.ai", "Demo@1234");
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var partialCoords = await _client.PostAsJsonAsync("/api/driver/shift/start",
            new DriverShiftStartRequest("Truck", "TRK-TST-99", null, "Custom", 40.7, null, "Dest", null, null, null));
        await AssertBadRequestWithMessageAsync(partialCoords);

        var sameHubShift = await _client.PostAsJsonAsync("/api/driver/shift/start",
            new DriverShiftStartRequest("Truck", "TRK-TST-99", null, "Newark Port, NJ", null, null, "Newark Port, NJ", null, null, null));
        await AssertBadRequestWithMessageAsync(sameHubShift);

        var badIncidentType = await _client.PostAsJsonAsync("/api/driver/incident",
            new DriverIncidentRequest(1, "Meteor", 0.8, 100));
        await AssertBadRequestWithMessageAsync(badIncidentType);
    }

    [Fact]
    public async Task CustomCustomerDelivery_LogsEmailNotificationOnDelayPrediction()
    {
        var token = await AuthenticateAsAsync("99230041158@klu.ac.in", "Demo@1234");
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var shipments = await _client.GetFromJsonAsync<List<ShipmentDto>>("/api/shipment");
        Assert.NotNull(shipments);
        var target = Assert.Single(shipments!, s => s.TrackingId == "SR-2026-9923");
        Assert.Equal("99230041158@klu.ac.in", target.CustomerEmail);
        Assert.NotEmpty(target.Legs);

        var activeLeg = target.Legs[0];
        var predictResp = await _client.PostAsJsonAsync("/api/delayprediction/predict",
            new PredictDelayRequest(
                ShipmentId: target.Id,
                TransportId: activeLeg.TransportId,
                TransportType: activeLeg.TransportType,
                DistanceKm: 1200,
                TrafficOrCongestionIndex: 0.92,
                WeatherSeverity: 0.88,
                CargoWeightKg: target.WeightKg,
                TimeOfDayHour: 18,
                StopsRemaining: 5,
                OperatorExperienceYears: 1));
        Assert.Equal(HttpStatusCode.OK, predictResp.StatusCode);

        var pred = await predictResp.Content.ReadFromJsonAsync<DelayPredictionDto>();
        Assert.NotNull(pred);
        Assert.Contains(pred!.PredictedStatus, new[] { "AtRisk", "Delayed" });

        var notifs = await _client.GetFromJsonAsync<List<NotificationDto>>($"/api/notification/shipment/{target.Id}");
        Assert.NotNull(notifs);
        Assert.Contains(notifs!, n => n.Channel == "Email" && n.EventType == "Delayed" && n.Message.Contains("SR-2026-9923"));
    }
}
