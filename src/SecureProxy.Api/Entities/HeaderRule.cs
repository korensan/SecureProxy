namespace SecureProxy.Api.Entities;

// One header we are allowed to copy to the destination.
public class HeaderRule
{
    public int Id { get; set; }

    public int OperationId { get; set; }

    public Operation Operation { get; set; } = null!;

    public required string Name { get; set; }
}
