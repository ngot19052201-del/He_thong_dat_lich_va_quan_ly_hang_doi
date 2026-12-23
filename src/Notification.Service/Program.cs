using Notification.Service;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.AddSimpleConsole(options =>
{
    options.TimestampFormat = "HH:mm:ss.fff ";
    options.SingleLine = true;
});

builder.Services.AddSignalR();

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.SetIsOriginAllowed(_ => true)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials());
});

builder.Services.AddHostedService<RabbitMqEventConsumer>();

var app = builder.Build();
app.UseCors();

app.MapGet("/", () => Results.Ok(new
{
    service = "Notification.Service",
    status = "running",
    hub = "/hubs/queue"
}));

app.MapGet("/health", () => Results.Ok(new { status = "Healthy" }));

app.MapHub<QueueHub>("/hubs/queue");

app.Run();
