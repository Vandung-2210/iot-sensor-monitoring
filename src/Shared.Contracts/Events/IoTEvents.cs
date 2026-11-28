namespace Shared.Contracts.Events;

public record SensorReadingSubmittedEvent(
    Guid ReadingId,
    Guid SensorId,
    string SensorName,
    string Location,
    double Value,
    double WarningThreshold,
    DateTime Timestamp
);

public record SensorAlertTriggeredEvent(
    Guid ReadingId,
    Guid SensorId,
    string SensorName,
    string Location,
    double Value,
    double WarningThreshold,
    string Message,
    DateTime Timestamp
);