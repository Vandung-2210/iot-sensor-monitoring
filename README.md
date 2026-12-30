# IoT Sensor Monitoring System (.NET 10)

- Họ và tên: Đinh Văn Dũng
- Mã sinh viên: DTC245200385
- Đề tài 06: Hệ thống giám sát cảm biến IoT

Hệ thống giám sát cảm biến IoT theo kiến trúc đa dịch vụ (multi-service), xây dựng trên **.NET 10**, **PostgreSQL**, **RabbitMQ (v7.x Async API)** và **SignalR** để thu thập dữ liệu đo, kiểm tra ngưỡng và phát cảnh báo realtime.

## Kiến trúc hệ thống

| Project | Vai trò | Cổng mặc định |
| :--- | :--- | :--- |
| `src/Shared.Contracts` | Chứa DTO và sự kiện dùng chung giữa các dịch vụ | — |
| `src/Sensor.Api` | REST API đăng ký cảm biến, nhận dữ liệu đo (đẩy vào RabbitMQ) và tra cứu lịch sử | `http://localhost:5013` |
| `src/Monitor.Worker` | Background worker tiêu thụ dữ liệu đo, lưu PostgreSQL, kiểm tra ngưỡng và phát cảnh báo lên `sensor-alerts` | — |
| `src/Notification.Service` | Đọc queue `sensor-alerts` từ RabbitMQ và phát cảnh báo realtime qua SignalR Hub (`/hubs/alerts`) | `http://localhost:5122` |
| `src/Sensor.SimulatorClient` | Giả lập nhiều cảm biến gửi dữ liệu định kỳ (gồm cả vượt ngưỡng) lên `Sensor.Api` | — |
| `src/Dashboard.Client` | Console client nhận cảnh báo SignalR realtime và tra cứu dữ liệu cảm biến | — |

Hạ tầng phụ trợ:
- **PostgreSQL 16:** `localhost:5432` (Database: `sensor_monitoring`, User: `admin`, Password: `password123`)
- **RabbitMQ 3 Management:** AMQP `localhost:5672` | Web UI `http://localhost:15672` (`guest` / `guest`)

## Luồng xử lý dữ liệu

1. `Sensor.SimulatorClient` đăng ký các cảm biến mẫu qua `POST /sensors` và gửi dữ liệu định kỳ tới `POST /sensors/{id}/readings`.
2. `Sensor.Api` tiếp nhận yêu cầu và đẩy sự kiện đo vào RabbitMQ.
3. `Monitor.Worker` đọc sự kiện từ RabbitMQ, lưu vào PostgreSQL; nếu vượt `WarningThreshold`, phát `SensorAlertTriggeredEvent` vào queue `sensor-alerts`.
4. `Notification.Service` lắng nghe `sensor-alerts` và broadcast sự kiện `ReceiveAlert` qua SignalR tới mọi client đang kết nối.
5. `Dashboard.Client` hiển thị cảnh báo realtime và cung cấp menu tra cứu cảm biến, bản ghi gần nhất và lịch sử theo thời gian.

## Hướng dẫn chạy bằng Docker Compose

Yêu cầu: Đã cài đặt và mở sẵn **Docker Desktop** cùng **.NET 10 SDK** (để chạy `Dashboard.Client` tương tác).

1. **Build và khởi chạy toàn bộ hạ tầng + 4 service:**
   ```powershell
   docker compose up -d --build
   ```

2. **Kiểm tra trạng thái các container:**
   ```powershell
   docker compose ps
   ```

3. **Xem log hoạt động (tùy chọn):**
   ```powershell
   docker compose logs -f monitor-worker notification-service sensor-simulator
   ```

4. **Chạy `Dashboard.Client` trên máy cục bộ để xem cảnh báo realtime và tra cứu:**
   ```powershell
   dotnet run --project src/Dashboard.Client
   ```

5. **Dừng toàn bộ hệ thống:**
   ```powershell
   docker compose down
   ```
   *(Thêm `-v` nếu muốn xóa sạch dữ liệu PostgreSQL đã lưu.)*

## Các API chính (`Sensor.Api`)

- `POST /sensors` — Đăng ký cảm biến mới
- `GET /sensors` — Lấy danh sách tất cả cảm biến
- `POST /sensors/{id}/readings` — Gửi một bản ghi đo mới
- `GET /sensors/{id}/readings/latest` — Xem bản ghi đo gần nhất
- `GET /sensors/{id}/readings?from={iso}&to={iso}` — Xem lịch sử đo theo khoảng thời gian

## Biến môi trường cấu hình chính

| Biến | Áp dụng cho | Giá trị mẫu trong Docker |
| :--- | :--- | :--- |
| `ConnectionStrings__DefaultConnection` | `Sensor.Api`, `Monitor.Worker` | `Host=postgres;Port=5432;Database=sensor_monitoring;Username=admin;Password=password123` |
| `RabbitMq__Host` / `Port` / `Username` / `Password` | `Sensor.Api`, `Monitor.Worker`, `Notification.Service` | `rabbitmq` / `5672` / `guest` / `guest` |
| `SENSOR_API_URL` | `Sensor.SimulatorClient`, `Dashboard.Client` | `http://sensor-api:8080` (`http://localhost:5013` trên host) |
| `SIMULATOR_INTERVAL_SECONDS` | `Sensor.SimulatorClient` | `3` |
| `NOTIFICATION_HUB_URL` | `Dashboard.Client` | `http://localhost:5122/hubs/alerts` |
