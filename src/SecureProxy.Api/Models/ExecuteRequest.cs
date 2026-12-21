using System.Text.Json;

namespace SecureProxy.Api.Models;

// The data we get in the request.
public class ExecuteRequest
{
    // Action name, for example customer.get
    public required string ClientId { get; set; }

    // Extra data for this action
    public JsonElement Json { get; set; }
}
