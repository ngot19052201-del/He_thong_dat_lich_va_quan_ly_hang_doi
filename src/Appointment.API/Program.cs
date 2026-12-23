using Appointment.API;
using Appointment.API.Data;
using Clinic.Contracts;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.AddSimpleConsole(options =>
{
    options.TimestampFormat = "HH:mm:ss.fff ";
    options.SingleLine = true;
});

var connectionString = builder.Configuration.GetConnectionString("ClinicDb")
    ?? throw new InvalidOperationException("ConnectionStrings:ClinicDb is not configured.");

builder.Services.AddDbContext<ClinicDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddSingleton<RabbitMqPublisher>();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.SetIsOriginAllowed(_ => true)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials());
});

var app = builder.Build();
app.UseCors();
app.UseSwagger();
app.UseSwaggerUI();

// Run EF Core Migrations + Seed sample doctors/slots on startup
await InitializeDatabaseAsync(app.Services, app.Logger);

// GET / : kiểm tra dịch vụ đang chạy
app.MapGet("/", () => Results.Ok(new
{
    service = "Appointment.API",
    status = "running",
    swagger = "/swagger"
}));

// GET /health : kiểm tra kết nối DB và RabbitMQ
app.MapGet("/health", async (ClinicDbContext db, RabbitMqPublisher publisher, CancellationToken ct) =>
{
    var dbOk = await db.Database.CanConnectAsync(ct);
    var mqOk = await publisher.IsHealthyAsync(ct);
    return dbOk && mqOk
        ? Results.Ok(new { status = "Healthy", database = dbOk, rabbitmq = mqOk })
        : Results.Json(new { status = "Unhealthy", database = dbOk, rabbitmq = mqOk }, statusCode: 503);
});

// GET /doctors : danh sách bác sĩ và lượt đang phục vụ
app.MapGet("/doctors", async (ClinicDbContext db, CancellationToken ct) =>
{
    var doctors = await db.Doctors
        .AsNoTracking()
        .OrderBy(d => d.Id)
        .Select(d => new DoctorDto(
            d.Id,
            d.FullName,
            d.Specialty,
            d.RoomNumber,
            d.CurrentServingNumber,
            d.IsActive))
        .ToListAsync(ct);

    return Results.Ok(doctors);
});

// GET /doctors/{id:int}/slots : các khung giờ của bác sĩ
app.MapGet("/doctors/{id:int}/slots", async (int id, ClinicDbContext db, CancellationToken ct) =>
{
    var doctorExists = await db.Doctors.AsNoTracking().AnyAsync(d => d.Id == id, ct);
    if (!doctorExists)
    {
        return Results.NotFound(new ApiError("DOCTOR_NOT_FOUND", $"Khong tim thay bac si co ma {id}."));
    }

    var slots = await db.TimeSlots
        .AsNoTracking()
        .Where(s => s.DoctorId == id)
        .OrderBy(s => s.SlotDate)
        .ThenBy(s => s.StartTime)
        .Select(s => new TimeSlotDto(
            s.Id,
            s.DoctorId,
            s.SlotDate,
            s.StartTime,
            s.EndTime,
            s.MaxCapacity,
            s.BookedCount,
            Math.Max(0, s.MaxCapacity - s.BookedCount)))
        .ToListAsync(ct);

    return Results.Ok(slots);
});

// POST /appointments : đặt lịch khám, lưu Status="Pending", gửi RabbitMQ và trả 202 Accepted
app.MapPost("/appointments", async (
    CreateAppointmentRequest request,
    ClinicDbContext db,
    RabbitMqPublisher publisher,
    ILogger<Program> logger,
    CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.PatientName) || string.IsNullOrWhiteSpace(request.PatientPhone))
    {
        return Results.BadRequest(new ApiError(
            "INVALID_APPOINTMENT",
            "Ho ten va so dien thoai benh nhan khong duoc de trong."));
    }

    var doctor = await db.Doctors.AsNoTracking().FirstOrDefaultAsync(d => d.Id == request.DoctorId, ct);
    if (doctor is null)
    {
        return Results.NotFound(new ApiError("DOCTOR_NOT_FOUND", $"Khong tim thay bac si co ma {request.DoctorId}."));
    }

    var slot = await db.TimeSlots.AsNoTracking()
        .FirstOrDefaultAsync(s => s.Id == request.SlotId && s.DoctorId == request.DoctorId, ct);
    if (slot is null)
    {
        return Results.NotFound(new ApiError(
            "SLOT_NOT_FOUND",
            $"Khong tim thay khung gio {request.SlotId} cua bac si {request.DoctorId}."));
    }

    await using var tx = await db.Database.BeginTransactionAsync(ct);

    var updatedRows = await db.TimeSlots
        .Where(s => s.Id == request.SlotId && s.BookedCount < s.MaxCapacity)
        .ExecuteUpdateAsync(setters => setters
            .SetProperty(s => s.BookedCount, s => s.BookedCount + 1), ct);

    if (updatedRows == 0)
    {
        await tx.RollbackAsync(ct);
        return Results.Conflict(new ApiError("SLOT_ALREADY_BOOKED", "Khung gio da het cho."));
    }

    var now = DateTimeOffset.UtcNow;
    var appointment = new AppointmentEntity
    {
        Id = Guid.NewGuid(),
        DoctorId = doctor.Id,
        SlotId = slot.Id,
        QueueDate = slot.SlotDate,
        PatientName = request.PatientName.Trim(),
        PatientPhone = request.PatientPhone.Trim(),
        SymptomNote = request.SymptomNote?.Trim(),
        QueueNumber = null,
        Status = "Pending",
        CreatedAt = now,
        UpdatedAt = now
    };

    db.Appointments.Add(appointment);
    await db.SaveChangesAsync(ct);

    try
    {
        await publisher.PublishAssignCommandAsync(
            new AssignQueueNumberCommand(appointment.Id, doctor.Id, slot.Id, now),
            ct);
        await tx.CommitAsync(ct);
    }
    catch (Exception ex)
    {
        await tx.RollbackAsync(ct);
        logger.LogError(ex, "[Appointment.API] Khong the gui yeu cau cap so toi RabbitMQ cho lich hen {Id}", appointment.Id);
        return Results.Json(
            new ApiError("BROKER_UNAVAILABLE", "He thong hang doi tam thoi gian doan. Vui long thu lai."),
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    logger.LogInformation(
        "[Appointment.API] Da tiep nhan lich hen {AppointmentId} (Doctor={DoctorId}, Slot={SlotId}, Status=Pending)",
        appointment.Id, doctor.Id, slot.Id);

    var dto = ToDto(appointment, doctor, slot);
    return Results.Accepted($"/appointments/{appointment.Id}", dto);
});

// GET /appointments/{id:guid} : tra cứu chi tiết một lịch hẹn (nguồn sự thật)
app.MapGet("/appointments/{id:guid}", async (Guid id, ClinicDbContext db, CancellationToken ct) =>
{
    var appointment = await db.Appointments
        .AsNoTracking()
        .Include(a => a.Doctor)
        .Include(a => a.Slot)
        .FirstOrDefaultAsync(a => a.Id == id, ct);

    return appointment is null
        ? Results.NotFound(new ApiError("APPOINTMENT_NOT_FOUND", $"Khong tim thay lich hen {id}."))
        : Results.Ok(ToDto(appointment, appointment.Doctor, appointment.Slot));
});

// DELETE /appointments/{id:guid} : hủy lịch hẹn, giải phóng slot và phát sự kiện
app.MapDelete("/appointments/{id:guid}", async (
    Guid id,
    ClinicDbContext db,
    RabbitMqPublisher publisher,
    ILogger<Program> logger,
    CancellationToken ct) =>
{
    var appointment = await db.Appointments
        .Include(a => a.Doctor)
        .FirstOrDefaultAsync(a => a.Id == id, ct);

    if (appointment is null)
    {
        return Results.NotFound(new ApiError("APPOINTMENT_NOT_FOUND", $"Khong tim thay lich hen {id}."));
    }

    if (appointment.Status is "Cancelled" or "Completed")
    {
        return Results.Conflict(new ApiError(
            "CANNOT_CANCEL",
            $"Lich hen dang o trang thai '{appointment.Status}', khong the huy."));
    }

    await using var tx = await db.Database.BeginTransactionAsync(ct);

    appointment.Status = "Cancelled";
    appointment.UpdatedAt = DateTimeOffset.UtcNow;

    await db.TimeSlots
        .Where(s => s.Id == appointment.SlotId && s.BookedCount > 0)
        .ExecuteUpdateAsync(setters => setters
            .SetProperty(s => s.BookedCount, s => s.BookedCount - 1), ct);

    await db.SaveChangesAsync(ct);
    await tx.CommitAsync(ct);

    logger.LogInformation(
        "[Appointment.API] Da huy lich hen {AppointmentId} (Doctor={DoctorId}, QueueNumber={QueueNumber})",
        appointment.Id, appointment.DoctorId, appointment.QueueNumber);

    try
    {
        await publisher.PublishQueueUpdatedEventAsync(new QueueUpdatedEvent(
            appointment.DoctorId,
            appointment.Id,
            appointment.QueueNumber,
            appointment.Doctor.CurrentServingNumber,
            appointment.Status,
            "AppointmentCancelled",
            appointment.UpdatedAt), ct);
    }
    catch (Exception ex)
    {
        logger.LogWarning(ex, "[Appointment.API] Da huy lich hen {Id} nhung khong phat duoc su kien RabbitMQ", appointment.Id);
    }

    return Results.NoContent();
});

// GET /queues/{doctorId:int} : trạng thái hàng đợi hiện tại của bác sĩ
app.MapGet("/queues/{doctorId:int}", async (int doctorId, ClinicDbContext db, CancellationToken ct) =>
{
    var doctor = await db.Doctors.AsNoTracking().FirstOrDefaultAsync(d => d.Id == doctorId, ct);
    if (doctor is null)
    {
        return Results.NotFound(new ApiError("DOCTOR_NOT_FOUND", $"Khong tim thay bac si co ma {doctorId}."));
    }

    return Results.Ok(await BuildQueueStatusDtoAsync(doctor, db, ct));
});

// POST /doctors/{id:int}/next-turn : bác sĩ gọi lượt tiếp theo, cập nhật DB và phát sự kiện
app.MapPost("/doctors/{id:int}/next-turn", async (
    int id,
    ClinicDbContext db,
    RabbitMqPublisher publisher,
    ILogger<Program> logger,
    CancellationToken ct) =>
{
    var doctor = await db.Doctors.FirstOrDefaultAsync(d => d.Id == id, ct);
    if (doctor is null)
    {
        return Results.NotFound(new ApiError("DOCTOR_NOT_FOUND", $"Khong tim thay bac si co ma {id}."));
    }

    var now = DateTimeOffset.UtcNow;

    await using var tx = await db.Database.BeginTransactionAsync(ct);

    var currentServing = await db.Appointments
        .Where(a => a.DoctorId == id && a.Status == "Serving")
        .OrderBy(a => a.QueueNumber)
        .FirstOrDefaultAsync(ct);

    if (currentServing is not null)
    {
        currentServing.Status = "Completed";
        currentServing.UpdatedAt = now;
    }

    var nextPatient = await db.Appointments
        .Where(a => a.DoctorId == id && a.Status == "Confirmed" && a.QueueNumber != null)
        .OrderBy(a => a.QueueNumber)
        .FirstOrDefaultAsync(ct);

    if (currentServing is null && nextPatient is null)
    {
        await tx.RollbackAsync(ct);
        return Results.Conflict(new ApiError("NO_WAITING_PATIENT", "Khong con benh nhan nao dang cho trong hang doi."));
    }

    Guid changedAppointmentId;
    int? changedQueueNumber;
    string changedStatus;

    if (nextPatient is not null)
    {
        nextPatient.Status = "Serving";
        nextPatient.UpdatedAt = now;
        doctor.CurrentServingNumber = nextPatient.QueueNumber!.Value;
        doctor.UpdatedAt = now;

        changedAppointmentId = nextPatient.Id;
        changedQueueNumber = nextPatient.QueueNumber;
        changedStatus = "Serving";
    }
    else
    {
        doctor.UpdatedAt = now;
        changedAppointmentId = currentServing!.Id;
        changedQueueNumber = currentServing.QueueNumber;
        changedStatus = "Completed";
    }

    await db.SaveChangesAsync(ct);
    await tx.CommitAsync(ct);

    logger.LogInformation(
        "[Appointment.API] Bac si {DoctorId} goi luot tiep theo: Serving={Serving}, Appointment={AppointmentId}, Status={Status}",
        doctor.Id, doctor.CurrentServingNumber, changedAppointmentId, changedStatus);

    try
    {
        await publisher.PublishQueueUpdatedEventAsync(new QueueUpdatedEvent(
            doctor.Id,
            changedAppointmentId,
            changedQueueNumber,
            doctor.CurrentServingNumber,
            changedStatus,
            "ServingUpdated",
            now), ct);
    }
    catch (Exception ex)
    {
        logger.LogWarning(ex, "[Appointment.API] Da cap nhat luot phuc vu cho bac si {DoctorId} nhung khong phat duoc su kien", id);
    }

    return Results.Ok(await BuildQueueStatusDtoAsync(doctor, db, ct));
});

app.Run();

static AppointmentDto ToDto(AppointmentEntity a, DoctorEntity d, TimeSlotEntity s) => new(
    a.Id,
    a.DoctorId,
    d.FullName,
    a.SlotId,
    s.SlotDate,
    s.StartTime,
    s.EndTime,
    a.PatientName,
    a.PatientPhone,
    a.SymptomNote,
    a.QueueNumber,
    a.Status,
    a.CreatedAt,
    a.UpdatedAt);

static async Task<DoctorQueueStatusDto> BuildQueueStatusDtoAsync(
    DoctorEntity doctor,
    ClinicDbContext db,
    CancellationToken ct)
{
    var items = await db.Appointments
        .AsNoTracking()
        .Include(a => a.Slot)
        .Where(a => a.DoctorId == doctor.Id && a.Status != "Cancelled" && a.Status != "Completed")
        .OrderBy(a => a.QueueNumber ?? int.MaxValue)
        .ThenBy(a => a.CreatedAt)
        .Select(a => new QueueItemDto(
            a.Id,
            a.PatientName,
            a.QueueNumber,
            a.Status,
            a.Slot.StartTime,
            a.Slot.EndTime))
        .ToListAsync(ct);

    var waitingCount = items.Count(i => i.Status is "Pending" or "Confirmed");

    return new DoctorQueueStatusDto(
        doctor.Id,
        doctor.FullName,
        doctor.RoomNumber,
        doctor.CurrentServingNumber,
        waitingCount,
        items,
        DateTimeOffset.UtcNow);
}

static async Task InitializeDatabaseAsync(IServiceProvider services, ILogger logger)
{
    for (var attempt = 1; attempt <= 10; attempt++)
    {
        try
        {
            using var scope = services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ClinicDbContext>();
            await db.Database.MigrateAsync();
            await ClinicDbContext.SeedAsync(db);
            logger.LogInformation("[Appointment.API] EF Core Migration & Seed hoan tat.");
            return;
        }
        catch (Exception ex) when (attempt < 10)
        {
            logger.LogWarning(ex, "[Appointment.API] Database chua san sang (lan thu {Attempt}/10), cho 3 giay...", attempt);
            await Task.Delay(TimeSpan.FromSeconds(3));
        }
    }
}
