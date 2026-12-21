namespace SecureProxy.Api.Entities;

// One allowed parameter for an operation.
public class ParameterRule
{
    public int Id { get; set; }

    public int OperationId { get; set; }

    public Operation Operation { get; set; } = null!;

    // JSON field name, for example urlId
    public required string Name { get; set; }

    public bool IsRequired { get; set; }

    // string, number, or boolean
    public required string DataType { get; set; }

    public int? MaxLength { get; set; }

    // Path, Query, or Body
    public required string Location { get; set; }
}
