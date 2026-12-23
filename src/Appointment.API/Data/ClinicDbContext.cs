using Microsoft.EntityFrameworkCore;

namespace Appointment.API.Data;

public sealed class ClinicDbContext(DbContextOptions<ClinicDbContext> options) : DbContext(options)
{
    public DbSet<DoctorEntity> Doctors => Set<DoctorEntity>();
    public DbSet<TimeSlotEntity> TimeSlots => Set<TimeSlotEntity>();
    public DbSet<DoctorQueueCounterEntity> DoctorQueueCounters => Set<DoctorQueueCounterEntity>();
    public DbSet<AppointmentEntity> Appointments => Set<AppointmentEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<DoctorEntity>(entity =>
        {
            entity.ToTable("doctors");
            entity.HasKey(d => d.Id);
            entity.Property(d => d.FullName).HasMaxLength(120).IsRequired();
            entity.Property(d => d.Specialty).HasMaxLength(120).IsRequired();
            entity.Property(d => d.RoomNumber).HasMaxLength(30).IsRequired();
        });

        modelBuilder.Entity<TimeSlotEntity>(entity =>
        {
            entity.ToTable("time_slots");
            entity.HasKey(s => s.Id);
            entity.Property(s => s.StartTime).HasMaxLength(10).IsRequired();
            entity.Property(s => s.EndTime).HasMaxLength(10).IsRequired();
            entity.HasIndex(s => new { s.DoctorId, s.SlotDate, s.StartTime }).IsUnique();
            entity.HasOne(s => s.Doctor)
                .WithMany(d => d.TimeSlots)
                .HasForeignKey(s => s.DoctorId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DoctorQueueCounterEntity>(entity =>
        {
            entity.ToTable("doctor_queue_counters");
            entity.HasKey(c => new { c.DoctorId, c.QueueDate });
        });

        modelBuilder.Entity<AppointmentEntity>(entity =>
        {
            entity.ToTable("appointments");
            entity.HasKey(a => a.Id);
            entity.Property(a => a.PatientName).HasMaxLength(120).IsRequired();
            entity.Property(a => a.PatientPhone).HasMaxLength(30).IsRequired();
            entity.Property(a => a.SymptomNote).HasMaxLength(500);
            entity.Property(a => a.Status).HasMaxLength(30).IsRequired();

            entity.HasIndex(a => new { a.DoctorId, a.QueueDate, a.QueueNumber })
                .IsUnique()
                .HasFilter("\"QueueNumber\" IS NOT NULL");

            entity.HasOne(a => a.Doctor)
                .WithMany(d => d.Appointments)
                .HasForeignKey(a => a.DoctorId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(a => a.Slot)
                .WithMany(s => s.Appointments)
                .HasForeignKey(a => a.SlotId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    public static async Task SeedAsync(ClinicDbContext db, CancellationToken ct = default)
    {
        if (await db.Doctors.AnyAsync(ct))
        {
            return;
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        var now = DateTimeOffset.UtcNow;

        var doctors = new List<DoctorEntity>
        {
            new()
            {
                FullName = "BS. Nguyen Van An",
                Specialty = "Noi tong quat",
                RoomNumber = "P.101",
                CurrentServingNumber = 0,
                IsActive = true,
                UpdatedAt = now,
                TimeSlots =
                [
                    new() { SlotDate = today, StartTime = "08:00", EndTime = "09:00", MaxCapacity = 5, BookedCount = 0 },
                    new() { SlotDate = today, StartTime = "09:00", EndTime = "10:00", MaxCapacity = 5, BookedCount = 0 },
                    new() { SlotDate = today, StartTime = "14:00", EndTime = "15:00", MaxCapacity = 5, BookedCount = 0 }
                ]
            },
            new()
            {
                FullName = "BS. Tran Thi Binh",
                Specialty = "Tai Mui Hong",
                RoomNumber = "P.202",
                CurrentServingNumber = 0,
                IsActive = true,
                UpdatedAt = now,
                TimeSlots =
                [
                    new() { SlotDate = today, StartTime = "08:30", EndTime = "09:30", MaxCapacity = 4, BookedCount = 0 },
                    new() { SlotDate = today, StartTime = "10:00", EndTime = "11:00", MaxCapacity = 4, BookedCount = 0 }
                ]
            },
            new()
            {
                FullName = "BS. Le Minh Cuong",
                Specialty = "Nhi khoa",
                RoomNumber = "P.305",
                CurrentServingNumber = 0,
                IsActive = true,
                UpdatedAt = now,
                TimeSlots =
                [
                    new() { SlotDate = today, StartTime = "13:30", EndTime = "14:30", MaxCapacity = 6, BookedCount = 0 },
                    new() { SlotDate = today, StartTime = "15:00", EndTime = "16:00", MaxCapacity = 6, BookedCount = 0 }
                ]
            }
        };

        db.Doctors.AddRange(doctors);
        await db.SaveChangesAsync(ct);
    }
}
