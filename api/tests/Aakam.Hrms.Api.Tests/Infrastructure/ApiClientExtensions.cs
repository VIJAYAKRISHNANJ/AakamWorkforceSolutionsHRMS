using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Aakam.Hrms.Api.Endpoints;

namespace Aakam.Hrms.Api.Tests.Infrastructure;

public record Problem(string? Title, string? Detail, int? Status);

public static class ApiClientExtensions
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static HttpClient WithToken(this HttpClient client, string token)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public static Task<HttpResponseMessage> PostJsonAsync(this HttpClient client, string url, object? body = null) =>
        client.PostAsJsonAsync(url, body ?? new { }, Json);

    public static Task<HttpResponseMessage> PutJsonAsync(this HttpClient client, string url, object body) =>
        client.PutAsJsonAsync(url, body, Json);

    public static async Task<T> ReadAsync<T>(this HttpResponseMessage res) =>
        (await res.Content.ReadFromJsonAsync<T>(Json))!;

    public static async Task<Problem> ReadProblemAsync(this HttpResponseMessage res) =>
        (await res.Content.ReadFromJsonAsync<Problem>(Json))!;

    public static Task<HttpResponseMessage> RawLoginAsync(this HttpClient client, string username, string password) =>
        client.PostJsonAsync("/api/v1/auth/login", new { username, password });

    /// <summary>Signs in and fails the test if sign-in does not succeed.</summary>
    public static async Task<LoginResponse> LoginAsync(this HttpClient client, string username, string password)
    {
        var res = await client.RawLoginAsync(username, password);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return await res.ReadAsync<LoginResponse>();
    }
}

/// <summary>Shortcuts for setting up people in a test.</summary>
public static class Scenario
{
    public static string NewEmail(string prefix = "user") => $"{prefix}.{Guid.NewGuid():N}"[..(prefix.Length + 13)] + "@test.local";

    /// <summary>A client signed in as the test administrator (password already changed).</summary>
    public static async Task<HttpClient> AdminAsync(this ApiFactory app)
    {
        var client = app.CreateClient();
        var login = await client.LoginAsync(ApiFactory.AdminEmail, ApiFactory.AdminPassword);
        return client.WithToken(login.AccessToken);
    }

    /// <summary>Admin creates a user; returns the user and their one-time temporary password.</summary>
    public static async Task<TempPasswordResponse> CreateUserAsync(this ApiFactory app, string[] roles, string? email = null)
    {
        var admin = await app.AdminAsync();
        var res = await admin.PostJsonAsync("/api/v1/users", new { fullName = "Test Person", email = email ?? NewEmail(), roles });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return await res.ReadAsync<TempPasswordResponse>();
    }

    /// <summary>Creates a user, signs in with the temporary password and sets a real one. Returns a signed-in client.</summary>
    public static async Task<(HttpClient Client, UserListItem User, string Password)> ReadyUserAsync(this ApiFactory app, params string[] roles)
    {
        var created = await app.CreateUserAsync(roles);
        var client = app.CreateClient();
        var first = await client.LoginAsync(created.User.Email, created.TemporaryPassword);
        const string password = "Ready@Pass789";
        var changed = await client.WithToken(first.AccessToken).PostJsonAsync("/api/v1/auth/change-password",
            new { currentPassword = created.TemporaryPassword, newPassword = password });
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        var token = (await changed.ReadAsync<LoginResponse>()).AccessToken;
        return (client.WithToken(token), created.User, password);
    }
}
