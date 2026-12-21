using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SecureProxy.Api.Data;
using SecureProxy.Api.Entities;

namespace SecureProxy.Api.Tests;

public sealed class ProxyApiFactory : WebApplicationFactory<Program>
{
    public RecordingHandler Destination { get; } = new();

    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureServices(services =>
        {
            var remove = services
                .Where(descriptor =>
                    descriptor.ServiceType == typeof(DbContextOptions<ProxyDbContext>) ||
                    descriptor.ServiceType == typeof(ProxyDbContext))
                .ToList();

            foreach (var descriptor in remove)
            {
                services.Remove(descriptor);
            }

            _connection.Open();
            services.AddDbContext<ProxyDbContext>(options => options.UseSqlite(_connection));

            using (var setup = new ProxyDbContext(
                       new DbContextOptionsBuilder<ProxyDbContext>().UseSqlite(_connection).Options))
            {
                setup.Database.EnsureCreated();
            }

            services.AddHttpClient("destinations")
                .ConfigurePrimaryHttpMessageHandler(() => Destination)
                .SetHandlerLifetime(Timeout.InfiniteTimeSpan);
        });
    }

    public async Task ResetAsync()
    {
        Destination.Reset();

        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ProxyDbContext>();

        db.RequestLogs.RemoveRange(db.RequestLogs);
        db.HeaderRules.RemoveRange(db.HeaderRules);
        db.ParameterRules.RemoveRange(db.ParameterRules);
        db.Operations.RemoveRange(db.Operations);
        db.Destinations.RemoveRange(db.Destinations);
        db.EncryptionProfiles.RemoveRange(db.EncryptionProfiles);
        await db.SaveChangesAsync();

        var now = DateTimeOffset.UtcNow;
        var live = new Destination
        {
            Name = "customers",
            BaseUrl = "http://destination.test",
            IsEnabled = true,
            TimeoutSeconds = 30,
            CreatedAt = now,
            UpdatedAt = now
        };
        var slow = new Destination
        {
            Name = "slow",
            BaseUrl = "http://destination.test",
            IsEnabled = true,
            TimeoutSeconds = 1,
            CreatedAt = now,
            UpdatedAt = now
        };
        var off = new Destination
        {
            Name = "off",
            BaseUrl = "http://destination.test",
            IsEnabled = false,
            TimeoutSeconds = 30,
            CreatedAt = now,
            UpdatedAt = now
        };
        db.Destinations.AddRange(live, slow, off);
        await db.SaveChangesAsync();

        var profile = new EncryptionProfile { Name = "local", KeyName = "local" };
        db.EncryptionProfiles.Add(profile);
        await db.SaveChangesAsync();

        var get = MakeOperation("customer.get", live.Id, "GET", "/customers/{urlId}");
        var disabled = MakeOperation("customer.off", live.Id, "GET", "/customers/{urlId}");
        disabled.IsEnabled = false;
        var deadDest = MakeOperation("customer.dead-dest", off.Id, "GET", "/customers/{urlId}");
        var badMethod = MakeOperation("customer.bad-method", live.Id, "FOO", "/customers/{urlId}");
        var encrypted = MakeOperation("customer.secret", live.Id, "GET", "/customers/{urlId}");
        encrypted.RequiresEncryption = true;
        encrypted.EncryptionProfileId = profile.Id;
        var headers = MakeOperation("customer.headers", live.Id, "GET", "/customers/{urlId}");
        var timed = MakeOperation("customer.slow", slow.Id, "GET", "/customers/{urlId}");
        var openParams = MakeOperation("customer.open", live.Id, "GET", "/customers/{urlId}");
        openParams.AllowUnknownParameters = true;

        db.Operations.AddRange(get, disabled, deadDest, badMethod, encrypted, headers, timed, openParams);
        await db.SaveChangesAsync();

        db.ParameterRules.Add(new ParameterRule
        {
            OperationId = get.Id,
            Name = "urlId",
            IsRequired = true,
            DataType = "string",
            MaxLength = 64,
            Location = "Path"
        });
        db.HeaderRules.Add(new HeaderRule
        {
            OperationId = headers.Id,
            Name = "X-Correlation-Id"
        });
        await db.SaveChangesAsync();
    }

    private static Operation MakeOperation(string key, int destinationId, string method, string path)
    {
        var now = DateTimeOffset.UtcNow;
        return new Operation
        {
            Key = key,
            DestinationId = destinationId,
            HttpMethod = method,
            Path = path,
            IsEnabled = true,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _connection.Dispose();
        }

        base.Dispose(disposing);
    }
}
