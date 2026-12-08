using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClaimsPlatform.Api.Claims;
using ClaimsPlatform.Api.Identity;
using ClaimsPlatform.Api.Reference;

namespace ClaimsPlatform.Api.IntegrationTests;

public static class TestApi
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static async Task<HttpClient> ClientForAsync(this ApiFactory api, Guid userId)
    {
        var client = api.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/dev-login", new { userId });
        login.EnsureSuccessStatusCode();
        var body = await login.Content.ReadFromJsonAsync<DevLoginResponse>(Json);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.Token);
        return client;
    }

    public static SubmitClaimRequest MotorClaim(string marketCode = "MKT-A", decimal amount = 1250.50m) =>
        new(marketCode, ClaimLine.Motor, IncidentType.Collision, new DateOnly(2026, 11, 1),
            "Rear-ended at a junction.", "Main Street", amount, "POL-1001", "AB12 CDE", null);

    public static async Task<HttpResponseMessage> SubmitAsync(this HttpClient client, SubmitClaimRequest request, Guid? key = null)
    {
        var message = new HttpRequestMessage(HttpMethod.Post, "/api/claims")
        {
            Content = JsonContent.Create(request, options: Json),
        };
        message.Headers.Add(ClaimEndpoints.IdempotencyKeyHeader, (key ?? Guid.NewGuid()).ToString());
        return await client.SendAsync(message);
    }

    public static Task<HttpResponseMessage> PostJsonAsync(this HttpClient client, string url, object body) =>
        client.PostAsync(url, JsonContent.Create(body, options: Json));

    public static async Task<string?> ErrorCodeAsync(this HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>(Json))!.Extensions["code"]?.ToString();

    public static async Task<IEnumerable<string>> ErrorFieldsAsync(this HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ValidationProblemDetails>(Json))!.Errors.Keys;

    public static async Task<T> ReadAsync<T>(this HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>(Json))!;
}
