using System.Security.Cryptography;
using System.Text.Json;
using Aakam.Hrms.Api.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Aakam.Hrms.Api.Tests.Infrastructure;

/// <summary>
/// Starts the real API in memory against a brand-new PostgreSQL database, created for this test run and dropped after.
///
/// Which PostgreSQL server: the AAKAM_TEST_PG environment variable (a connection string without a database, used on
/// GitHub), otherwise the server and login in api/src/Aakam.Hrms.Api/appsettings.Local.json. That login needs the
/// CREATEDB right: ALTER ROLE aakam_dev CREATEDB;  Developer data is never touched.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string AdminEmail = "admin@test.local";
    public const string SeedPassword = "Seed@Pass123";
    /// <summary>The admin's password after the first-login change done in <see cref="InitializeAsync"/>.</summary>
    public const string AdminPassword = "Admin@Pass456";

    private readonly int _loginPerMinute;
    private readonly Dictionary<string, string?> _previousEnv = new();

    public string DatabaseName { get; } = "aakam_hrms_test_" + Guid.NewGuid().ToString("N")[..12];
    public string ConnectionString { get; private set; } = "";
    private string _serverConnection = "";

    public ApiFactory() : this(loginPerMinute: 1000) { }
    // Not public: xUnit needs a single public constructor on a shared fixture. Used by the rate-limit test.
    internal ApiFactory(int loginPerMinute) => _loginPerMinute = loginPerMinute;

    /// <summary>Every email the app sends during the tests, instead of a real mail server.</summary>
    public CapturingEmailTransport Emails { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureTestServices(services => services.AddSingleton<IEmailTransport>(Emails));
    }

    public async Task InitializeAsync()
    {
        _serverConnection = ServerConnectionString();
        await using (var conn = new NpgsqlConnection(WithDatabase(_serverConnection, "postgres")))
        {
            await conn.OpenAsync();
            try
            {
                await using var cmd = new NpgsqlCommand($"CREATE DATABASE \"{DatabaseName}\"", conn);
                await cmd.ExecuteNonQueryAsync();
            }
            catch (PostgresException e) when (e.SqlState == "42501")
            {
                throw new InvalidOperationException(
                    "The test login cannot create databases. Run once as postgres:  ALTER ROLE aakam_dev CREATEDB;", e);
            }
        }
        ConnectionString = WithDatabase(_serverConnection, DatabaseName);

        // The app reads these before it builds, so they are passed as environment variables
        SetEnv("ASPNETCORE_ENVIRONMENT", "Testing");
        SetEnv("ConnectionStrings__Default", ConnectionString);
        SetEnv("Jwt__SigningKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)));
        SetEnv("Seed__AdminEmail", AdminEmail);
        SetEnv("Seed__AdminName", "Test Admin");
        SetEnv("Seed__AdminPassword", SeedPassword);
        SetEnv("Database__MigrateAndSeedOnStartup", "true");
        SetEnv("RateLimit__LoginPerMinute", _loginPerMinute.ToString());
        SetEnv("App__PublicUrl", "http://hrms.test");

        _ = Server; // start now, while the variables above are in place
        RestoreEnv();

        // The seeded admin must replace the starting password before using admin features
        var client = CreateClient();
        var login = await client.LoginAsync(AdminEmail, SeedPassword);
        await client.WithToken(login.AccessToken).PostJsonAsync("/api/v1/auth/change-password",
            new { currentPassword = SeedPassword, newPassword = AdminPassword });
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await using var conn = new NpgsqlConnection(WithDatabase(_serverConnection, "postgres"));
        await conn.OpenAsync();
        // A PostgreSQL background worker (e.g. autovacuum) may briefly hold the database; FORCE cannot end those for a
        // non-superuser, so retry. A temporary test database left behind is harmless and does not fail the run.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{DatabaseName}\" WITH (FORCE)", conn);
                await cmd.ExecuteNonQueryAsync();
                return;
            }
            catch (PostgresException e) when (e.SqlState is "42501" or "55006" && attempt < 6)
            {
                await Task.Delay(500 * attempt);
            }
            catch (PostgresException e) when (e.SqlState is "42501" or "55006")
            {
                Console.WriteLine($"Could not drop test database {DatabaseName}: {e.MessageText}");
                return;
            }
        }
    }

    private void SetEnv(string name, string value)
    {
        if (!_previousEnv.ContainsKey(name)) _previousEnv[name] = Environment.GetEnvironmentVariable(name);
        Environment.SetEnvironmentVariable(name, value);
    }

    private void RestoreEnv()
    {
        foreach (var (name, value) in _previousEnv) Environment.SetEnvironmentVariable(name, value);
        _previousEnv.Clear();
    }

    private static string WithDatabase(string connection, string database) =>
        new NpgsqlConnectionStringBuilder(connection) { Database = database, Pooling = true }.ConnectionString;

    private static string ServerConnectionString()
    {
        var fromEnv = Environment.GetEnvironmentVariable("AAKAM_TEST_PG");
        if (!string.IsNullOrWhiteSpace(fromEnv)) return fromEnv;

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Aakam.Hrms.slnx"))) dir = dir.Parent;
        var local = dir is null ? null : Path.Combine(dir.FullName, "src", "Aakam.Hrms.Api", "appsettings.Local.json");
        if (local is null || !File.Exists(local))
            throw new InvalidOperationException("Set AAKAM_TEST_PG or create api/src/Aakam.Hrms.Api/appsettings.Local.json.");

        using var json = JsonDocument.Parse(File.ReadAllText(local));
        return json.RootElement.GetProperty("ConnectionStrings").GetProperty("Default").GetString()!;
    }
}

/// <summary>All API tests share one database and run one after another.</summary>
[CollectionDefinition(Name)]
public class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}
