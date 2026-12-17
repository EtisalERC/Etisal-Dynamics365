using System.Text.Json;
using Microsoft.Extensions.Options;

namespace StorePortal.D365;

/// <summary>Gets and caches an Entra access token for D365 with the client credentials flow.</summary>
public sealed class EntraTokenProvider(IHttpClientFactory httpFactory, IOptions<D365Options> options, ILogger<EntraTokenProvider> log)
{
    private readonly D365Options _options = options.Value;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private string? _token;
    private DateTimeOffset _expires;

    public async Task<string> GetTokenAsync(CancellationToken ct)
    {
        if (_token is not null && DateTimeOffset.UtcNow < _expires)
        {
            return _token;
        }

        await _lock.WaitAsync(ct);
        try
        {
            if (_token is not null && DateTimeOffset.UtcNow < _expires)
            {
                return _token;
            }

            if (string.IsNullOrWhiteSpace(_options.TenantId) || string.IsNullOrWhiteSpace(_options.ClientId) || string.IsNullOrWhiteSpace(_options.ClientSecret))
            {
                throw new PortalApiException("ERROR", "The portal is not connected to D365 yet: set D365 TenantId, ClientId and ClientSecret.");
            }

            var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = _options.ClientId,
                ["client_secret"] = _options.ClientSecret,
                ["scope"] = _options.BaseUrl.TrimEnd('/') + "/.default"
            });

            var http = httpFactory.CreateClient("entra");
            using var response = await http.PostAsync($"{_options.Authority.TrimEnd('/')}/{_options.TenantId}/oauth2/v2.0/token", form, ct);
            var text = await response.Content.ReadAsStringAsync(ct);

            if (!response.IsSuccessStatusCode)
            {
                log.LogError("Entra token request failed with HTTP {Status}: {Body}", (int)response.StatusCode, text.Length > 500 ? text[..500] : text);
                throw new PortalApiException("ERROR", "The portal cannot sign in to D365. Check the app registration settings.");
            }

            using var doc = JsonDocument.Parse(text);
            _token = doc.RootElement.GetProperty("access_token").GetString();
            var seconds = doc.RootElement.TryGetProperty("expires_in", out var e) && e.TryGetInt32(out var s) ? s : 3600;
            _expires = DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, seconds - 300));

            return _token!;
        }
        finally
        {
            _lock.Release();
        }
    }
}
