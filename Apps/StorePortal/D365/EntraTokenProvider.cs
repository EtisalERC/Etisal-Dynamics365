using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace StorePortal.D365;

/// <summary>Gets and caches an Entra access token for D365 with the client credentials flow.</summary>
public sealed class EntraTokenProvider(IHttpClientFactory httpFactory, ILogger<EntraTokenProvider> log)
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private string? _token;
    private string? _key;
    private DateTimeOffset _expires;

    /// <summary>A token for the given connection; cached until shortly before it expires or the connection changes.</summary>
    public async Task<string> GetTokenAsync(D365Options options, CancellationToken ct, bool fresh = false)
    {
        var key = CacheKey(options);
        if (!fresh && _token is not null && _key == key && DateTimeOffset.UtcNow < _expires)
        {
            return _token;
        }

        await _lock.WaitAsync(ct);
        try
        {
            if (!fresh && _token is not null && _key == key && DateTimeOffset.UtcNow < _expires)
            {
                return _token;
            }

            if (string.IsNullOrWhiteSpace(options.BaseUrl) || string.IsNullOrWhiteSpace(options.TenantId)
                || string.IsNullOrWhiteSpace(options.ClientId) || string.IsNullOrWhiteSpace(options.ClientSecret))
            {
                throw new PortalApiException("NOT_CONFIGURED", "The portal is not connected to D365 yet. An administrator must set up the connection on the admin page (/Admin).");
            }

            var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = options.ClientId.Trim(),
                ["client_secret"] = options.ClientSecret,
                ["scope"] = options.BaseUrl.Trim().TrimEnd('/') + "/.default"
            });

            var http = httpFactory.CreateClient("entra");
            HttpResponseMessage response;
            try
            {
                response = await http.PostAsync($"{options.Authority.TrimEnd('/')}/{options.TenantId.Trim()}/oauth2/v2.0/token", form, ct);
            }
            catch (HttpRequestException ex)
            {
                log.LogError(ex, "Entra sign-in host not reachable");
                throw new PortalApiException("ERROR", "The server cannot reach Microsoft sign-in (login.microsoftonline.com). Check its internet access or proxy.");
            }

            using (response)
            {
                var text = await response.Content.ReadAsStringAsync(ct);
                if (!response.IsSuccessStatusCode)
                {
                    log.LogError("Entra token request failed with HTTP {Status}: {Body}", (int)response.StatusCode, text.Length > 500 ? text[..500] : text);
                    throw new PortalApiException("ERROR", "Microsoft sign-in refused the app: " + EntraReason(text));
                }

                using var doc = JsonDocument.Parse(text);
                var token = doc.RootElement.GetProperty("access_token").GetString()!;
                var seconds = doc.RootElement.TryGetProperty("expires_in", out var e) && e.TryGetInt32(out var s) ? s : 3600;

                if (!fresh)
                {
                    _token = token;
                    _key = key;
                    _expires = DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, seconds - 300));
                }
                return token;
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>The useful part of an Entra error, e.g. a wrong secret or an unknown client ID.</summary>
    private static string EntraReason(string text)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            var code = doc.RootElement.TryGetProperty("error_codes", out var codes) && codes.GetArrayLength() > 0 ? codes[0].GetInt32() : 0;
            return code switch
            {
                7000215 => "the client secret is wrong (enter the secret Value, not its ID).",
                7000222 => "the client secret has expired. Create a new one in Entra.",
                700016 => "the client ID is not found in this tenant.",
                90002 or 900023 => "the tenant ID is not found.",
                _ => doc.RootElement.TryGetProperty("error_description", out var d) ? d.GetString()?.Split('\n')[0] ?? "unknown error." : "unknown error."
            };
        }
        catch (JsonException)
        {
            return "unknown error.";
        }
    }

    private static string CacheKey(D365Options o) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{o.Authority}|{o.TenantId}|{o.ClientId}|{o.ClientSecret}|{o.BaseUrl}")));
}
