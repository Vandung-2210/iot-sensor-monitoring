using Notification.Service.Hubs;
using Notification.Service.Workers;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSignalR();
builder.Services.AddHostedService<AlertSubscriberWorker>();

var app = builder.Build();

app.MapGet("/", () => Results.Ok(new
{
    Service = "Notification.Service",
    Status = "Running",
    SignalRHub = "/hubs/alerts"
}));

app.MapHub<AlertHub>("/hubs/alerts");

app.Run();