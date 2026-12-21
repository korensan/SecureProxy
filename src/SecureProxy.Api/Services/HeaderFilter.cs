namespace SecureProxy.Api.Services;

// Copies only allowed headers. Never copies hop-by-hop or secret headers.
public static class HeaderFilter
{
    private static readonly HashSet<string> Blocked = new(StringComparer.OrdinalIgnoreCase)
    {
        "Authorization",
        "Cookie",
        "Set-Cookie",
        "Connection",
        "Keep-Alive",
        "Proxy-Authenticate",
        "Proxy-Authorization",
        "TE",
        "Trailer",
        "Transfer-Encoding",
        "Upgrade",
        "Host",
        "Content-Length"
    };

    public static bool CanForward(string headerName)
    {
        return !Blocked.Contains(headerName);
    }
}
