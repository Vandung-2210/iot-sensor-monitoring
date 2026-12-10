using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Monitor.Worker.Data;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Shared.Contracts.Events;

namespace Monitor.Worker.Workers;

public class SensorReadingConsumerWorker : BackgroundService
{
    private const string ReadingsQueueName = "sensor-readings";
    private const string AlertsQueueName = "sensor-alerts";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<SensorReadingConsumerWorker> _logger;

    public SensorReadingConsumerWorker(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<SensorReadingConsumerWorker> logger)
    {
        _scopeFactory = scopeFactory;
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
                    queue: ReadingsQueueName,
                    durable: true,
                    exclusive: false,
                    autoDelete: false,
                    arguments: null,
                    cancellationToken: stoppingToken);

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
                    await HandleMessageAsync(channel, ea);
                };

                await channel.BasicConsumeAsync(
                    queue: ReadingsQueueName,
                    autoAck: false,
                    consumer: consumer,
                    cancellationToken: stoppingToken);

                _logger.LogInformation(
                    "Monitor.Worker đã sẵn sàng lắng nghe queue '{QueueName}'.",
                    ReadingsQueueName);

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

    private async Task HandleMessageAsync(IChannel channel, BasicDeliverEventArgs ea)
    {
        try
        {
            var rawJson = Encoding.UTF8.GetString(ea.Body.ToArray());
            var readingEvent = JsonSerializer.Deserialize<SensorReadingSubmittedEvent>(rawJson, JsonOptions);

            if (readingEvent is null)
            {
                _logger.LogWarning("Nhận được message rỗng hoặc sai định dạng JSON. Bỏ qua message.");
                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: ea.CancellationToken);
                return;
            }

            bool isAlert = readingEvent.Value > readingEvent.WarningThreshold;
            var utcTimestamp = DateTime.SpecifyKind(readingEvent.Timestamp, DateTimeKind.Utc);

            using (var scope = _scopeFactory.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<WorkerDbContext>();

                bool alreadyExists = await db.SensorReadings
                    .AnyAsync(r => r.Id == readingEvent.ReadingId, ea.CancellationToken);

                if (!alreadyExists)
                {
                    var entity = new SensorReadingEntity
                    {
                        Id = readingEvent.ReadingId,
                        SensorId = readingEvent.SensorId,
                        Value = readingEvent.Value,
                        WarningThreshold = readingEvent.WarningThreshold,
                        IsAlert = isAlert,
                        Timestamp = utcTimestamp
                    };

                    db.SensorReadings.Add(entity);
                    await db.SaveChangesAsync(ea.CancellationToken);
                }
            }

            if (isAlert)
            {
                var alertMessage =
                    $"CẢNH BÁO: Cảm biến '{readingEvent.SensorName}' tại '{readingEvent.Location}' " +
                    $"đo được {readingEvent.Value:F2} (vượt ngưỡng {readingEvent.WarningThreshold:F2}).";

                var alertEvent = new SensorAlertTriggeredEvent(
                    ReadingId: readingEvent.ReadingId,
                    SensorId: readingEvent.SensorId,
                    SensorName: readingEvent.SensorName,
                    Location: readingEvent.Location,
                    Value: readingEvent.Value,
                    WarningThreshold: readingEvent.WarningThreshold,
                    Message: alertMessage,
                    Timestamp: utcTimestamp
                );

                var alertBody = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(alertEvent));
                var properties = new BasicProperties
                {
                    Persistent = true
                };

                await channel.BasicPublishAsync(
                    exchange: string.Empty,
                    routingKey: AlertsQueueName,
                    mandatory: false,
                    basicProperties: properties,
                    body: alertBody,
                    cancellationToken: ea.CancellationToken);

                _logger.LogWarning(
                    "[ALERT] ReadingId={ReadingId} | Sensor={SensorName} | Value={Value} > Threshold={Threshold} -> Đã gửi tới '{AlertQueue}'.",
                    readingEvent.ReadingId,
                    readingEvent.SensorName,
                    readingEvent.Value,
                    readingEvent.WarningThreshold,
                    AlertsQueueName);
            }
            else
            {
                _logger.LogInformation(
                    "[NORMAL] ReadingId={ReadingId} | Sensor={SensorName} | Value={Value} <= Threshold={Threshold} -> Đã lưu DB.",
                    readingEvent.ReadingId,
                    readingEvent.SensorName,
                    readingEvent.Value,
                    readingEvent.WarningThreshold);
            }

            await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: ea.CancellationToken);
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "Lỗi giải mã JSON từ queue '{QueueName}'. Hủy bỏ message lỗi.", ReadingsQueueName);
            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: ea.CancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi khi lưu dữ liệu hoặc phát cảnh báo. Đưa message trở lại hàng đợi.");
            await Task.Delay(1000, ea.CancellationToken);
            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true, cancellationToken: ea.CancellationToken);
        }
    }
}