using System.Text;
using System.Text.Json;
using ScreenTranslate.Core.Abstractions;

namespace ScreenTranslate.Core.Translation;

/// <summary>
/// DeepL REST adapter (POST /v2/translate, JSON). Free keys (suffix ":fx") use the api-free host,
/// all other keys use the Pro host. Retries at most once for 429, 5xx and transient network errors,
/// honoring Retry-After (capped at 2 s). Never logs request/response bodies or the API key.
/// </summary>
public sealed class DeepLTranslator : ITranslationProvider
{
    public const string FreeEndpoint = "https://api-free.deepl.com/v2/translate";
    public const string ProEndpoint = "https://api.deepl.com/v2/translate";

    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan DefaultRetryDelay = TimeSpan.FromMilliseconds(250);

    private readonly Func<string?> _apiKeyProvider;
    private readonly HttpClient _httpClient;
    private readonly ILog? _log;
    private readonly TimeSpan _timeout;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    public DeepLTranslator(
        Func<string?> apiKeyProvider,
        HttpClient httpClient,
        ILog? log = null,
        TimeSpan? timeout = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _apiKeyProvider = apiKeyProvider ?? throw new ArgumentNullException(nameof(apiKeyProvider));
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _log = log;
        _timeout = timeout ?? DefaultTimeout;
        _delay = delay ?? Task.Delay;
    }

    public string Id => "deepl";

    public async Task<TranslationResponse> TranslateAsync(TranslationRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var key = _apiKeyProvider()?.Trim();
        if (string.IsNullOrEmpty(key))
        {
            throw new TranslationProviderException(TranslationErrorCode.MissingApiKey, "Add your DeepL API key in Settings.");
        }

        var text = request.Text?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            throw new TranslationProviderException(TranslationErrorCode.InvalidInput, "There is no text to translate.");
        }

        if (string.IsNullOrWhiteSpace(request.TargetLanguageCode))
        {
            throw new TranslationProviderException(TranslationErrorCode.InvalidInput, "Choose a target language in Settings.");
        }

        var endpoint = EndpointFor(key);
        var requestBody = JsonSerializer.Serialize(
            new DeepLTranslateRequest
            {
                Text = [text],
                TargetLang = request.TargetLanguageCode,
                SourceLang = string.IsNullOrWhiteSpace(request.SourceLanguageCode) ? null : request.SourceLanguageCode,
            },
            DeepLJsonContext.Default.DeepLTranslateRequest);

        for (var attempt = 0; ; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            TimeSpan? retryDelay = null;

            using (var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                timeoutCts.CancelAfter(_timeout);
                try
                {
                    using var httpRequest = new HttpRequestMessage(HttpMethod.Post, endpoint);
                    httpRequest.Headers.TryAddWithoutValidation("Authorization", "DeepL-Auth-Key " + key);
                    httpRequest.Content = new StringContent(requestBody, Encoding.UTF8, "application/json");

                    using var response = await _httpClient
                        .SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                        .ConfigureAwait(false);

                    if (response.IsSuccessStatusCode)
                    {
                        var payload = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
                        return ParseResponse(payload);
                    }

                    var status = response.StatusCode;
                    if (attempt == 0 && DeepLErrorMapper.IsRetryable(status))
                    {
                        retryDelay = ComputeRetryDelay(response);
                    }
                    else
                    {
                        _log?.Warn($"DeepL request failed with HTTP {(int)status}.");
                        throw DeepLErrorMapper.FromStatusCode(status);
                    }
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    // Our own request timeout fired, not the caller's cancellation token.
                    throw new TranslationProviderException(
                        TranslationErrorCode.Timeout,
                        "DeepL did not respond in time. Check your connection and try again.");
                }
                catch (HttpRequestException ex)
                {
                    if (attempt == 0)
                    {
                        retryDelay = DefaultRetryDelay;
                    }
                    else
                    {
                        _log?.Warn("DeepL request failed: network error.");
                        throw new TranslationProviderException(
                            TranslationErrorCode.NetworkUnavailable,
                            "Could not reach DeepL. Check your internet connection.",
                            ex);
                    }
                }
            }

            await _delay(retryDelay!.Value, ct).ConfigureAwait(false);
        }
    }

    private static string EndpointFor(string key) =>
        key.EndsWith(":fx", StringComparison.OrdinalIgnoreCase) ? FreeEndpoint : ProEndpoint;

    private static TimeSpan ComputeRetryDelay(HttpResponseMessage response)
    {
        var delay = DefaultRetryDelay;
        var retryAfter = response.Headers.RetryAfter;
        if (retryAfter?.Delta is { } delta)
        {
            delay = delta;
        }
        else if (retryAfter?.Date is { } date)
        {
            var untilRetry = date - DateTimeOffset.UtcNow;
            if (untilRetry > TimeSpan.Zero)
            {
                delay = untilRetry;
            }
        }

        if (delay < TimeSpan.Zero)
        {
            delay = TimeSpan.Zero;
        }

        return delay > MaxRetryDelay ? MaxRetryDelay : delay;
    }

    private static TranslationResponse ParseResponse(string payload)
    {
        DeepLTranslateResponse? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize(payload, DeepLJsonContext.Default.DeepLTranslateResponse);
        }
        catch (JsonException ex)
        {
            throw new TranslationProviderException(TranslationErrorCode.ServiceUnavailable, "DeepL returned an unexpected response.", ex);
        }

        var first = parsed?.Translations?.FirstOrDefault();
        if (parsed?.Translations is null || parsed.Translations.Count == 0 || first?.Text is null)
        {
            throw new TranslationProviderException(TranslationErrorCode.ServiceUnavailable, "DeepL returned an unexpected response.");
        }

        return new TranslationResponse(first.Text, first.DetectedSourceLanguage);
    }
}
