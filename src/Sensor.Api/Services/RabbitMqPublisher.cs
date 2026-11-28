using System.Text;
using System.Text.Json;
using RabbitMQ.Client;
using Shared.Contracts.Events;

namespace Sensor.Api.Services;

public class RabbitMqPublisher(IConfiguration configuration, ILogger<RabbitMqPublisher> logger)
{
    private const string QueueName = "sensor-readings";

    public async Task PublishReadingAsync(SensorReadingSubmittedEvent readingEvent, CancellationToken cancellationToken = default)
    {
        var factory = new ConnectionFactory
        {
            HostName = configuration["RabbitMq:Host"] ?? "localhost",
            Port = int.Parse(configuration["RabbitMq:Port"] ?? "5672"),
            UserName = configuration["RabbitMq:Username"] ?? "guest",
            Password = configuration["RabbitMq:Password"] ?? "guest"
        };

        await using var connection = await factory.CreateConnectionAsync(cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);

        await channel.QueueDeclareAsync(
            queue: QueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: cancellationToken);

        var json = JsonSerializer.Serialize(readingEvent);
        var body = Encoding.UTF8.GetBytes(json);

        var properties = new BasicProperties { Persistent = true };

        await channel.BasicPublishAsync(
            exchange: string.Empty,
            routingKey: QueueName,
            mandatory: false,
            basicProperties: properties,
            body: body,
            cancellationToken: cancellationToken);

        logger.LogInformation(
            "[Sensor.Api] Published reading {ReadingId} for sensor {SensorName} (Value: {Value}) to queue '{Queue}'",
            readingEvent.ReadingId, readingEvent.SensorName, readingEvent.Value, QueueName);
    }
}