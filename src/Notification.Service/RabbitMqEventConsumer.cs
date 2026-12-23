using System.Text;
using System.Text.Json;
using Clinic.Contracts;
using Microsoft.AspNetCore.SignalR;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Notification.Service;

public sealed class RabbitMqEventConsumer(
    IConfiguration configuration,
    IHubContext<QueueHub> hubContext,
    ILogger<RabbitMqEventConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var connection = await ConnectWithRetryAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

        await channel.ExchangeDeclareAsync(
            exchange: MessagingNames.QueueEventsExchange,
            type: ExchangeType.Fanout,
            durable: true,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);

        await channel.QueueDeclareAsync(
            queue: MessagingNames.NotificationQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);

        await channel.QueueBindAsync(
            queue: MessagingNames.NotificationQueue,
            exchange: MessagingNames.QueueEventsExchange,
            routingKey: string.Empty,
            arguments: null,
            cancellationToken: stoppingToken);

        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false, cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            QueueUpdatedEvent? evt;
            try
            {
                var json = Encoding.UTF8.GetString(ea.Body.Span);
                evt = JsonSerializer.Deserialize<QueueUpdatedEvent>(json);
            }
            catch (JsonException ex)
            {
                logger.LogWarning(ex, "[Notification.Service] Su kien JSON hong, loai bo (nack requeue=false).");
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, stoppingToken);
                return;
            }

            if (evt is null || evt.DoctorId <= 0)
            {
                logger.LogWarning("[Notification.Service] Su kien rong hoac thieu DoctorId, loai bo (nack requeue=false).");
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, stoppingToken);
                return;
            }

            try
            {
                var groupName = QueueGroups.ForDoctor(evt.DoctorId);
                await hubContext.Clients.Group(groupName)
                    .SendAsync("QueueStatusChanged", evt, stoppingToken);

                logger.LogInformation(
                    "[Notification.Service] [Push] Gui QueueStatusChanged ({EventType}) toi nhom {Group}: Appointment={AppointmentId}, QueueNumber={QueueNumber}, Serving={Serving}, Status={Status}",
                    evt.EventType, groupName, evt.AppointmentId, evt.QueueNumber, evt.CurrentServingNumber, evt.Status);

                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, stoppingToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex,
                    "[Notification.Service] Loi khi day SignalR cho Doctor {DoctorId}, tra lai hang doi (nack requeue=true).",
                    evt.DoctorId);
                await Task.Delay(TimeSpan.FromMilliseconds(500), stoppingToken);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true, stoppingToken);
            }
        };

        await channel.BasicConsumeAsync(
            queue: MessagingNames.NotificationQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        logger.LogInformation("[Notification.Service] Dang lang nghe su kien tu {Exchange} -> {Queue}...",
            MessagingNames.QueueEventsExchange, MessagingNames.NotificationQueue);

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
                var conn = await factory.CreateConnectionAsync("Notification.Service", stoppingToken);
                logger.LogInformation("[Notification.Service] Da ket noi RabbitMQ ({Host}:{Port}).",
                    factory.HostName, factory.Port);
                return conn;
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex,
                    "[Notification.Service] Chua ket noi duoc RabbitMQ (lan {Attempt}), thu lai sau 3 giay...",
                    attempt);
                await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
            }
        }

        throw new OperationCanceledException(stoppingToken);
    }
}
