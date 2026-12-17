using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ScreenTranslate.Core.Abstractions;
using ScreenTranslate.Core.Translation;
using ScreenTranslate.Tests.Support;

namespace ScreenTranslate.Tests.Unit;

public class DeepLTranslatorTests
{
    private const string FreeKey = "test-key-123:fx";
    private const string OkJson = """{"translations":[{"detected_source_language":"EN","text":"Hallo Welt"}]}""";

    private static TranslationRequest Request(string text = "Hello world", string? source = "EN", string target = "DE") =>
        new(text, source, target);

    private static (DeepLTranslator Translator, StubHttpMessageHandler Handler, List<TimeSpan> Delays) Create(
        Func<CapturedRequest, HttpResponseMessage> responder,
        string? key = FreeKey,
        TimeSpan? timeout = null)
    {
        var handler = new StubHttpMessageHandler(responder);
        var delays = new List<TimeSpan>();
        var translator = new DeepLTranslator(
            () => key,
            new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan },
            log: null,
            timeout: timeout,
            delay: (delay, _) =>
            {
                delays.Add(delay);
                return Task.CompletedTask;
            });
        return (translator, handler, delays);
    }

    [Fact]
    public async Task Translate_SendsExpectedRequest_AndParsesResponse()
    {
        var (translator, handler, delays) = Create(_ => StubHttpMessageHandler.Json(OkJson));

        var response = await translator.TranslateAsync(Request(), CancellationToken.None);

        Assert.Equal("Hallo Welt", response.TranslatedText);
        Assert.Equal("EN", response.DetectedSourceLanguage);
        Assert.Empty(delays);

        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal(DeepLTranslator.FreeEndpoint, sent.Uri.ToString());
        Assert.Equal("DeepL-Auth-Key test-key-123:fx", sent.Authorization);

        using var body = JsonDocument.Parse(sent.Body);
        Assert.Equal("Hello world", body.RootElement.GetProperty("text")[0].GetString());
        Assert.Equal("DE", body.RootElement.GetProperty("target_lang").GetString());
        Assert.Equal("EN", body.RootElement.GetProperty("source_lang").GetString());
    }

    [Fact]
    public async Task Translate_WithProKey_UsesProEndpoint_AndTrimsKey()
    {
        var (translator, handler, _) = Create(_ => StubHttpMessageHandler.Json(OkJson), key: "  pro-key-999  ");

        await translator.TranslateAsync(Request(), CancellationToken.None);

        var sent = Assert.Single(handler.Requests);
        Assert.Equal(DeepLTranslator.ProEndpoint, sent.Uri.ToString());
        Assert.Equal("DeepL-Auth-Key pro-key-999", sent.Authorization);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task Translate_WithoutSourceLanguage_OmitsSourceLangField(string? source)
    {
        var (translator, handler, _) = Create(_ => StubHttpMessageHandler.Json(OkJson));

        await translator.TranslateAsync(Request(source: source), CancellationToken.None);

        using var body = JsonDocument.Parse(Assert.Single(handler.Requests).Body);
        Assert.False(body.RootElement.TryGetProperty("source_lang", out _));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Translate_MissingKey_ThrowsMissingApiKey_WithoutSendingRequest(string? key)
    {
        var (translator, handler, _) = Create(_ => StubHttpMessageHandler.Json(OkJson), key: key);

        var ex = await Assert.ThrowsAsync<TranslationProviderException>(() => translator.TranslateAsync(Request(), CancellationToken.None));

        Assert.Equal(TranslationErrorCode.MissingApiKey, ex.Code);
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Translate_EmptyText_ThrowsInvalidInput_WithoutSendingRequest(string text)
    {
        var (translator, handler, _) = Create(_ => StubHttpMessageHandler.Json(OkJson));

        var ex = await Assert.ThrowsAsync<TranslationProviderException>(() => translator.TranslateAsync(Request(text: text), CancellationToken.None));

        Assert.Equal(TranslationErrorCode.InvalidInput, ex.Code);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Translate_EmptyTargetLanguage_ThrowsInvalidInput()
    {
        var (translator, handler, _) = Create(_ => StubHttpMessageHandler.Json(OkJson));

        var ex = await Assert.ThrowsAsync<TranslationProviderException>(() => translator.TranslateAsync(Request(target: "  "), CancellationToken.None));

        Assert.Equal(TranslationErrorCode.InvalidInput, ex.Code);
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, TranslationErrorCode.InvalidInput, 1)]
    [InlineData(HttpStatusCode.Forbidden, TranslationErrorCode.InvalidApiKey, 1)]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, TranslationErrorCode.InvalidInput, 1)]
    [InlineData(HttpStatusCode.NotFound, TranslationErrorCode.ServiceUnavailable, 1)]
    [InlineData(HttpStatusCode.TooManyRequests, TranslationErrorCode.RateLimited, 2)]
    [InlineData((HttpStatusCode)456, TranslationErrorCode.QuotaExceeded, 1)]
    [InlineData(HttpStatusCode.InternalServerError, TranslationErrorCode.ServiceUnavailable, 2)]
    [InlineData(HttpStatusCode.ServiceUnavailable, TranslationErrorCode.ServiceUnavailable, 2)]
    public async Task Translate_MapsHttpStatusCodes_AndRetriesOnlyRetryableOnes(
        HttpStatusCode status, TranslationErrorCode expectedCode, int expectedRequests)
    {
        var (translator, handler, delays) = Create(_ => StubHttpMessageHandler.Status(status));

        var ex = await Assert.ThrowsAsync<TranslationProviderException>(() => translator.TranslateAsync(Request(), CancellationToken.None));

        Assert.Equal(expectedCode, ex.Code);
        Assert.Equal(expectedRequests, handler.Requests.Count);
        Assert.Equal(expectedRequests - 1, delays.Count);
        Assert.DoesNotContain(FreeKey, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Translate_RetriesOnceOn500_ThenSucceeds()
    {
        var responses = new Queue<Func<HttpResponseMessage>>(
        [
            () => StubHttpMessageHandler.Status(HttpStatusCode.InternalServerError),
            () => StubHttpMessageHandler.Json(OkJson),
        ]);
        var (translator, handler, delays) = Create(_ => responses.Dequeue()());

        var response = await translator.TranslateAsync(Request(), CancellationToken.None);

        Assert.Equal("Hallo Welt", response.TranslatedText);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(TimeSpan.FromMilliseconds(250), Assert.Single(delays));
    }

    [Fact]
    public async Task Translate_RateLimitedTwice_ThrowsRateLimited()
    {
        var (translator, handler, delays) = Create(_ => StubHttpMessageHandler.Status(HttpStatusCode.TooManyRequests));

        var ex = await Assert.ThrowsAsync<TranslationProviderException>(() => translator.TranslateAsync(Request(), CancellationToken.None));

        Assert.Equal(TranslationErrorCode.RateLimited, ex.Code);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Single(delays);
    }

    [Fact]
    public async Task Translate_HonorsRetryAfterHeader_CappedAtTwoSeconds()
    {
        var responses = new Queue<Func<HttpResponseMessage>>(
        [
            () =>
            {
                var response = StubHttpMessageHandler.Status(HttpStatusCode.TooManyRequests);
                response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(30));
                return response;
            },
            () => StubHttpMessageHandler.Json(OkJson),
        ]);
        var (translator, handler, delays) = Create(_ => responses.Dequeue()());

        var response = await translator.TranslateAsync(Request(), CancellationToken.None);

        Assert.Equal("Hallo Welt", response.TranslatedText);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(TimeSpan.FromSeconds(2), Assert.Single(delays));
    }

    [Fact]
    public async Task Translate_NetworkError_RetriesOnce_ThenThrowsNetworkUnavailable()
    {
        var (translator, handler, delays) = Create(_ => throw new HttpRequestException("simulated outage"));

        var ex = await Assert.ThrowsAsync<TranslationProviderException>(() => translator.TranslateAsync(Request(), CancellationToken.None));

        Assert.Equal(TranslationErrorCode.NetworkUnavailable, ex.Code);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Single(delays);
    }

    [Fact]
    public async Task Translate_RequestTimeout_ThrowsTimeout_WithoutRetrying()
    {
        var handler = new HangingHandler();
        var translator = new DeepLTranslator(
            () => FreeKey,
            new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan },
            timeout: TimeSpan.FromMilliseconds(80));

        var ex = await Assert.ThrowsAsync<TranslationProviderException>(() => translator.TranslateAsync(Request(), CancellationToken.None));

        Assert.Equal(TranslationErrorCode.Timeout, ex.Code);
    }

    [Fact]
    public async Task Translate_UserCancellation_PropagatesOperationCanceled()
    {
        var handler = new HangingHandler();
        var translator = new DeepLTranslator(
            () => FreeKey,
            new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan },
            timeout: TimeSpan.FromSeconds(10));
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(60));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => translator.TranslateAsync(Request(), cts.Token));
    }

    [Fact]
    public async Task Translate_PreCancelledToken_SendsNoRequest()
    {
        var (translator, handler, _) = Create(_ => StubHttpMessageHandler.Json(OkJson));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => translator.TranslateAsync(Request(), cts.Token));

        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("""{"translations":[]}""")]
    [InlineData("""{"translations":[{"text":null}]}""")]
    [InlineData("""{}""")]
    public async Task Translate_MalformedOrEmptyResponse_ThrowsServiceUnavailable(string payload)
    {
        var (translator, _, _) = Create(_ => StubHttpMessageHandler.Json(payload));

        var ex = await Assert.ThrowsAsync<TranslationProviderException>(() => translator.TranslateAsync(Request(), CancellationToken.None));

        Assert.Equal(TranslationErrorCode.ServiceUnavailable, ex.Code);
    }
}
