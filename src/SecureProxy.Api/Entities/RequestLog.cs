namespace SecureProxy.Api.Entities;

// One row per execute attempt. No request bodies. No secrets.
public class RequestLog
{
    public long Id { get; set; }

    public required string CorrelationId { get; set; }

    public required string OperationKey { get; set; }

    public int? DestinationId { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public int? DurationMs { get; set; }

    public bool Forwarded { get; set; }

    public int? UpstreamStatusCode { get; set; }

    public int ProxyStatusCode { get; set; }

    // Rejected, Success, UpstreamError, Timeout, ConnectionFailure, Unavailable
    public required string Outcome { get; set; }

    public string? Reason { get; set; }
}
