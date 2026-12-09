using System.Globalization;
using Microsoft.ML;
using Microsoft.ML.Data;
using SmartRouteAI.Api.Models;
using SmartRouteAI.Api.Services;

namespace SmartRouteAI.Api.ML;

public class DelayModelInput
{
    [LoadColumn(0)] public string TransportType { get; set; } = "Truck";
    [LoadColumn(1)] public float DistanceKm { get; set; }
    [LoadColumn(2)] public float TrafficOrCongestionIndex { get; set; }
    [LoadColumn(3)] public float WeatherSeverity { get; set; }
    [LoadColumn(4)] public float CargoWeightKg { get; set; }
    [LoadColumn(5)] public float TimeOfDayHour { get; set; }
    [LoadColumn(6)] public float StopsRemaining { get; set; }
    [LoadColumn(7)] public float OperatorExperienceYears { get; set; }
    [LoadColumn(8), ColumnName("Label")] public float DelayRiskPercent { get; set; }
}

public class DelayModelOutput
{
    [ColumnName("Score")] public float PredictedDelayRiskPercent { get; set; }
}

public interface IDelayPredictionService
{
    DelayPredictionDto Predict(PredictDelayRequest request);
}

public class DelayPredictionService : IDelayPredictionService
{
    private readonly string _mlDir;
    private readonly string _csvPath;
    private readonly string _modelPath;
    private readonly ILogger<DelayPredictionService> _logger;
    private readonly object _lock = new();
    private readonly MLContext _mlContext = new(seed: 42);
    private PredictionEngine<DelayModelInput, DelayModelOutput>? _engine;

    public DelayPredictionService(IWebHostEnvironment env, ILogger<DelayPredictionService> logger)
    {
        _logger = logger;
        _mlDir = Path.Combine(env.ContentRootPath, "ML");
        _csvPath = Path.Combine(_mlDir, "logistics_training_data.csv");
        _modelPath = Path.Combine(_mlDir, "delay_model.zip");
        EnsureModelReady();
    }

    private void EnsureModelReady()
    {
        Directory.CreateDirectory(_mlDir);

        if (!File.Exists(_csvPath))
        {
            GenerateTrainingCsv(_csvPath);
        }

        ITransformer model;
        if (File.Exists(_modelPath))
        {
            model = _mlContext.Model.Load(_modelPath, out _);
            _logger.LogInformation("Loaded existing ML.NET delay prediction model from {Path}", _modelPath);
        }
        else
        {
            _logger.LogInformation("Training ML.NET FastTree delay model from {CsvPath}...", _csvPath);
            var data = _mlContext.Data.LoadFromTextFile<DelayModelInput>(
                _csvPath,
                hasHeader: true,
                separatorChar: ',');

            var pipeline = _mlContext.Transforms.Categorical.OneHotEncoding(
                    outputColumnName: "TransportTypeEncoded",
                    inputColumnName: nameof(DelayModelInput.TransportType))
                .Append(_mlContext.Transforms.Concatenate(
                    "Features",
                    "TransportTypeEncoded",
                    nameof(DelayModelInput.DistanceKm),
                    nameof(DelayModelInput.TrafficOrCongestionIndex),
                    nameof(DelayModelInput.WeatherSeverity),
                    nameof(DelayModelInput.CargoWeightKg),
                    nameof(DelayModelInput.TimeOfDayHour),
                    nameof(DelayModelInput.StopsRemaining),
                    nameof(DelayModelInput.OperatorExperienceYears)))
                .Append(_mlContext.Regression.Trainers.FastTree(
                    labelColumnName: "Label",
                    featureColumnName: "Features",
                    numberOfTrees: 80,
                    numberOfLeaves: 20,
                    learningRate: 0.15));

            model = pipeline.Fit(data);
            _mlContext.Model.Save(model, data.Schema, _modelPath);
            _logger.LogInformation("Saved trained ML.NET delay model to {Path}", _modelPath);
        }

        _engine = _mlContext.Model.CreatePredictionEngine<DelayModelInput, DelayModelOutput>(model);
    }

    public DelayPredictionDto Predict(PredictDelayRequest req)
    {
        var modeDef = TransportModeCatalog.Resolve(req.TransportType);
        var input = new DelayModelInput
        {
            TransportType = modeDef.Key,
            DistanceKm = (float)Math.Max(1, req.DistanceKm),
            TrafficOrCongestionIndex = (float)Math.Clamp(req.TrafficOrCongestionIndex, 0, 1),
            WeatherSeverity = (float)Math.Clamp(req.WeatherSeverity, 0, 1),
            CargoWeightKg = (float)Math.Max(1, req.CargoWeightKg),
            TimeOfDayHour = Math.Clamp(req.TimeOfDayHour, 0, 23),
            StopsRemaining = Math.Max(0, req.StopsRemaining),
            OperatorExperienceYears = Math.Max(0, req.OperatorExperienceYears)
        };

        float rawScore;
        lock (_lock)
        {
            rawScore = _engine!.Predict(input).PredictedDelayRiskPercent;
        }

        var risk = Math.Round(Math.Clamp(rawScore, 2.0, 99.0), 1);
        var predictedStatus = risk >= 65 ? "Delayed" : risk >= 35 ? "AtRisk" : "OnTime";

        var baseSpeed = modeDef.DefaultSpeedKmh;
        var baseHours = input.DistanceKm / baseSpeed;
        var delayMultiplier = 1.0 + (risk / 100.0) * 0.55;
        var updatedEta = DateTime.UtcNow.AddHours(baseHours * delayMultiplier + input.StopsRemaining * 0.45);

        var (reasons, actions) = BuildExplainability(input, modeDef, risk);

        return new DelayPredictionDto(
            Id: 0,
            ShipmentId: req.ShipmentId ?? 0,
            TransportId: req.TransportId ?? 0,
            DelayRiskPercent: risk,
            PredictedStatus: predictedStatus,
            UpdatedEtaUtc: updatedEta,
            Reasons: reasons,
            RecommendedActions: actions,
            CalculatedAt: DateTime.UtcNow);
    }

    private static (List<string> Reasons, List<string> Actions) BuildExplainability(DelayModelInput input, TransportModeDefinition modeDef, double risk)
    {
        var reasons = new List<string>();
        var actions = new List<string>();

        if (input.WeatherSeverity >= 0.55f)
        {
            reasons.Add(modeDef.IsAerial || modeDef.IsMaritime
                ? $"Severe {modeDef.Key.ToLowerInvariant()} corridor storm cell ({input.WeatherSeverity:P0})"
                : $"Adverse surface weather severity ({input.WeatherSeverity:P0})");
            actions.Add(modeDef.IsAerial
                ? "Request ATC jet-stream altitude deviation or alternate airway"
                : "Activate weather-avoidance corridor & notify consignee");
        }

        if (input.TrafficOrCongestionIndex >= 0.50f)
        {
            reasons.Add(modeDef.IsMaritime
                ? $"Elevated port / canal congestion index ({input.TrafficOrCongestionIndex:P0})"
                : modeDef.IsAerial
                    ? $"Terminal airspace holding congestion ({input.TrafficOrCongestionIndex:P0})"
                    : $"Elevated {modeDef.Key.ToLowerInvariant()} corridor bottleneck ({input.TrafficOrCongestionIndex:P0})");
            actions.Add(modeDef.RoutingEngine == "OSRM"
                ? "Switch to OSRM alternative bypass polyline"
                : "Pre-allocate priority unloading slot at destination hub");
        }

        if (input.StopsRemaining >= 4)
        {
            reasons.Add($"High remaining stop count ({input.StopsRemaining} stops)");
            actions.Add("Re-sequence remaining stops via 2-Opt TSP optimizer");
        }

        if (input.CargoWeightKg >= 1500)
        {
            reasons.Add($"Heavy freight load ({input.CargoWeightKg:F0} kg) reducing climb/grade velocity");
        }

        if (input.OperatorExperienceYears <= 2)
        {
            reasons.Add($"Low operator corridor tenure ({input.OperatorExperienceYears} yrs)");
        }

        if (reasons.Count == 0)
        {
            reasons.Add("Nominal traffic, weather, and operator telemetry across corridor");
            actions.Add(risk >= 35
                ? "Monitor telemetry ticks every 2 minutes for congestion drift"
                : "Maintain current optimal corridor — no intervention needed");
        }
        else if (actions.Count == 0)
        {
            actions.Add("Send automated delay advisory to customer & dispatch hub");
        }

        return (reasons, actions);
    }

    private static void GenerateTrainingCsv(string csvPath)
    {
        var rng = new Random(42);
        var modes = TransportModeCatalog.All;
        using var writer = new StreamWriter(csvPath);
        writer.WriteLine("TransportType,DistanceKm,TrafficOrCongestionIndex,WeatherSeverity,CargoWeightKg,TimeOfDayHour,StopsRemaining,OperatorExperienceYears,DelayRiskPercent");

        for (var i = 0; i < 3000; i++)
        {
            var modeDef = modes[i % modes.Count];
            var maxDist = Math.Max(300, (int)(modeDef.TypicalRouteKm * 4));
            var minDist = Math.Max(30, (int)(modeDef.TypicalRouteKm * 0.15));
            var distance = rng.Next(minDist, maxDist);
            var traffic = Math.Round(rng.NextDouble(), 3);
            var weather = Math.Round(rng.NextDouble(), 3);
            var weight = rng.Next(50, 3500);
            var hour = rng.Next(0, 24);
            var stops = modeDef.Key == "Truck" ? rng.Next(1, 10) : rng.Next(1, 4);
            var exp = rng.Next(1, 22);

            var peakPenalty = (hour is >= 8 and <= 10 or >= 17 and <= 19) && modeDef.RoutingEngine == "OSRM" ? 11.0 : 0.0;
            var modeBase = modeDef.MlBaseRiskPenalty;

            var risk = modeBase
                + traffic * (modeDef.RoutingEngine == "OSRM" ? 38.0 : 28.0)
                + weather * (modeDef.IsAerial ? 36.0 : 34.0)
                + Math.Min(12.0, distance / 1200.0)
                + Math.Min(8.0, weight / 600.0)
                + stops * 1.8
                + peakPenalty
                - exp * 0.55
                + (rng.NextDouble() * 6.0 - 3.0);

            risk = Math.Clamp(Math.Round(risk, 2), 2.0, 99.0);

            writer.WriteLine(string.Format(
                CultureInfo.InvariantCulture,
                "{0},{1},{2},{3},{4},{5},{6},{7},{8}",
                modeDef.Key, distance, traffic, weather, weight, hour, stops, exp, risk));
        }
    }
}
