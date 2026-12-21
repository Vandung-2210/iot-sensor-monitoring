using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Shared.Contracts.Events;
using Shared.Contracts.Models;

Console.OutputEncoding = Encoding.UTF8;

var apiBaseUrl = LoadSetting("SENSOR_API_URL", "SensorApiUrl", "http://localhost:5013").TrimEnd('/');
var signalRHubUrl = LoadSetting("NOTIFICATION_HUB_URL", "NotificationHubUrl", "http://localhost:5122/hubs/alerts");
var consoleLock = new object();

using var httpClient = new HttpClient
{
    BaseAddress = new Uri(apiBaseUrl + "/"),
    Timeout = TimeSpan.FromSeconds(15)
};

var jsonOptions = new JsonSerializerOptions
{
    PropertyNameCaseInsensitive = true
};

using var cts = new CancellationTokenSource();

var hubConnection = new HubConnectionBuilder()
    .WithUrl(signalRHubUrl)
    .WithAutomaticReconnect()
    .Build();

hubConnection.On<SensorAlertTriggeredEvent>("ReceiveAlert", alert =>
{
    WriteColoredLine(
        $"\n[CẢNH BÁO REALTIME] {alert.Timestamp.ToLocalTime():HH:mm:ss dd/MM/yyyy}\n" +
        $"  Cảm biến : {alert.SensorName} ({alert.Location})\n" +
        $"  Giá trị  : {alert.Value:F2} (Ngưỡng: {alert.WarningThreshold:F2})\n" +
        $"  Nội dung : {alert.Message}\n",
        ConsoleColor.Red);
});

hubConnection.Reconnecting += error =>
{
    WriteColoredLine($"\n[SIGNALR] Mất kết nối ({error?.Message ?? "đang thử lại"}). Đang tự động kết nối lại...", ConsoleColor.Yellow);
    return Task.CompletedTask;
};

hubConnection.Reconnected += connectionId =>
{
    WriteColoredLine($"\n[SIGNALR] Đã kết nối lại thành công! ConnectionId={connectionId}", ConsoleColor.Green);
    return Task.CompletedTask;
};

hubConnection.Closed += error =>
{
    if (!cts.IsCancellationRequested)
    {
        WriteColoredLine($"\n[SIGNALR] Kết nối đã đóng: {error?.Message ?? "không rõ nguyên nhân"}", ConsoleColor.DarkYellow);
    }
    return Task.CompletedTask;
};

WriteColoredLine("=== IOT MONITORING DASHBOARD CLIENT ===", ConsoleColor.Cyan);
Console.WriteLine($"Sensor.Api URL       : {apiBaseUrl}");
Console.WriteLine($"SignalR AlertHub URL : {signalRHubUrl}");

_ = Task.Run(async () =>
{
    while (!cts.IsCancellationRequested)
    {
        try
        {
            await hubConnection.StartAsync(cts.Token);
            WriteColoredLine("[SIGNALR] Đã kết nối tới AlertHub — sẵn sàng nhận cảnh báo realtime!\n", ConsoleColor.Green);
            return;
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            WriteColoredLine($"[SIGNALR] Chưa kết nối được tới AlertHub ({ex.Message}). Thử lại sau 5 giây...", ConsoleColor.DarkYellow);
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
});

while (true)
{
    Console.WriteLine("\n================ MENU TRA CỨU ================");
    Console.WriteLine("1. Xem danh sách tất cả cảm biến");
    Console.WriteLine("2. Xem dữ liệu đo gần nhất của một cảm biến");
    Console.WriteLine("3. Xem lịch sử dữ liệu theo khoảng thời gian");
    Console.WriteLine("0. Thoát");
    Console.Write("Chọn chức năng (0-3): ");

    var choice = Console.ReadLine()?.Trim();
    if (choice == "0")
    {
        break;
    }

    switch (choice)
    {
        case "1":
            await ShowSensorsAsync();
            break;
        case "2":
            await ShowLatestReadingAsync();
            break;
        case "3":
            await ShowReadingHistoryAsync();
            break;
        default:
            Console.WriteLine("Lựa chọn không hợp lệ. Vui lòng nhập 0, 1, 2 hoặc 3.");
            break;
    }
}

cts.Cancel();
try
{
    await hubConnection.DisposeAsync();
}
catch
{
    // Bỏ qua lỗi khi đóng kết nối lúc thoát
}

Console.WriteLine("Dashboard.Client đã thoát.");

async Task<List<SensorResponse>> FetchSensorsAsync()
{
    return await httpClient.GetFromJsonAsync<List<SensorResponse>>("sensors", jsonOptions)
        ?? new List<SensorResponse>();
}

async Task ShowSensorsAsync()
{
    try
    {
        var sensors = await FetchSensorsAsync();
        if (sensors.Count == 0)
        {
            Console.WriteLine("Chưa có cảm biến nào được đăng ký.");
            return;
        }

        Console.WriteLine($"\n--- DANH SÁCH CẢM BIẾN ({sensors.Count}) ---");
        for (int i = 0; i < sensors.Count; i++)
        {
            var s = sensors[i];
            Console.WriteLine($"[{i + 1}] {s.Name} | Loại: {s.Type} | Vị trí: {s.Location} | Ngưỡng: {s.WarningThreshold:F2} | Id: {s.Id}");
        }
    }
    catch (Exception ex)
    {
        WriteColoredLine($"[LỖI] Không thể lấy danh sách cảm biến: {ex.Message}", ConsoleColor.Red);
    }
}

async Task<SensorResponse?> SelectSensorAsync()
{
    var sensors = await FetchSensorsAsync();
    if (sensors.Count == 0)
    {
        Console.WriteLine("Chưa có cảm biến nào trong hệ thống.");
        return null;
    }

    Console.WriteLine("\n--- CHỌN CẢM BIẾN ---");
    for (int i = 0; i < sensors.Count; i++)
    {
        Console.WriteLine($"[{i + 1}] {sensors[i].Name} ({sensors[i].Location})");
    }

    Console.Write($"Nhập số thứ tự (1-{sensors.Count}): ");
    if (!int.TryParse(Console.ReadLine()?.Trim(), out var index) || index < 1 || index > sensors.Count)
    {
        Console.WriteLine("Số thứ tự không hợp lệ.");
        return null;
    }

    return sensors[index - 1];
}

async Task ShowLatestReadingAsync()
{
    try
    {
        var sensor = await SelectSensorAsync();
        if (sensor is null) return;

        var response = await httpClient.GetAsync($"sensors/{sensor.Id}/readings/latest");
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            Console.WriteLine($"Cảm biến '{sensor.Name}' chưa có dữ liệu đo nào.");
            return;
        }

        response.EnsureSuccessStatusCode();
        var reading = await response.Content.ReadFromJsonAsync<SensorReadingResponse>(jsonOptions);
        if (reading is null)
        {
            Console.WriteLine("Không có dữ liệu trả về.");
            return;
        }

        var alertText = reading.IsAlert ? "CẢNH BÁO" : "Bình thường";
        var color = reading.IsAlert ? ConsoleColor.Red : ConsoleColor.Green;
        WriteColoredLine(
            $"\n[DỮ LIỆU GẦN NHẤT] {reading.SensorName}\n" +
            $"  Thời gian  : {reading.Timestamp.ToLocalTime():HH:mm:ss dd/MM/yyyy}\n" +
            $"  Giá trị    : {reading.Value:F2} (Ngưỡng: {reading.WarningThreshold:F2})\n" +
            $"  Trạng thái : {alertText}",
            color);
    }
    catch (Exception ex)
    {
        WriteColoredLine($"[LỖI] Không thể tra cứu dữ liệu gần nhất: {ex.Message}", ConsoleColor.Red);
    }
}

async Task ShowReadingHistoryAsync()
{
    try
    {
        var sensor = await SelectSensorAsync();
        if (sensor is null) return;

        Console.Write("Nhập số phút gần đây cần xem (bỏ trống = 60 phút gần nhất): ");
        var minutesInput = Console.ReadLine()?.Trim();
        int minutes = 60;
        if (!string.IsNullOrEmpty(minutesInput) && (!int.TryParse(minutesInput, out minutes) || minutes <= 0))
        {
            Console.WriteLine("Số phút không hợp lệ, mặc định dùng 60 phút.");
            minutes = 60;
        }

        var toUtc = DateTime.UtcNow;
        var fromUtc = toUtc.AddMinutes(-minutes);
        var url = $"sensors/{sensor.Id}/readings?from={Uri.EscapeDataString(fromUtc.ToString("O"))}&to={Uri.EscapeDataString(toUtc.ToString("O"))}";

        var readings = await httpClient.GetFromJsonAsync<List<SensorReadingResponse>>(url, jsonOptions)
            ?? new List<SensorReadingResponse>();

        if (readings.Count == 0)
        {
            Console.WriteLine($"Không có bản ghi nào của '{sensor.Name}' trong {minutes} phút qua.");
            return;
        }

        Console.WriteLine($"\n--- LỊCH SỬ '{sensor.Name}' ({readings.Count} bản ghi, {minutes} phút qua) ---");
        foreach (var r in readings.OrderByDescending(x => x.Timestamp).Take(20))
        {
            var tag = r.IsAlert ? "[ALERT ]" : "[NORMAL]";
            var color = r.IsAlert ? ConsoleColor.Red : ConsoleColor.Green;
            WriteColoredLine(
                $"  {tag} {r.Timestamp.ToLocalTime():HH:mm:ss dd/MM/yyyy} | Giá trị: {r.Value,7:F2} | Ngưỡng: {r.WarningThreshold,7:F2}",
                color);
        }

        if (readings.Count > 20)
        {
            Console.WriteLine($"  ... (hiển thị 20/{readings.Count} bản ghi mới nhất)");
        }
    }
    catch (Exception ex)
    {
        WriteColoredLine($"[LỖI] Không thể tra cứu lịch sử: {ex.Message}", ConsoleColor.Red);
    }
}

void WriteColoredLine(string message, ConsoleColor color)
{
    lock (consoleLock)
    {
        var previous = Console.ForegroundColor;
        Console.ForegroundColor = color;
        Console.WriteLine(message);
        Console.ForegroundColor = previous;
    }
}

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