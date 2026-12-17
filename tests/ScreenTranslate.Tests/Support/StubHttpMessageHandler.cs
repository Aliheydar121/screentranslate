using System.Net;
using System.Text;

namespace ScreenTranslate.Tests.Support;

internal sealed record CapturedRequest(HttpMethod Method, Uri Uri, string? Authorization, string Body);

internal sealed class StubHttpMessageHandler : HttpMessageHandler
{
    private readonly Func<CapturedRequest, HttpResponseMessage> _responder;

    public StubHttpMessageHandler(Func<CapturedRequest, HttpResponseMessage> responder)
    {
        _responder = responder;
    }

    public List<CapturedRequest> Requests { get; } = [];

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    public static HttpResponseMessage Status(HttpStatusCode status) => new(status);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        var authorization = request.Headers.TryGetValues("Authorization", out var values) ? values.FirstOrDefault() : null;
        var captured = new CapturedRequest(request.Method, request.RequestUri!, authorization, body);
        Requests.Add(captured);
        cancellationToken.ThrowIfCancellationRequested();
        return _responder(captured);
    }
}

/// <summary>Handler that never answers on its own; used to exercise timeouts and cancellation.</summary>
internal sealed class HangingHandler : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken);
        return new HttpResponseMessage(HttpStatusCode.OK);
    }
}
