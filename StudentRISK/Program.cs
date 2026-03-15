
using Microsoft.EntityFrameworkCore;
using StudentRISK.BusinessLogic;
using StudentRISK.DataAccess;

var builder = WebApplication.CreateBuilder(args);

// Database
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection"),
        sqlOptions => sqlOptions.CommandTimeout(60)
    ));

// Business logic
builder.Services.AddScoped<AnalyticsService>();

// Singleton so trained model survives across requests
builder.Services.AddSingleton<RiskPredictionService>();

builder.Services.AddControllers()
    .AddJsonOptions(opts =>
        opts.JsonSerializerOptions.PropertyNamingPolicy = null);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new()
    {
        Title = "StudentRISK API",
        Version = "v1",
        Description = "BME Student Performance Analytics & Risk Prediction"
    });
});

builder.Services.AddCors(options =>
    options.AddPolicy("DashboardPolicy", policy =>
        policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader()));

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "StudentRISK API v1");
    c.RoutePrefix = string.Empty; // Swagger opens at root "/"
});

app.UseCors("DashboardPolicy");
app.MapControllers();

// ============================================================
// Auto-train on startup (background task)
// ============================================================
_ = Task.Run(async () =>
{
    await Task.Delay(3000); // wait for app to be ready

    try
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var riskService = app.Services.GetRequiredService<RiskPredictionService>();

        var students = await db.Students
            .Include(s => s.Enrollments).ThenInclude(e => e.Course)
            .Include(s => s.GPASummaries)
            .Where(s => s.IsActive)
            .ToListAsync();

        if (students.Any())
        {
            var eval = riskService.Train(students);
            Console.WriteLine("========================================");
            Console.WriteLine(" ✓ ML Model trained successfully");
            Console.WriteLine($"   Samples       : {eval.TrainingSamples}");
            Console.WriteLine($"   MacroAccuracy : {eval.MacroAccuracy:P2}");
            Console.WriteLine($"   MicroAccuracy : {eval.MicroAccuracy:P2}");
            Console.WriteLine($"   LogLoss       : {eval.LogLoss:F4}");
            Console.WriteLine("========================================");
        }
        else
        {
            Console.WriteLine("[WARNING] No active students — model not trained.");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[ERROR] Startup training failed: {ex.Message}");
    }
});

// Determine actual port from launchSettings or default
var port = builder.Configuration["urls"] ?? "check Properties/launchSettings.json";
Console.WriteLine("========================================");
Console.WriteLine(" StudentRISK API started");
Console.WriteLine($" Swagger UI: http://localhost:5161");
Console.WriteLine(" (or whichever port shown above in 'Now listening on:')");
Console.WriteLine("========================================");

app.Run();
