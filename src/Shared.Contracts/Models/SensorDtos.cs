namespace Shared.Contracts.Models;

public record CreateSensorRequest(
    string Name,
    string Type,
    string Location,
    double WarningThreshold
);

public record SensorResponse(
    Guid Id,
    string Name,
    string Type,
    string Location,
    double WarningThreshold,
    DateTime CreatedAt
);

public record CreateReadingRequest(
    double Value,
    DateTime? Timestamp
);

public record SensorReadingResponse(
    Guid Id,
    Guid SensorId,
    string SensorName,
    double Value,
    double WarningThreshold,
    bool IsAlert,
    DateTime Timestamp
);