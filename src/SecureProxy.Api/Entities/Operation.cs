namespace SecureProxy.Api.Entities;

// An operation is one allowed action, for example customer.get.
public class Operation
{
    public int Id { get; set; }

    // The key the caller sends as clientId
    public required string Key { get; set; }

    // Which destination this action belongs to
    public int DestinationId { get; set; }

    public Destination Destination { get; set; } = null!;

    // GET, POST, PUT, PATCH, or DELETE
    public required string HttpMethod { get; set; }

    // Path on the destination, for example /customers/{id}
    public required string Path { get; set; }

    public bool IsEnabled { get; set; } = true;

    // If false, extra JSON fields are rejected
    public bool AllowUnknownParameters { get; set; }

    // Max body size in bytes
    public int MaxRequestBytes { get; set; } = 16_384;

    public bool RequiresEncryption { get; set; }

    public int? EncryptionProfileId { get; set; }

    public EncryptionProfile? EncryptionProfile { get; set; }

    // Used later to detect two people changing the same row
    public byte[] RowVersion { get; set; } = [];

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<ParameterRule> ParameterRules { get; set; } = [];

    public ICollection<HeaderRule> HeaderRules { get; set; } = [];
}
