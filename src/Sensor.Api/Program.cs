using Microsoft.EntityFrameworkCore;
using Sensor.Api.Data;
using Sensor.Api.Entities;
using Sensor.Api.Services;
using Shared.Contracts.Events;
using Shared.Contracts.Models;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddSingleton<RabbitMqPublisher>();

var app = builder.Build();

// Tự động tạo bảng trong PostgreSQL khi khởi động
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
}

// 1. POST /sensors - Đăng ký cảm biến mới
app.MapPost("/sensors", async (CreateSensorRequest request, AppDbContext db, ILogger<Program> logger) =>
{
    if (string.IsNullOrWhiteSpace(request.Name))
        return Results.BadRequest(new { message = "Sensor name is required." });

    var sensor = new SensorDevice
    {
        Id = Guid.NewGuid(),
        Name = request.Name.Trim(),
        Type = request.Type.Trim(),
        Location = request.Location.Trim(),
        WarningThreshold = request.WarningThreshold,
        CreatedAt = DateTime.UtcNow
    };

    db.Sensors.Add(sensor);
    await db.SaveChangesAsync();

    logger.LogInformation("[Sensor.Api] Registered new sensor: {Name} ({Id}), Threshold: {Threshold}",
        sensor.Name, sensor.Id, sensor.WarningThreshold);

    var response = new SensorResponse(
        sensor.Id, sensor.Name, sensor.Type, sensor.Location, sensor.WarningThreshold, sensor.CreatedAt);

    return Results.Created($"/sensors/{sensor.Id}", response);
});

// 2. GET /sensors - Lấy danh sách cảm biến
app.MapGet("/sensors", async (AppDbContext db) =>
{
    var sensors = await db.Sensors
        .OrderByDescending(s => s.CreatedAt)
        .Select(s => new SensorResponse(
            s.Id, s.Name, s.Type, s.Location, s.WarningThreshold, s.CreatedAt))
        .ToListAsync();

    return Results.Ok(sensors);
});

// 3. POST /sensors/{id}/readings - Nhận dữ liệu đo và đẩy vào RabbitMQ
app.MapPost("/sensors/{id:guid}/readings", async (
    Guid id,
    CreateReadingRequest request,
    AppDbContext db,
    RabbitMqPublisher publisher,
    CancellationToken ct) =>
{
    var sensor = await db.Sensors.FindAsync([id], ct);
    if (sensor is null)
        return Results.NotFound(new { message = $"Sensor with ID '{id}' not found." });

    var timestamp = request.Timestamp.HasValue
        ? DateTime.SpecifyKind(request.Timestamp.Value.ToUniversalTime(), DateTimeKind.Utc)
        : DateTime.UtcNow;

    var readingEvent = new SensorReadingSubmittedEvent(
        ReadingId: Guid.NewGuid(),
        SensorId: sensor.Id,
        SensorName: sensor.Name,
        Location: sensor.Location,
        Value: request.Value,
        WarningThreshold: sensor.WarningThreshold,
        Timestamp: timestamp
    );

    try
    {
        await publisher.PublishReadingAsync(readingEvent, ct);
        return Results.Accepted($"/sensors/{id}/readings", new
        {
            readingEvent.ReadingId,
            Status = "Queued",
            readingEvent.Timestamp
        });
    }
    catch (Exception ex)
    {
        return Results.Problem($"Message broker unavailable: {ex.Message}", statusCode: 503);
    }
});

// 4. GET /sensors/{id}/readings/latest - Tra cứu dữ liệu đo gần nhất
app.MapGet("/sensors/{id:guid}/readings/latest", async (Guid id, AppDbContext db) =>
{
    var latest = await db.SensorReadings
        .Include(r => r.Sensor)
        .Where(r => r.SensorId == id)
        .OrderByDescending(r => r.Timestamp)
        .Select(r => new SensorReadingResponse(
            r.Id,
            r.SensorId,
            r.Sensor!.Name,
            r.Value,
            r.WarningThreshold,
            r.IsAlert,
            r.Timestamp))
        .FirstOrDefaultAsync();

    return latest is null
        ? Results.NotFound(new { message = "No readings found for this sensor." })
        : Results.Ok(latest);
});

// 5. GET /sensors/{id}/readings - Tra cứu lịch sử dữ liệu theo khoảng thời gian
app.MapGet("/sensors/{id:guid}/readings", async (
    Guid id,
    DateTime? from,
    DateTime? to,
    AppDbContext db) =>
{
    var sensorExists = await db.Sensors.AnyAsync(s => s.Id == id);
    if (!sensorExists)
        return Results.NotFound(new { message = $"Sensor with ID '{id}' not found." });

    var query = db.SensorReadings
        .Include(r => r.Sensor)
        .Where(r => r.SensorId == id);

    if (from.HasValue)
    {
        var fromUtc = DateTime.SpecifyKind(from.Value.ToUniversalTime(), DateTimeKind.Utc);
        query = query.Where(r => r.Timestamp >= fromUtc);
    }

    if (to.HasValue)
    {
        var toUtc = DateTime.SpecifyKind(to.Value.ToUniversalTime(), DateTimeKind.Utc);
        query = query.Where(r => r.Timestamp <= toUtc);
    }

    var readings = await query
        .OrderByDescending(r => r.Timestamp)
        .Take(200)
        .Select(r => new SensorReadingResponse(
            r.Id,
            r.SensorId,
            r.Sensor!.Name,
            r.Value,
            r.WarningThreshold,
            r.IsAlert,
            r.Timestamp))
        .ToListAsync();

    return Results.Ok(readings);
});

app.Run();