using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Shared.Contracts.Models;

Console.OutputEncoding = Encoding.UTF8;

var apiBaseUrl = LoadSetting("SENSOR_API_URL", "SensorApiUrl", "http://localhost:5013").TrimEnd('/');
var intervalSeconds = int.TryParse(
    LoadSetting("SIMULATOR_INTERVAL_SECONDS", "IntervalSeconds", "3"), out var parsedInterval) && parsedInterval > 0
    ? parsedInterval
    : 3;

Console.WriteLine("=== SENSOR SIMULATOR CLIENT ===");
Console.WriteLine($"Đang kết nối tới Sensor.Api: {apiBaseUrl}");
Console.WriteLine($"Chu kỳ gửi dữ liệu: {intervalSeconds} giây/lần");
Console.WriteLine("Nhấn Ctrl + C để dừng chương trình.\n");

using var httpClient = new HttpClient
{
    BaseAddress = new Uri(apiBaseUrl + "/"),
    Timeout = TimeSpan.FromSeconds(15)
};

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
    Console.WriteLine("\nĐang dừng Simulator...");
};

var sensorConfigs = new[]
{
    new
    {
        Request = new CreateSensorRequest("Cảm biến Nhiệt độ Phòng Server", "Temperature", "Tầng 2 - Phòng Server", 40.0),
        MinValue = 22.0,
        MaxValue = 52.0,
        Unit = "°C"
    },
    new
    {
        Request = new CreateSensorRequest("Cảm biến Độ ẩm Kho hàng", "Humidity", "Kho A - Khu vực 1", 75.0),
        MinValue = 45.0,
        MaxValue = 90.0,
        Unit = "%"
    },
    new
    {
        Request = new CreateSensorRequest("Cảm biến Áp suất Đường ống", "Pressure", "Xưởng 1 - Khu B", 120.0),
        MinValue = 80.0,
        MaxValue = 140.0,
        Unit = "kPa"
    }
};

var jsonOptions = new JsonSerializerOptions
{
    PropertyNameCaseInsensitive = true
};

var registeredSensors = new List<(SensorResponse Sensor, double MinValue, double MaxValue, string Unit)>();

while (registeredSensors.Count == 0 && !cts.IsCancellationRequested)
{
    try
    {
        var existing = await httpClient.GetFromJsonAsync<List<SensorResponse>>("sensors", jsonOptions, cts.Token)
            ?? new List<SensorResponse>();

        foreach (var cfg in sensorConfigs)
        {
            var matched = existing.FirstOrDefault(s =>
                string.Equals(s.Name, cfg.Request.Name, StringComparison.OrdinalIgnoreCase));

            if (matched is null)
            {
                var response = await httpClient.PostAsJsonAsync("sensors", cfg.Request, cts.Token);
                response.EnsureSuccessStatusCode();
                matched = await response.Content.ReadFromJsonAsync<SensorResponse>(jsonOptions, cts.Token);

                if (matched is not null)
                {
                    Console.WriteLine($"[ĐĂNG KÝ MỚI] {matched.Name} (Id={matched.Id}) | Ngưỡng: {matched.WarningThreshold:F2} {cfg.Unit}");
                }
            }
            else
            {
                Console.WriteLine($"[ĐÃ TỒN TẠI] {matched.Name} (Id={matched.Id}) | Ngưỡng: {matched.WarningThreshold:F2} {cfg.Unit}");
            }

            if (matched is not null)
            {
                registeredSensors.Add((matched, cfg.MinValue, cfg.MaxValue, cfg.Unit));
            }
        }
    }
    catch (OperationCanceledException) when (cts.IsCancellationRequested)
    {
        return;
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[LỖI] Không thể kết nối/đăng ký cảm biến với Sensor.Api: {ex.Message}");
        Console.WriteLine("Thử lại sau 5 giây...");
        registeredSensors.Clear();
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(5), cts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
    }
}

Console.WriteLine($"\nĐã sẵn sàng giả lập {registeredSensors.Count} cảm biến. Bắt đầu gửi dữ liệu...\n");

var random = new Random();
int round = 1;

while (!cts.IsCancellationRequested)
{
    Console.WriteLine($"--- Vòng gửi #{round++} ({DateTime.Now:HH:mm:ss}) ---");

    foreach (var item in registeredSensors)
    {
        if (cts.IsCancellationRequested) break;

        bool simulateAlert = random.NextDouble() < 0.35;
        double value = simulateAlert
            ? item.Sensor.WarningThreshold + 1.0 + random.NextDouble() * Math.Max(5.0, item.MaxValue - item.Sensor.WarningThreshold)
            : item.Sensor.WarningThreshold - random.NextDouble() * Math.Max(5.0, item.Sensor.WarningThreshold - item.MinValue);

        value = Math.Round(value, 2);
        var readingRequest = new CreateReadingRequest(value, DateTime.UtcNow);

        try
        {
            var response = await httpClient.PostAsJsonAsync(
                $"sensors/{item.Sensor.Id}/readings",
                readingRequest,
                cts.Token);

            if (response.IsSuccessStatusCode)
            {
                bool isOver = value > item.Sensor.WarningThreshold;
                var statusTag = isOver ? "VƯỢT NGƯỠNG!" : "Bình thường";
                var prevColor = Console.ForegroundColor;
                Console.ForegroundColor = isOver ? ConsoleColor.Red : ConsoleColor.Green;
                Console.WriteLine($"  [{statusTag}] {item.Sensor.Name}: {value:F2} {item.Unit} (Ngưỡng: {item.Sensor.WarningThreshold:F2} {item.Unit})");
                Console.ForegroundColor = prevColor;
            }
            else
            {
                Console.WriteLine($"  [LỖI HTTP {(int)response.StatusCode}] {item.Sensor.Name}");
            }
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            break;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  [LỖI GỬI] {item.Sensor.Name}: {ex.Message}");
        }
    }

    try
    {
        await Task.Delay(TimeSpan.FromSeconds(intervalSeconds), cts.Token);
    }
    catch (OperationCanceledException)
    {
        break;
    }
}

Console.WriteLine("Sensor.SimulatorClient đã thoát an toàn.");

static string LoadSetting(string envKey, string jsonKey, string defaultValue)
{
    var envValue = Environment.GetEnvironmentVariable(envKey);
    if (!string.IsNullOrWhiteSpace(envValue))
    {
        return envValue;
    }

    var configPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
    if (!File.Exists(configPath))
    {
        configPath = Path.Combine(Directory.GetCurrentDirectory(), "appsettings.json");
    }

    if (File.Exists(configPath))
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(configPath));
            if (doc.RootElement.TryGetProperty(jsonKey, out var prop))
            {
                return prop.ValueKind == JsonValueKind.String
                    ? prop.GetString() ?? defaultValue
                    : prop.GetRawText();
            }
        }
        catch
        {
            // Bỏ qua lỗi đọc file cấu hình và dùng giá trị mặc định
        }
    }

    return defaultValue;
}