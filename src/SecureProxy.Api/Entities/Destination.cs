namespace SecureProxy.Api.Entities;

// A destination is another server we are allowed to call.
public class Destination
{
    public int Id { get; set; }

    public required string Name { get; set; }

    // Example: https://customers.internal
    public required string BaseUrl { get; set; }

    public bool IsEnabled { get; set; } = true;

    // How long we wait for that server, in seconds
    public int TimeoutSeconds { get; set; } = 30;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
