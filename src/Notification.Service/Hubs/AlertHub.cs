using Microsoft.AspNetCore.SignalR;

namespace Notification.Service.Hubs;

public class AlertHub : Hub
{
    private readonly ILogger<AlertHub> _logger;

    public AlertHub(ILogger<AlertHub> logger)
    {
        _logger = logger;
    }

    public override async Task OnConnectedAsync()
    {
        _logger.LogInformation(
            "Client đã kết nối tới SignalR AlertHub. ConnectionId={ConnectionId}",
            Context.ConnectionId);
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        _logger.LogInformation(
            "Client đã ngắt kết nối khỏi AlertHub. ConnectionId={ConnectionId}",
            Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }
}