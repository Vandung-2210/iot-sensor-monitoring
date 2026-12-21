using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Notification.Service.Hubs;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Shared.Contracts.Events;

namespace Notification.Service.Workers;

public class AlertSubscriberWorker : BackgroundService
{
    private const string AlertsQueueName = "sensor-alerts";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IHubContext<AlertHub> _hubContext;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AlertSubscriberWorker> _logger;

    public AlertSubscriberWorker(
        IHubContext<AlertHub> hubContext,
        IConfiguration configuration,
        ILogger<AlertSubscriberWorker> logger)
    {
        _hubContext = hubContext;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = _configuration["RabbitMq:Host"] ?? "localhost",
            Port = _configuration.GetValue<int>("RabbitMq:Port", 5672),
            UserName = _configuration["RabbitMq:Username"] ?? "guest",
            Password = _configuration["RabbitMq:Password"] ?? "guest"
        };

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                _logger.LogInformation(
                    "Đang kết nối tới RabbitMQ tại {Host}:{Port}...",
                    factory.HostName,
                    factory.Port);

                await using var connection = await factory.CreateConnectionAsync(stoppingToken);
                await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

                await channel.QueueDeclareAsync(
                    queue: AlertsQueueName,
                    durable: true,
                    exclusive: false,
                    autoDelete: false,
                    arguments: null,
                    cancellationToken: stoppingToken);

                await channel.BasicQosAsync(
                    prefetchSize: 0,
                    prefetchCount: 1,
                    global: false,
                    cancellationToken: stoppingToken);

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += async (_, ea) =>
                {
                    await HandleAlertMessageAsync(channel, ea);
                };

                await channel.BasicConsumeAsync(
                    queue: AlertsQueueName,
                    autoAck: false,
                    consumer: consumer,
                    cancellationToken: stoppingToken);

                _logger.LogInformation(
                    "Notification.Service đã sẵn sàng lắng nghe queue '{QueueName}' và phát cảnh báo qua SignalR.",
                    AlertsQueueName);

                while (connection.IsOpen && channel.IsOpen && !stoppingToken.IsCancellationRequested)
                {
                    await Task.Delay(2000, stoppingToken);
                }

                if (!stoppingToken.IsCancellationRequested)
                {
                    _logger.LogWarning("Kết nối RabbitMQ bị đóng. Đang chuẩn bị kết nối lại...");
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Lỗi kết nối RabbitMQ. Thử kết nối lại sau 5 giây...");
                await Task.Delay(5000, stoppingToken);
            }
        }
    }

    private async Task HandleAlertMessageAsync(IChannel channel, BasicDeliverEventArgs ea)
    {
        try
        {
            var rawJson = Encoding.UTF8.GetString(ea.Body.ToArray());
            var alertEvent = JsonSerializer.Deserialize<SensorAlertTriggeredEvent>(rawJson, JsonOptions);

            if (alertEvent is null)
            {
                _logger.LogWarning("Nhận được alert message rỗng hoặc sai định dạng JSON. Bỏ qua message.");
                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: ea.CancellationToken);
                return;
            }

            await _hubContext.Clients.All.SendAsync(
                "ReceiveAlert",
                alertEvent,
                cancellationToken: ea.CancellationToken);

            _logger.LogWarning(
                "[SIGNALR PUSH] Đã phát cảnh báo realtime: {Message}",
                alertEvent.Message);

            await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: ea.CancellationToken);
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "Lỗi giải mã JSON từ queue '{QueueName}'. Hủy bỏ message lỗi.", AlertsQueueName);
            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: ea.CancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi khi phát cảnh báo qua SignalR. Đưa message trở lại hàng đợi.");
            await Task.Delay(1000, ea.CancellationToken);
            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true, cancellationToken: ea.CancellationToken);
        }
    }
}   