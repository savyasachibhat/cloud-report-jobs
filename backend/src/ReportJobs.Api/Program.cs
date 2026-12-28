using Azure.Storage.Blobs;
using Hangfire;
using ReportJobs.Api.Data;
using ReportJobs.Api.Jobs;
using ReportJobs.Api.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using Prometheus;

var builder = WebApplication.CreateBuilder(args);

// Hangfire's SQL Server storage connects and prepares its own schema as soon as it's configured
// below - unlike EF Core's DbContext, that isn't lazy, so it can't be swapped after the fact the
// same way earlier projects swap providers in a test factory's ConfigureServices. Branching on
// the environment here, once, is simpler than fighting that: the "Testing" environment (set by
// the integration test factory) gets fully in-memory EF Core + Hangfire storage, everything else
// gets the real SQL Server-backed versions.
var isTesting = builder.Environment.IsEnvironment("Testing");
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");

if (!isTesting)
{
    // Must happen before AddHangfire(...UseSqlServerStorage...) below - Hangfire connects and
    // installs its own schema as soon as it's configured, and LocalDB won't auto-create a
    // missing database for a plain connection (only a migration does). If the database doesn't
    // exist yet at that point, Hangfire's connection fails, and the SQL connection pool for that
    // connection string stays unhappy even after the database shows up moments later.
    try
    {
        using var bootstrapContext = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connectionString).Options);
        bootstrapContext.Database.Migrate();
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"Warning: could not migrate the database before startup: {ex.Message}");
    }
}

builder.Services.AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));

if (isTesting)
{
    var testDatabaseName = builder.Configuration["TestDatabaseName"] ?? Guid.NewGuid().ToString();
    builder.Services.AddDbContext<AppDbContext>(options => options.UseInMemoryDatabase(testDatabaseName));
}
else
{
    builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlServer(connectionString));
}

builder.Services.AddScoped<ReportProcessor>();

// Cloud portfolio Milestone 2: a Blob Storage connection string in config switches this from
// local-disk exports (the default - works with zero Azure setup) to real Blob Storage with
// signed-URL downloads. Nothing else in the app needs to know which one is active - see
// ReportsController's Export() endpoint, which only talks to IReportExportStorage.
builder.Services.Configure<ReportExportOptions>(builder.Configuration.GetSection(ReportExportOptions.SectionName));
var blobConnectionString = builder.Configuration["BlobStorage:ConnectionString"];
if (!string.IsNullOrEmpty(blobConnectionString))
{
    builder.Services.AddSingleton(new BlobServiceClient(blobConnectionString));
    builder.Services.AddScoped<IReportExportStorage, AzureBlobReportExportStorage>();
}
else
{
    builder.Services.AddScoped<LocalDiskReportExportStorage>();
    builder.Services.AddScoped<IReportExportStorage>(sp => sp.GetRequiredService<LocalDiskReportExportStorage>());
}

builder.Services.AddHangfire(config =>
{
    config.SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
        .UseSimpleAssemblyNameTypeSerializer()
        .UseRecommendedSerializerSettings();

    if (isTesting)
    {
        config.UseInMemoryStorage();
    }
    else
    {
        config.UseSqlServerStorage(connectionString);
    }

    // Global instead of a [AutomaticRetry] attribute per job method, so the delay schedule can
    // differ between a real deployment (real backoff) and tests (near-instant, so a test proving
    // retry behavior doesn't have to wait on production-realistic delays). Our own MaxAttempts in
    // ReportProcessor decides when a report is permanently failed; this just controls how often
    // Hangfire re-runs the method in the meantime.
    config.UseFilter(new AutomaticRetryAttribute
    {
        Attempts = 5,
        DelaysInSeconds = isTesting ? [1, 1, 1, 1, 1] : [2, 5, 10, 20, 30],
    });
});

builder.Services.AddHangfireServer(options =>
{
    // Hangfire only polls for due delayed/retry jobs every 15 seconds by default - fine in
    // production, but it makes every retry/schedule test wait up to 15 extra seconds for no
    // reason. Tests get a much shorter interval so retries resolve quickly instead.
    if (isTesting)
    {
        options.SchedulePollingInterval = TimeSpan.FromMilliseconds(100);
    }
});

// Cloud portfolio Milestone 6: Docker's HEALTHCHECK instruction and Kubernetes' liveness/
// readiness probes both need a real endpoint to hit - "is the process still running" isn't a
// meaningful check on its own (a deadlocked or DB-less process is still "running"). This checks
// the one real dependency the API has at request time.
builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database");

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "Report Jobs", Version = "v1" }));

builder.Services.AddCors(options => options.AddPolicy("AllowFrontend", policy =>
    policy.WithOrigins("http://localhost:4200").AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("AllowFrontend");

app.UseHttpsRedirection();

// Cloud portfolio Milestone 8: Prometheus scrapes this API's /metrics endpoint (see
// infra/monitoring/prometheus.yml) - HTTP request counts, durations, and in-progress counts
// out of the box from prometheus-net.AspNetCore, no custom metric code needed for the basics.
app.UseHttpMetrics();
app.MapMetrics();

// Wide open on purpose - this is a local demo project, not a production deployment. A real
// deployment would restrict this with an IDashboardAuthorizationFilter.
app.UseHangfireDashboard("/hangfire", new DashboardOptions { Authorization = [] });

app.MapHealthChecks("/health");
app.MapControllers();

if (!isTesting)
{
    using var scope = app.Services.CreateScope();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    try
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await DbSeeder.SeedAsync(db);

        RecurringJob.AddOrUpdate<ReportProcessor>("daily-sales-summary", p => p.RunDailySummaryAsync(), Cron.Daily);
    }
    catch (Exception ex)
    {
        logger.LogWarning(ex,
            "Could not migrate/seed the database or register the recurring job. The API will still start, but " +
            "report endpoints will fail until a reachable SQL Server connection string is configured.");
    }
}

app.Run();

public partial class Program;
