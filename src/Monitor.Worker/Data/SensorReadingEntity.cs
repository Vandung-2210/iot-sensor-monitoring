using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Monitor.Worker.Data;

[Table("SensorReadings")]
public class SensorReadingEntity
{
    [Key]
    public Guid Id { get; set; }

    public Guid SensorId { get; set; }

    public double Value { get; set; }

    public double WarningThreshold { get; set; }

    public bool IsAlert { get; set; }

    public DateTime Timestamp { get; set; }
}