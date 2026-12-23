using System.Text;
using System.Text.Json;
using Clinic.Contracts;
using Microsoft.EntityFrameworkCore;
using Queue.Worker.Data;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Queue.Worker;

public sealed class QueueAssignWorker(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<QueueAssignWorker> logger) : BackgroundService
{
    private readonly ushort _prefetchCount = ushort.TryParse(configuration["Worker:PrefetchCount"], out var p) && p > 0
        ? p
        : (ushort)1;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var connection = await ConnectWithRetryAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

        await channel.QueueDeclareAsync(
            queue: MessagingNames.QueueAssignQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);

        await channel.ExchangeDeclareAsync(
            exchange: MessagingNames.QueueEventsExchange,
            type: ExchangeType.Fanout,
            durable: true,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);

        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: _prefetchCount,
            global: false,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            AssignQueueNumberCommand? command;
            try
            {
                var json = Encoding.UTF8.GetString(ea.Body.Span);
                command = JsonSerializer.Deserialize<AssignQueueNumberCommand>(json);
            }
            catch (JsonException ex)
            {
                logger.LogWarning(ex, "[Queue.Worker] Thong diep JSON hong, loai bo (nack requeue=false).");
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, stoppingToken);
                return;
            }

            if (command is null || command.AppointmentId == Guid.Empty)
            {
                logger.LogWarning("[Queue.Worker] Thong diep rong hoac thieu AppointmentId, loai bo (nack requeue=false).");
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, stoppingToken);
                return;
            }

            try
            {
                var evt = await AssignQueueNumberAsync(command, stoppingToken);
                if (evt is not null)
                {
                    var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(evt));
                    var props = new BasicProperties
                    {
                        ContentType = "application/json",
                        MessageId = Guid.NewGuid().ToString(),
                        Persistent = true
                    };

                    await channel.BasicPublishAsync(
                        exchange: MessagingNames.QueueEventsExchange,
                        routingKey: string.Empty,
                        mandatory: false,
                        basicProperties: props,
                        body: body,
                        cancellationToken: stoppingToken);

                    logger.LogInformation(
                        "[Queue.Worker] Da cap so {QueueNumber} cho Appointment {AppointmentId} (Doctor={DoctorId}, Status=Confirmed) va phat QueueUpdatedEvent.",
                        evt.QueueNumber, evt.AppointmentId, evt.DoctorId);
                }

                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, stoppingToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex,
                    "[Queue.Worker] Loi tam thoi khi xu ly Appointment {AppointmentId}, tra lai hang doi (nack requeue=true).",
                    command.AppointmentId);
                await Task.Delay(TimeSpan.FromMilliseconds(500), stoppingToken);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true, stoppingToken);
            }
        };

        await channel.BasicConsumeAsync(
            queue: MessagingNames.QueueAssignQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        logger.LogInformation("[Queue.Worker] Dang lang nghe hang doi {Queue} (PrefetchCount={Prefetch})...",
            MessagingNames.QueueAssignQueue, _prefetchCount);

        await Task.Delay(Timeout.Infinite, stoppingToken);
    }

    private async Task<IConnection> ConnectWithRetryAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = configuration["RabbitMQ:HostName"] ?? "localhost",
            Port = int.TryParse(configuration["RabbitMQ:Port"], out var port) ? port : 5672,
            UserName = configuration["RabbitMQ:UserName"] ?? "guest",
            Password = configuration["RabbitMQ:Password"] ?? "guest",
            AutomaticRecoveryEnabled = true,
            NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
        };

        var attempt = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            attempt++;
            try
            {
                var conn = await factory.CreateConnectionAsync("Queue.Worker", stoppingToken);
                logger.LogInformation("[Queue.Worker] Da ket noi RabbitMQ ({Host}:{Port}).", factory.HostName, factory.Port);
                return conn;
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex,
                    "[Queue.Worker] Chua ket noi duoc RabbitMQ (lan {Attempt}), thu lai sau 3 giay...",
                    attempt);
                await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
            }
        }

        throw new OperationCanceledException(stoppingToken);
    }

    private async Task<QueueUpdatedEvent?> AssignQueueNumberAsync(
        AssignQueueNumberCommand command,
        CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<WorkerDbContext>();

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var appointment = await db.Appointments.FirstOrDefaultAsync(a => a.Id == command.AppointmentId, ct);
        if (appointment is null)
        {
            logger.LogWarning("[Queue.Worker] Khong tim thay Appointment {AppointmentId} trong DB, bo qua.", command.AppointmentId);
            await tx.RollbackAsync(ct);
            return null;
        }

        if (appointment.QueueNumber.HasValue || appointment.Status == "Cancelled")
        {
            logger.LogInformation("[Queue.Worker] Appointment {AppointmentId} da co so hoac da huy, bo qua.", command.AppointmentId);
            await tx.RollbackAsync(ct);
            return null;
        }

        var assignedNumbers = await db.Database
            .SqlQueryRaw<int>(
                """
                INSERT INTO doctor_queue_counters ("DoctorId", "QueueDate", "LastAssignedNumber")
                VALUES ({0}, {1}, 1)
                ON CONFLICT ("DoctorId", "QueueDate")
                DO UPDATE SET "LastAssignedNumber" = doctor_queue_counters."LastAssignedNumber" + 1
                RETURNING "LastAssignedNumber"
                """,
                appointment.DoctorId,
                appointment.QueueDate)
            .ToListAsync(ct);

        var queueNumber = assignedNumbers[0];
        var now = DateTimeOffset.UtcNow;

        appointment.QueueNumber = queueNumber;
        appointment.Status = "Confirmed";
        appointment.UpdatedAt = now;

        var currentServing = await db.Doctors
            .AsNoTracking()
            .Where(d => d.Id == appointment.DoctorId)
            .Select(d => d.CurrentServingNumber)
            .FirstOrDefaultAsync(ct);

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new QueueUpdatedEvent(
            appointment.DoctorId,
            appointment.Id,
            queueNumber,
            currentServing,
            appointment.Status,
            "QueueNumberAssigned",
            now);
    }
}
