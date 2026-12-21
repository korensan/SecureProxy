using Microsoft.EntityFrameworkCore;
using SecureProxy.Api.Data;
using SecureProxy.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();

builder.Services.AddDbContext<ProxyDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("ProxyDatabase")));

builder.Services.AddHttpClient("destinations", client =>
{
    // Per-destination timeout is applied with a CancellationToken in ProxyService.
    client.Timeout = Timeout.InfiniteTimeSpan;
});

builder.Services.AddSingleton<ConfigurationKeySource>();
builder.Services.AddScoped<ProxyService>();

var app = builder.Build();

if (!app.Environment.IsEnvironment("Testing"))
{
    app.UseHttpsRedirection();
}

app.UseAuthorization();

app.MapControllers();

app.Run();

public partial class Program;
