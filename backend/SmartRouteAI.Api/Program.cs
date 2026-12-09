using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using SmartRouteAI.Api.Data;
using SmartRouteAI.Api.Hubs;
using SmartRouteAI.Api.ML;
using SmartRouteAI.Api.Services;

// Load local .env file if present (for Linux dotnet run convenience)
var envCandidates = new[]
{
    Path.Combine(Directory.GetCurrentDirectory(), ".env"),
    Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "..", ".env"))
};
foreach (var envFile in envCandidates)
{
    if (!File.Exists(envFile)) continue;
    foreach (var rawLine in File.ReadAllLines(envFile))
    {
        var line = rawLine.Trim();
        if (string.IsNullOrEmpty(line) || line.StartsWith('#')) continue;
        var sep = line.IndexOf('=');
        if (sep <= 0) continue;
        var key = line[..sep].Trim();
        var value = line[(sep + 1)..].Trim();
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
        {
            Environment.SetEnvironmentVariable(key, value);
        }
    }
    break;
}

var builder = WebApplication.CreateBuilder(args);

var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
    ?? builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Server=localhost,1433;Database=SmartRouteAI;User Id=sa;Password=SmartRoute!2026Strong;TrustServerCertificate=True;MultipleActiveResultSets=true";

bool useSqlite = connectionString.Contains("Data Source=", StringComparison.OrdinalIgnoreCase) ||
                 connectionString.Contains("Filename=", StringComparison.OrdinalIgnoreCase);

if (!useSqlite)
{
    try
    {
        var uriBuilder = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connectionString);
        var dataSource = uriBuilder.DataSource;
        var parts = dataSource.Split(',');
        var host = parts[0].Trim();
        var port = parts.Length > 1 && int.TryParse(parts[1], out var p) ? p : 1433;

        using var client = new System.Net.Sockets.TcpClient();
        var connectTask = client.ConnectAsync(host, port);
        if (!connectTask.Wait(1200))
        {
            useSqlite = true;
        }
    }
    catch
    {
        useSqlite = true;
    }
}

if (useSqlite)
{
    var sqliteConn = connectionString.Contains("Data Source=", StringComparison.OrdinalIgnoreCase)
        ? connectionString
        : "Data Source=smartroute.db";
    builder.Services.AddDbContext<AppDbContext>(options =>
        options.UseSqlite(sqliteConn));
    Console.WriteLine("[Database] SQL Server is not reachable or SQLite selected; using SQLite (smartroute.db).");
}
else
{
    builder.Services.AddDbContext<AppDbContext>(options =>
        options.UseSqlServer(connectionString));
    Console.WriteLine("[Database] Connected to SQL Server.");
}

var jwtSecret = Environment.GetEnvironmentVariable("JWT_SECRET")
    ?? builder.Configuration["Jwt:Secret"]
    ?? "SmartRouteAI_SuperSecret_Signing_Key_2026_ChangeInProd!";
var jwtIssuer = Environment.GetEnvironmentVariable("JWT_ISSUER") ?? builder.Configuration["Jwt:Issuer"] ?? "SmartRouteAI";
var jwtAudience = Environment.GetEnvironmentVariable("JWT_AUDIENCE") ?? builder.Configuration["Jwt:Audience"] ?? "SmartRouteAI.Client";

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret)),
            ClockSkew = TimeSpan.FromSeconds(30)
        };

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs/tracking"))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddControllers()
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            var errors = context.ModelState
                .Where(kv => kv.Value?.Errors.Count > 0)
                .ToDictionary(
                    kv => kv.Key,
                    kv => kv.Value!.Errors
                        .Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage) ? "Invalid input value." : e.ErrorMessage)
                        .ToArray());

            var firstMessage = errors.Values.SelectMany(v => v).FirstOrDefault()
                ?? "One or more validation errors occurred.";

            return new Microsoft.AspNetCore.Mvc.BadRequestObjectResult(new
            {
                message = firstMessage,
                errors
            });
        };
    });
builder.Services.AddSignalR(o =>
{
    o.MaximumReceiveMessageSize = 2 * 1024 * 1024;
});
builder.Services.AddOpenApi();

var rawFrontendUrls = Environment.GetEnvironmentVariable("FRONTEND_URL") ?? builder.Configuration["FrontendUrl"] ?? "http://localhost:5173";
var allowedOrigins = rawFrontendUrls
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    .Select(u => u.TrimEnd('/'))
    .ToHashSet(StringComparer.OrdinalIgnoreCase);

var renderExternalUrl = Environment.GetEnvironmentVariable("RENDER_EXTERNAL_URL");
if (!string.IsNullOrWhiteSpace(renderExternalUrl))
{
    allowedOrigins.Add(renderExternalUrl.Trim().TrimEnd('/'));
}

builder.Services.AddCors(options =>
{
    options.AddPolicy("FrontendPolicy", policy =>
    {
        policy.SetIsOriginAllowed(origin =>
              {
                  if (string.IsNullOrWhiteSpace(origin)) return false;
                  if (allowedOrigins.Contains(origin.TrimEnd('/'))) return true;
                  if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri)) return false;
                  return uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                      || uri.Host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase)
                      || uri.Scheme.Equals("capacitor", StringComparison.OrdinalIgnoreCase)
                      || uri.Scheme.Equals("ionic", StringComparison.OrdinalIgnoreCase);
              })
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

// Domain Services
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IEmailService, EmailService>();
builder.Services.AddScoped<ISmsService, SmsService>();
builder.Services.AddHttpClient<IRouteOptimizationService, RouteOptimizationService>(client =>
{
    client.DefaultRequestHeaders.UserAgent.ParseAdd("SmartRouteAI/1.0");
});
builder.Services.AddHttpClient("osrm", client =>
{
    client.DefaultRequestHeaders.UserAgent.ParseAdd("SmartRouteAI/1.0");
});
builder.Services.AddSingleton<IDelayPredictionService, DelayPredictionService>();
builder.Services.AddSingleton<OsrmRouteQueueService>();
builder.Services.AddSingleton<IOsrmRouteQueue>(sp => sp.GetRequiredService<OsrmRouteQueueService>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<OsrmRouteQueueService>());
builder.Services.AddSingleton<TransportSimulationService>();
builder.Services.AddSingleton<ISimulationCoordinator>(sp => sp.GetRequiredService<TransportSimulationService>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<TransportSimulationService>());

var app = builder.Build();

// Auto-migrate / create schema & seed data on startup
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    if (db.Database.IsRelational())
    {
        for (var attempt = 1; attempt <= 5; attempt++)
        {
            try
            {
                if (db.Database.IsSqlite())
                {
                    await db.Database.EnsureCreatedAsync();
                }
                else
                {
                    var pending = await db.Database.GetPendingMigrationsAsync();
                    if (pending.Any())
                    {
                        await db.Database.MigrateAsync();
                    }
                    else
                    {
                        await db.Database.EnsureCreatedAsync();
                    }
                }

                // Ensure CachedRoutes lookup table exists even on previously initialized databases
                if (db.Database.IsSqlServer())
                {
                    await db.Database.ExecuteSqlRawAsync("""
                        IF OBJECT_ID(N'[dbo].[CachedRoutes]', N'U') IS NULL
                        BEGIN
                            CREATE TABLE [dbo].[CachedRoutes](
                                [Id] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                                [RouteKey] NVARCHAR(180) NOT NULL,
                                [Mode] NVARCHAR(24) NOT NULL,
                                [OriginName] NVARCHAR(140) NOT NULL,
                                [DestName] NVARCHAR(140) NOT NULL,
                                [OriginLat] FLOAT NOT NULL,
                                [OriginLng] FLOAT NOT NULL,
                                [DestLat] FLOAT NOT NULL,
                                [DestLng] FLOAT NOT NULL,
                                [DistanceKm] FLOAT NOT NULL,
                                [IsVerifiedOsrm] BIT NOT NULL,
                                [PolylineJson] NVARCHAR(MAX) NOT NULL,
                                [CreatedAt] DATETIME2 NOT NULL
                            );
                            CREATE UNIQUE INDEX [IX_CachedRoutes_RouteKey] ON [dbo].[CachedRoutes]([RouteKey]);
                        END
                        """);
                }
                else if (db.Database.IsSqlite())
                {
                    await db.Database.ExecuteSqlRawAsync("""
                        CREATE TABLE IF NOT EXISTS "CachedRoutes"(
                            "Id" INTEGER PRIMARY KEY AUTOINCREMENT,
                            "RouteKey" TEXT NOT NULL UNIQUE,
                            "Mode" TEXT NOT NULL,
                            "OriginName" TEXT NOT NULL,
                            "DestName" TEXT NOT NULL,
                            "OriginLat" REAL NOT NULL,
                            "OriginLng" REAL NOT NULL,
                            "DestLat" REAL NOT NULL,
                            "DestLng" REAL NOT NULL,
                            "DistanceKm" REAL NOT NULL,
                            "IsVerifiedOsrm" INTEGER NOT NULL,
                            "PolylineJson" TEXT NOT NULL,
                            "CreatedAt" TEXT NOT NULL
                        );
                        """);
                }
                break;
            }
            catch (Exception ex) when (attempt < 5)
            {
                logger.LogWarning(ex, "Waiting for SQL Server 2025 to accept connections (attempt {Attempt}/5)...", attempt);
                await Task.Delay(TimeSpan.FromSeconds(2));
            }
        }
    }
    else
    {
        await db.Database.EnsureCreatedAsync();
    }

    await SeedData.InitializeAsync(db, logger);

    if (db.Database.IsRelational())
    {
        var routeOptimizer = scope.ServiceProvider.GetRequiredService<IRouteOptimizationService>();
        await SeedData.EnsureRealRoutesAsync(db, routeOptimizer, logger);
    }
}

var hasBundledSpa = !string.IsNullOrEmpty(app.Environment.WebRootPath)
    && File.Exists(Path.Combine(app.Environment.WebRootPath, "index.html"));

if (hasBundledSpa)
{
    app.UseDefaultFiles();
    app.UseStaticFiles();
}

app.UseCors("FrontendPolicy");
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/api/health", () => Results.Ok(new { status = "healthy", service = "SmartRouteAI.Api", utc = DateTime.UtcNow }));
app.MapOpenApi("/openapi/v1.json");
app.MapGet("/api/docs", () => Results.Content("""
<!doctype html>
<html>
  <head>
    <title>SmartRoute AI — API Reference</title>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1" />
  </head>
  <body>
    <script id="api-reference" data-url="/openapi/v1.json"></script>
    <script src="https://cdn.jsdelivr.net/npm/@scalar/api-reference"></script>
  </body>
</html>
""", "text/html"));
app.MapControllers();
app.MapHub<TrackingHub>("/hubs/tracking");

if (hasBundledSpa)
{
    app.MapFallbackToFile("index.html");
}

app.Run();

public partial class Program { }
