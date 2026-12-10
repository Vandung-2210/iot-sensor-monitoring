using Microsoft.EntityFrameworkCore;
using Monitor.Worker.Data;
using Monitor.Worker.Workers;

var builder = Host.CreateApplicationBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Không tìm thấy chuỗi kết nối 'DefaultConnection'.");

builder.Services.AddDbContext<WorkerDbContext>(options =>
    options.UseNpgsql(connectionString));

builder.Services.AddHostedService<SensorReadingConsumerWorker>();

var host = builder.Build();

using (var scope = host.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<WorkerDbContext>();
    db.Database.EnsureCreated();
}

host.Run();