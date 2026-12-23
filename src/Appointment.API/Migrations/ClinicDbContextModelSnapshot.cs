using System;
using Appointment.API.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Appointment.API.Migrations;

[DbContext(typeof(ClinicDbContext))]
partial class ClinicDbContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder)
    {
        modelBuilder
            .HasAnnotation("ProductVersion", "10.0.0")
            .HasAnnotation("Relational:MaxIdentifierLength", 63);

        NpgsqlModelBuilderExtensions.UseIdentityByDefaultColumns(modelBuilder);

        modelBuilder.Entity("Appointment.API.Data.AppointmentEntity", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            b.Property<int>("DoctorId").HasColumnType("integer");
            b.Property<string>("PatientName").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.Property<string>("PatientPhone").IsRequired().HasMaxLength(30).HasColumnType("character varying(30)");
            b.Property<DateOnly>("QueueDate").HasColumnType("date");
            b.Property<int?>("QueueNumber").HasColumnType("integer");
            b.Property<int>("SlotId").HasColumnType("integer");
            b.Property<string>("Status").IsRequired().HasMaxLength(30).HasColumnType("character varying(30)");
            b.Property<string>("SymptomNote").HasMaxLength(500).HasColumnType("character varying(500)");
            b.Property<DateTimeOffset>("UpdatedAt").HasColumnType("timestamp with time zone");
            b.HasKey("Id");
            b.HasIndex("SlotId");
            b.HasIndex("DoctorId", "QueueDate", "QueueNumber").IsUnique().HasFilter("\"QueueNumber\" IS NOT NULL");
            b.ToTable("appointments", (string)null);
        });

        modelBuilder.Entity("Appointment.API.Data.DoctorEntity", b =>
        {
            b.Property<int>("Id").ValueGeneratedOnAdd().HasColumnType("integer");
            NpgsqlPropertyBuilderExtensions.UseIdentityByDefaultColumn(b.Property<int>("Id"));
            b.Property<int>("CurrentServingNumber").HasColumnType("integer");
            b.Property<string>("FullName").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.Property<bool>("IsActive").HasColumnType("boolean");
            b.Property<string>("RoomNumber").IsRequired().HasMaxLength(30).HasColumnType("character varying(30)");
            b.Property<string>("Specialty").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.Property<DateTimeOffset>("UpdatedAt").HasColumnType("timestamp with time zone");
            b.HasKey("Id");
            b.ToTable("doctors", (string)null);
        });

        modelBuilder.Entity("Appointment.API.Data.DoctorQueueCounterEntity", b =>
        {
            b.Property<int>("DoctorId").HasColumnType("integer");
            b.Property<DateOnly>("QueueDate").HasColumnType("date");
            b.Property<int>("LastAssignedNumber").HasColumnType("integer");
            b.HasKey("DoctorId", "QueueDate");
            b.ToTable("doctor_queue_counters", (string)null);
        });

        modelBuilder.Entity("Appointment.API.Data.TimeSlotEntity", b =>
        {
            b.Property<int>("Id").ValueGeneratedOnAdd().HasColumnType("integer");
            NpgsqlPropertyBuilderExtensions.UseIdentityByDefaultColumn(b.Property<int>("Id"));
            b.Property<int>("BookedCount").HasColumnType("integer");
            b.Property<int>("DoctorId").HasColumnType("integer");
            b.Property<string>("EndTime").IsRequired().HasMaxLength(10).HasColumnType("character varying(10)");
            b.Property<int>("MaxCapacity").HasColumnType("integer");
            b.Property<DateOnly>("SlotDate").HasColumnType("date");
            b.Property<string>("StartTime").IsRequired().HasMaxLength(10).HasColumnType("character varying(10)");
            b.HasKey("Id");
            b.HasIndex("DoctorId", "SlotDate", "StartTime").IsUnique();
            b.ToTable("time_slots", (string)null);
        });

        modelBuilder.Entity("Appointment.API.Data.AppointmentEntity", b =>
        {
            b.HasOne("Appointment.API.Data.DoctorEntity", "Doctor").WithMany("Appointments").HasForeignKey("DoctorId").OnDelete(DeleteBehavior.Restrict).IsRequired();
            b.HasOne("Appointment.API.Data.TimeSlotEntity", "Slot").WithMany("Appointments").HasForeignKey("SlotId").OnDelete(DeleteBehavior.Restrict).IsRequired();
            b.Navigation("Doctor");
            b.Navigation("Slot");
        });

        modelBuilder.Entity("Appointment.API.Data.TimeSlotEntity", b =>
        {
            b.HasOne("Appointment.API.Data.DoctorEntity", "Doctor").WithMany("TimeSlots").HasForeignKey("DoctorId").OnDelete(DeleteBehavior.Cascade).IsRequired();
            b.Navigation("Doctor");
        });

        modelBuilder.Entity("Appointment.API.Data.DoctorEntity", b =>
        {
            b.Navigation("Appointments");
            b.Navigation("TimeSlots");
        });

        modelBuilder.Entity("Appointment.API.Data.TimeSlotEntity", b =>
        {
            b.Navigation("Appointments");
        });
    }
}
