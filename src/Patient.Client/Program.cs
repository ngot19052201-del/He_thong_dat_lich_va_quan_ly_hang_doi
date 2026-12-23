using System.Net;
using System.Net.Http.Json;
using Clinic.Contracts;

var builder = WebApplication.CreateBuilder(args);

var apiBaseUrl = builder.Configuration["Api:BaseUrl"] ?? "http://localhost:5000";
var publicHubUrl = builder.Configuration["Notification:PublicHubUrl"] ?? "http://localhost:5001/hubs/queue";

builder.Services.AddHttpClient("AppointmentApi", client =>
{
    client.BaseAddress = new Uri(apiBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(10);
});

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/config", () => Results.Ok(new { notificationHubUrl = publicHubUrl }));

app.MapGet("/api/doctors", async (IHttpClientFactory factory, CancellationToken ct) =>
    await ForwardGetAsync<List<DoctorDto>>(factory, "/doctors", ct));

app.MapGet("/api/doctors/{id:int}/slots", async (int id, IHttpClientFactory factory, CancellationToken ct) =>
    await ForwardGetAsync<List<TimeSlotDto>>(factory, $"/doctors/{id}/slots", ct));

app.MapPost("/api/appointments", async (
    CreateAppointmentRequest request,
    IHttpClientFactory factory,
    HttpContext context,
    CancellationToken ct) =>
{
    var http = factory.CreateClient("AppointmentApi");
    var response = await http.PostAsJsonAsync("/appointments", request, ct);

    if (response.StatusCode == HttpStatusCode.Accepted)
    {
        var created = await response.Content.ReadFromJsonAsync<AppointmentDto>(ct);
        if (response.Headers.Location is not null)
        {
            context.Response.Headers.Location = response.Headers.Location.ToString();
        }
        return Results.Json(created, statusCode: StatusCodes.Status202Accepted);
    }

    return await ForwardErrorAsync(response, ct);
});

app.MapGet("/api/appointments/{id:guid}", async (Guid id, IHttpClientFactory factory, CancellationToken ct) =>
    await ForwardGetAsync<AppointmentDto>(factory, $"/appointments/{id}", ct));

app.MapDelete("/api/appointments/{id:guid}", async (Guid id, IHttpClientFactory factory, CancellationToken ct) =>
{
    var http = factory.CreateClient("AppointmentApi");
    var response = await http.DeleteAsync($"/appointments/{id}", ct);

    if (response.StatusCode == HttpStatusCode.NoContent)
    {
        return Results.NoContent();
    }

    return await ForwardErrorAsync(response, ct);
});

app.MapGet("/api/queues/{doctorId:int}", async (int doctorId, IHttpClientFactory factory, CancellationToken ct) =>
    await ForwardGetAsync<DoctorQueueStatusDto>(factory, $"/queues/{doctorId}", ct));

app.MapPost("/api/doctors/{id:int}/next-turn", async (int id, IHttpClientFactory factory, CancellationToken ct) =>
{
    var http = factory.CreateClient("AppointmentApi");
    var response = await http.PostAsync($"/doctors/{id}/next-turn", content: null, ct);

    if (response.IsSuccessStatusCode)
    {
        var data = await response.Content.ReadFromJsonAsync<DoctorQueueStatusDto>(ct);
        return Results.Ok(data);
    }

    return await ForwardErrorAsync(response, ct);
});

app.Run();

static async Task<IResult> ForwardGetAsync<T>(IHttpClientFactory factory, string uri, CancellationToken ct)
{
    var http = factory.CreateClient("AppointmentApi");
    var response = await http.GetAsync(uri, ct);

    // Check StatusCode BEFORE reading body (Bai 2 rule)
    if (response.IsSuccessStatusCode)
    {
        var data = await response.Content.ReadFromJsonAsync<T>(ct);
        return Results.Ok(data);
    }

    return await ForwardErrorAsync(response, ct);
}

static async Task<IResult> ForwardErrorAsync(HttpResponseMessage response, CancellationToken ct)
{
    ApiError? error = null;
    try
    {
        error = await response.Content.ReadFromJsonAsync<ApiError>(ct);
    }
    catch
    {
        // Non-JSON or empty error body from upstream
    }

    return Results.Json(
        error ?? new ApiError("UPSTREAM_ERROR", $"Loi tu may chu ({(int)response.StatusCode})."),
        statusCode: (int)response.StatusCode);
}
