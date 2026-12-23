using System;
using Appointment.API.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Appointment.API.Migrations;

[DbContext(typeof(ClinicDbContext))]
[Migration("20261223150000_InitialCreate")]
public partial class InitialCreate : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "doctor_queue_counters",
            columns: table => new
            {
                DoctorId = table.Column<int>(type: "integer", nullable: false),
                QueueDate = table.Column<DateOnly>(type: "date", nullable: false),
                LastAssignedNumber = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_doctor_queue_counters", x => new { x.DoctorId, x.QueueDate });
            });

        migrationBuilder.CreateTable(
            name: "doctors",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                FullName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                Specialty = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                RoomNumber = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                CurrentServingNumber = table.Column<int>(type: "integer", nullable: false),
                IsActive = table.Column<bool>(type: "boolean", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_doctors", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "time_slots",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                DoctorId = table.Column<int>(type: "integer", nullable: false),
                SlotDate = table.Column<DateOnly>(type: "date", nullable: false),
                StartTime = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                EndTime = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                MaxCapacity = table.Column<int>(type: "integer", nullable: false),
                BookedCount = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_time_slots", x => x.Id);
                table.ForeignKey(
                    name: "FK_time_slots_doctors_DoctorId",
                    column: x => x.DoctorId,
                    principalTable: "doctors",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "appointments",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                DoctorId = table.Column<int>(type: "integer", nullable: false),
                SlotId = table.Column<int>(type: "integer", nullable: false),
                QueueDate = table.Column<DateOnly>(type: "date", nullable: false),
                PatientName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                PatientPhone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                SymptomNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                QueueNumber = table.Column<int>(type: "integer", nullable: true),
                Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_appointments", x => x.Id);
                table.ForeignKey(
                    name: "FK_appointments_doctors_DoctorId",
                    column: x => x.DoctorId,
                    principalTable: "doctors",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_appointments_time_slots_SlotId",
                    column: x => x.SlotId,
                    principalTable: "time_slots",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_appointments_DoctorId_QueueDate_QueueNumber",
            table: "appointments",
            columns: new[] { "DoctorId", "QueueDate", "QueueNumber" },
            unique: true,
            filter: "\"QueueNumber\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_appointments_SlotId",
            table: "appointments",
            column: "SlotId");

        migrationBuilder.CreateIndex(
            name: "IX_time_slots_DoctorId_SlotDate_StartTime",
            table: "time_slots",
            columns: new[] { "DoctorId", "SlotDate", "StartTime" },
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "appointments");
        migrationBuilder.DropTable(name: "doctor_queue_counters");
        migrationBuilder.DropTable(name: "time_slots");
        migrationBuilder.DropTable(name: "doctors");
    }
}
