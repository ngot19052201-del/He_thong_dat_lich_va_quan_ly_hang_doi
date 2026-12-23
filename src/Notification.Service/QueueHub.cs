using Clinic.Contracts;
using Microsoft.AspNetCore.SignalR;

namespace Notification.Service;

public sealed class QueueHub(ILogger<QueueHub> logger) : Hub
{
    public async Task JoinDoctorQueue(string doctorId)
    {
        var groupName = QueueGroups.ForDoctor(doctorId);
        await Groups.AddToGroupAsync(Context.ConnectionId, groupName);
        logger.LogInformation("[Notification.Service] [Hub] Connection {ConnectionId} da tham gia nhom {Group}",
            Context.ConnectionId, groupName);
    }

    public async Task LeaveDoctorQueue(string doctorId)
    {
        var groupName = QueueGroups.ForDoctor(doctorId);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, groupName);
        logger.LogInformation("[Notification.Service] [Hub] Connection {ConnectionId} da roi nhom {Group}",
            Context.ConnectionId, groupName);
    }
}
