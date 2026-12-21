using System.Net;
using System.Text;

namespace SecureProxy.Api.Tests;

// Fake destination. Remembers every request it got.
public sealed class RecordingHandler : HttpMessageHandler
{
    public List<RecordedRequest> Requests { get; } = [];

    public HttpStatusCode StatusCode { get; set; } = HttpStatusCode.OK;

    public string ResponseBody { get; set; } = """{"ok":true}""";

    public TimeSpan Delay { get; set; }

    public Exception? Throw { get; set; }

    public void Reset()
    {
        Requests.Clear();
        StatusCode = HttpStatusCode.OK;
        ResponseBody = """{"ok":true}""";
        Delay = TimeSpan.Zero;
        Throw = null;
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        string? body = null;
        if (request.Content is not null)
        {
            body = await request.Content.ReadAsStringAsync(cancellationToken);
        }

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var header in request.Headers)
        {
            headers[header.Key] = string.Join(",", header.Value);
        }

        Requests.Add(new RecordedRequest(request.Method.Method, request.RequestUri?.ToString() ?? "", body, headers));

        if (Throw is not null)
        {
            throw Throw;
        }

        if (Delay > TimeSpan.Zero)
        {
            await Task.Delay(Delay, cancellationToken);
        }

        return new HttpResponseMessage(StatusCode)
        {
            Content = new StringContent(ResponseBody, Encoding.UTF8, "application/json")
        };
    }

    // HttpClientFactory may dispose handlers. This one must stay alive for the test.
    protected override void Dispose(bool disposing)
    {
    }
}

public sealed record RecordedRequest(
    string Method,
    string Uri,
    string? Body,
    Dictionary<string, string> Headers);
