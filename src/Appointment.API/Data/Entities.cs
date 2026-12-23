namespace Appointment.API.Data;

public sealed class DoctorEntity
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Specialty { get; set; } = string.Empty;
    public string RoomNumber { get; set; } = string.Empty;
    public int CurrentServingNumber { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<TimeSlotEntity> TimeSlots { get; set; } = [];
    public List<AppointmentEntity> Appointments { get; set; } = [];
}

public sealed class TimeSlotEntity
{
    public int Id { get; set; }
    public int DoctorId { get; set; }
    public DateOnly SlotDate { get; set; }
    public string StartTime { get; set; } = string.Empty;
    public string EndTime { get; set; } = string.Empty;
    public int MaxCapacity { get; set; }
    public int BookedCount { get; set; }

    public DoctorEntity Doctor { get; set; } = null!;
    public List<AppointmentEntity> Appointments { get; set; } = [];
}

public sealed class DoctorQueueCounterEntity
{
    public int DoctorId { get; set; }
    public DateOnly QueueDate { get; set; }
    public int LastAssignedNumber { get; set; }
}

public sealed class AppointmentEntity
{
    public Guid Id { get; set; }
    public int DoctorId { get; set; }
    public int SlotId { get; set; }
    public DateOnly QueueDate { get; set; }
    public string PatientName { get; set; } = string.Empty;
    public string PatientPhone { get; set; } = string.Empty;
    public string? SymptomNote { get; set; }
    public int? QueueNumber { get; set; }
    public string Status { get; set; } = "Pending";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DoctorEntity Doctor { get; set; } = null!;
    public TimeSlotEntity Slot { get; set; } = null!;
}
