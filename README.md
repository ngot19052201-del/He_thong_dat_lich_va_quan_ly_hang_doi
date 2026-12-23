# Đề tài 09 — Hệ thống đặt lịch khám và quản lý hàng đợi

Hệ thống phân tán được xây dựng trên nền tảng **.NET 10 (C#)** theo chuẩn kiến trúc và quy ước lập trình của học phần **Phát triển ứng dụng phân tán**:
- **RESTful API** (`Appointment.API`)
- **Xử lý bất đồng bộ với RabbitMQ & Worker Service** (`Queue.Worker`)
- **Giao tiếp thời gian thực với SignalR** (`Notification.Service`)
- **Web App Client** (`Patient.Client`)
- **Cơ sở dữ liệu PostgreSQL 17** & **Docker Compose**

---

## 1. Sơ đồ kiến trúc tổng thể

```mermaid
flowchart LR
    Client["Patient.Client<br/>Web App (:5002)"]
    API["Appointment.API<br/>Minimal API (:5000)"]
    DB[("PostgreSQL 17<br/>(:5432)")]
    RMQ[("RabbitMQ<br/>(:5672 / :15672)")]
    Worker["Queue.Worker<br/>BackgroundService"]
    Notify["Notification.Service<br/>SignalR Hub (:5001)"]

    Client -- "REST (HTTP/JSON)<br/>202 Accepted / 200 / 204" --> API
    API -- "EF Core<br/>Transaction" --> DB
    API -- "BasicPublishAsync<br/>clinic.queue.assign" --> RMQ
    RMQ -- "BasicConsumeAsync<br/>(autoAck: false, prefetch: 1)" --> Worker
    Worker -- "FOR UPDATE Counter<br/>Status = Confirmed" --> DB
    Worker -- "Fanout Exchange<br/>clinic.queue.events" --> RMQ
    RMQ -- "clinic.notifications.queue" --> Notify
    Notify -- "SignalR Push<br/>Group: doctor:{id}" --> Client
```

### Vai trò từng cơ chế giao tiếp
1. **RESTful API đồng bộ (`Appointment.API`)**:
   - Đóng vai trò **nguồn sự thật (source of truth)** cho dữ liệu bác sĩ, khung giờ, lịch hẹn và hàng đợi.
   - Áp dụng DTO bất biến bằng `record`, tách biệt `CreateAppointmentRequest` (đầu vào) và `AppointmentDto` (đầu ra), chuẩn lỗi thống nhất `ApiError(Code, Message)` cho mã `400/404/409`.
   - `POST /appointments` trả về **`202 Accepted`** kèm header `Location` ngay sau khi lưu trạng thái `Pending` và đẩy lệnh vào RabbitMQ, không bắt người dùng chờ quá trình cấp số.
2. **RabbitMQ bất đồng bộ (`Queue.Worker`)**:
   - Tách rời thời gian (temporal decoupling) giữa việc nhận lịch và việc cấp số thứ tự.
   - Sử dụng `RabbitMQ.Client` v7.2.2 bất đồng bộ với `durable: true`, `Persistent = true`, `BasicQosAsync(prefetchCount: 1)` và xác nhận thủ công (`autoAck: false`) theo 3 nhánh: `BasicAckAsync` (xong), `BasicNackAsync(..., requeue: true)` (lỗi tạm thời), `BasicNackAsync(..., requeue: false)` (JSON hỏng).
   - Cấp số thứ tự an toàn đồng thời bằng câu lệnh nguyên tử `INSERT ... ON CONFLICT DO UPDATE ... RETURNING` trên PostgreSQL.
3. **SignalR thời gian thực (`Notification.Service`)**:
   - Lắng nghe `QueueUpdatedEvent` từ Fanout Exchange `clinic.queue.events` và dùng `IHubContext<QueueHub>` đẩy sự kiện `QueueStatusChanged` tới đúng nhóm `doctor:{doctorId}`.
   - Client sử dụng `WithAutomaticReconnect()`; tuân thủ nguyên tắc **"SignalR đẩy nhanh, REST là nguồn sự thật"** (khi nhận thông báo hoặc sau khi nối lại, client gọi lại REST `GET` để đồng bộ dữ liệu chuẩn).

---

## 2. Cấu trúc Solution

```text
├── ClinicQueueSystem.slnx
├── docker-compose.yml
├── requests.http
├── README.md
└── src/
    ├── Clinic.Contracts/          # Hằng số Queue/Exchange/Group, ApiError, DTOs, Commands, Events
    ├── Appointment.API/           # Minimal API + Swagger + EF Core Migrations/Seed + RabbitMQ Publisher
    ├── Queue.Worker/              # Worker Service cấp số thứ tự & phát QueueUpdatedEvent
    ├── Notification.Service/      # SignalR Hub (/hubs/queue) + RabbitMQ Fanout Consumer
    └── Patient.Client/            # Web App giao diện Bệnh nhân & Điều phối Bác sĩ
```

---

## 3. Hướng dẫn cài đặt, build và chạy hệ thống

### Yêu cầu môi trường
- **Docker Desktop** (đang chạy với WSL 2 / Linux containers)
- Hoặc **.NET 10 SDK** (để build/kiểm thử cục bộ)

### Chạy toàn bộ hệ thống bằng Docker Compose
```powershell
docker compose up --build -d
```

Theo dõi luồng log qua các container:
```powershell
docker compose logs -f appointment-api queue-worker notification-service
```

Các địa chỉ truy cập sau khi khởi động:
- **Giao diện Web (`Patient.Client`)**: http://localhost:5002
- **Swagger UI (`Appointment.API`)**: http://localhost:5000/swagger
- **Notification SignalR Hub**: http://localhost:5001/hubs/queue
- **RabbitMQ Management UI**: http://localhost:15672 (tài khoản `guest` / `guest`)
- **PostgreSQL**: `localhost:5432` (DB: `clinic_queue`, user: `clinic_user`, pass: `clinic_pass`)

Kiểm thử API bằng VS Code extension **REST Client** với tệp [requests.http](file:///d:/code_demo/DUAN/requests.http).

---

## 4. Thí nghiệm phân tán & Chịu lỗi

| # | Thao tác thí nghiệm | Lệnh thực hiện | Kết quả quan sát được | Giải thích cơ chế |
|---|---|---|---|---|
| **1** | **Tắt `queue-worker` khi đặt lịch** | `docker compose stop queue-worker` → Đặt lịch trên Web / `requests.http` → Kiểm tra RabbitMQ UI (`15672`) → `docker compose start queue-worker` | `POST /appointments` vẫn trả **`202 Accepted`** (`Status = Pending`). Trên RabbitMQ UI tab *Queues*, `clinic.queue.assign` có **`Ready > 0`**. Khi bật lại worker, các lịch hẹn tự động được cấp số và đổi sang `Confirmed`. | **Tách rời thời gian (Temporal Decoupling)** + `durable: true` & `Persistent = true` giúp message không mất khi worker tạm dừng. |
| **2** | **Tắt `notification-service` tạm thời** | Mở Web tại `http://localhost:5002` → `docker compose stop notification-service` → chờ 3s → `docker compose start notification-service` | Badge góc phải chuyển sang **Đang kết nối lại SignalR...**. Khi service bật lại, client tự động nối lại (**Đã kết nối SignalR**), tự động `JoinDoctorQueue` và gọi lại REST `GET /queues/{doctorId}` để đồng bộ. | `WithAutomaticReconnect()` tự động kết nối lại với `ConnectionId` mới; client vào lại group và dùng **REST làm nguồn sự thật** để không bị lỡ cập nhật trong lúc rớt mạng. |
| **3** | **Chạy 2 `queue-worker` song song** | `docker compose up -d --scale queue-worker=2` → Gửi nhiều yêu cầu đặt lịch liên tiếp → `docker compose logs -f queue-worker` | Các message được chia đều giữa 2 container worker (mỗi lịch hẹn chỉ được xử lý bởi đúng 1 worker). Số thứ tự `QueueNumber` tăng tuần tự `1, 2, 3...`, **không trùng lặp**. | Mô hình **Competing Consumers** kết hợp `BasicQosAsync(prefetchCount: 1)` chia đều tải; câu lệnh `INSERT ... ON CONFLICT DO UPDATE` trong transaction PostgreSQL khóa dòng an toàn đồng thời. |
