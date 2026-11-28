namespace Sensor.Api.Entities;

public class SensorDevice
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public double WarningThreshold { get; set; }
    public DateTime CreatedAt { get; set; }
    public List<SensorReading> Readings { get; set; } = [];
}

public class SensorReading
{
    public Guid Id { get; set; }
    public Guid SensorId { get; set; }
    public SensorDevice? Sensor { get; set; }
    public double Value { get; set; }
    public double WarningThreshold { get; set; }
    public bool IsAlert { get; set; }
    public DateTime Timestamp { get; set; }
}