namespace SecureProxy.Api.Models;

public class UpdateOperationRequest
{
    public bool IsEnabled { get; set; }

    // Must match the current RowVersion, or the update is rejected.
    public required byte[] RowVersion { get; set; }
}
