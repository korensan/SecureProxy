namespace SecureProxy.Api.Models;

// Answer from ProxyService to the controller.
public class ProxyExecuteResult
{
    public int StatusCode { get; init; }

    public string? Error { get; init; }

    public bool FromUpstream { get; init; }

    public string? RawBody { get; init; }

    public string? ContentType { get; init; }

    public static ProxyExecuteResult Fail(int statusCode, string error) => new()
    {
        StatusCode = statusCode,
        Error = error
    };

    public static ProxyExecuteResult Upstream(int statusCode, string? body, string? contentType) => new()
    {
        StatusCode = statusCode,
        FromUpstream = true,
        RawBody = body,
        ContentType = contentType
    };
}
