using Microsoft.EntityFrameworkCore;
using SecureProxy.Api.Data;
using SecureProxy.Api.Services;

// This file starts the server.

var builder = WebApplication.CreateBuilder(args);

// Add our API classes, including ProxyController.
builder.Services.AddControllers();

// Connect Entity Framework to SQL Server.
builder.Services.AddDbContext<ProxyDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("ProxyDatabase")));

// Reuse HTTP connections to destination servers.
builder.Services.AddHttpClient("destinations", client =>
{
    // Timeout is set per destination with a cancellation token.
    client.Timeout = Timeout.InfiniteTimeSpan;
});

// Make ProxyService available so the controller can get it.
builder.Services.AddSingleton<ConfigurationKeySource>();
builder.Services.AddScoped<ProxyService>();

var app = builder.Build();

if (!app.Environment.IsEnvironment("Testing"))
{
    app.UseHttpsRedirection();
}

app.UseAuthorization();

// Connect URLs like /api/proxy/execute to the right method.
app.MapControllers();

app.Run();

// Used by WebApplicationFactory in tests.
public partial class Program;
