using Microsoft.EntityFrameworkCore;

namespace Queue.Worker.Data;

public sealed class WorkerDbContext(DbContextOptions<WorkerDbContext> options) : DbContext(options)
{
    public DbSet<DoctorRecord> Doctors => Set<DoctorRecord>();
    public DbSet<AppointmentRecord> Appointments => Set<AppointmentRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<DoctorRecord>(entity =>
        {
            entity.ToTable("doctors");
            entity.HasKey(d => d.Id);
        });

        modelBuilder.Entity<AppointmentRecord>(entity =>
        {
            entity.ToTable("appointments");
            entity.HasKey(a => a.Id);
        });
    }
}

public sealed class DoctorRecord
{
    public int Id { get; set; }
    public int CurrentServingNumber { get; set; }
}

public sealed class AppointmentRecord
{
    public Guid Id { get; set; }
    public int DoctorId { get; set; }
    public DateOnly QueueDate { get; set; }
    public int? QueueNumber { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTimeOffset UpdatedAt { get; set; }
}
