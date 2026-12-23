using Microsoft.EntityFrameworkCore;
using Queue.Worker;
using Queue.Worker.Data;

var builder = Host.CreateApplicationBuilder(args);

builder.Logging.AddSimpleConsole(options =>
{
    options.TimestampFormat = "HH:mm:ss.fff ";
    options.SingleLine = true;
});

var connectionString = builder.Configuration.GetConnectionString("ClinicDb")
    ?? throw new InvalidOperationException("ConnectionStrings:ClinicDb is not configured.");

builder.Services.AddDbContext<WorkerDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddHostedService<QueueAssignWorker>();

var host = builder.Build();
host.Run();
