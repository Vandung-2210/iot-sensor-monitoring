using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Monitor.Worker.Data;

[Table("Sensors")]
public class SensorEntity
{
    [Key]
    public Guid Id { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    [Required]
    public string Type { get; set; } = string.Empty;

    [Required]
    public string Location { get; set; } = string.Empty;

    public double WarningThreshold { get; set; }

    public DateTime CreatedAt { get; set; }
}