namespace Clinic.Contracts;

/// <summary>
/// Shared queue, exchange, and SignalR group naming conventions across services.
/// </summary>
public static class MessagingNames
{
    public const string QueueAssignQueue = "clinic.queue.assign";
    public const string QueueEventsExchange = "clinic.queue.events";
    public const string NotificationQueue = "clinic.notifications.queue";
}

/// <summary>
/// Generates consistent SignalR group names per doctor.
/// </summary>
public static class QueueGroups
{
    public static string ForDoctor(int doctorId) => ForDoctor(doctorId.ToString());
    public static string ForDoctor(string doctorId) => $"doctor:{doctorId}";
}

/// <summary>
/// Unified API error contract for 4xx/5xx business responses.
/// </summary>
public sealed record ApiError(string Code, string Message);

// --- REST DTOs ---

public sealed record DoctorDto(
    int Id,
    string FullName,
    string Specialty,
    string RoomNumber,
    int CurrentServingNumber,
    bool IsActive);

public sealed record TimeSlotDto(
    int Id,
    int DoctorId,
    DateOnly SlotDate,
    string StartTime,
    string EndTime,
    int MaxCapacity,
    int BookedCount,
    int RemainingSpots);

/// <summary>
/// Input DTO for creating an appointment. Client cannot specify Id, Status, or QueueNumber.
/// </summary>
public sealed record CreateAppointmentRequest(
    int DoctorId,
    int SlotId,
    string PatientName,
    string PatientPhone,
    string? SymptomNote);

public sealed record AppointmentDto(
    Guid Id,
    int DoctorId,
    string DoctorName,
    int SlotId,
    DateOnly SlotDate,
    string StartTime,
    string EndTime,
    string PatientName,
    string PatientPhone,
    string? SymptomNote,
    int? QueueNumber,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record QueueItemDto(
    Guid AppointmentId,
    string PatientName,
    int? QueueNumber,
    string Status,
    string StartTime,
    string EndTime);

public sealed record DoctorQueueStatusDto(
    int DoctorId,
    string DoctorName,
    string RoomNumber,
    int CurrentServingNumber,
    int WaitingCount,
    IReadOnlyList<QueueItemDto> Items,
    DateTimeOffset RetrievedAt);

// --- RabbitMQ Messages ---

public sealed record AssignQueueNumberCommand(
    Guid AppointmentId,
    int DoctorId,
    int SlotId,
    DateTimeOffset RequestedAt);

public sealed record QueueUpdatedEvent(
    int DoctorId,
    Guid AppointmentId,
    int? QueueNumber,
    int CurrentServingNumber,
    string Status,
    string EventType,
    DateTimeOffset UpdatedAt);
