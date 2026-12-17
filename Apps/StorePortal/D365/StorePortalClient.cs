using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace StorePortal.D365;

/// <summary>An error D365 returned, with its code (AUTH, LOCKED, PASSWORD_CHANGE, FORBIDDEN, NOT_FOUND, INVALID, WRONG_PASSWORD, ERROR).</summary>
public sealed class PortalApiException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;

    /// <summary>The D365 session is gone: sign in again.</summary>
    public bool SessionEnded => Code == "AUTH";

    /// <summary>The page cannot show this error itself: the user must sign in again or choose a new password.</summary>
    public bool Redirects => Code is "AUTH" or "PASSWORD_CHANGE";
}

/// <summary>
/// Calls the store portal service in D365 (service group ETISStorePortalServices).
/// The app signs in to D365 as itself (Entra client credentials); the store user is identified by the session token.
/// </summary>
public sealed class StorePortalClient(HttpClient http, EntraTokenProvider tokens, IOptions<D365Options> options, ILogger<StorePortalClient> log)
{
    private const string ServicePath = "/api/services/ETISStorePortalServices/ETISStorePortalService/";

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly D365Options _options = options.Value;

    public Task<SessionInfo> LoginAsync(string userId, string password, CancellationToken ct = default) =>
        CallAsync<SessionInfo>("login", new JsonObject { ["userId"] = userId, ["password"] = password }, ct);

    public Task LogoutAsync(string token, CancellationToken ct = default) =>
        CallAsync<JsonElement>("logout", WithToken(token), ct);

    public Task<SessionInfo> ChangePasswordAsync(string token, string currentPassword, string newPassword, CancellationToken ct = default)
    {
        var req = WithToken(token);
        req["currentPassword"] = currentPassword;
        req["newPassword"] = newPassword;
        return CallAsync<SessionInfo>("changePassword", req, ct);
    }

    public Task<SessionInfo> GetSessionAsync(string token, CancellationToken ct = default) =>
        CallAsync<SessionInfo>("getSession", WithToken(token), ct);

    /// <summary>Every warehouse a transfer can go to; Assigned marks the user's own.</summary>
    public Task<List<WarehouseInfo>> GetWarehousesAsync(string token, CancellationToken ct = default) =>
        CallAsync<List<WarehouseInfo>>("getWarehouses", WithToken(token), ct);

    /// <param name="direction">incoming, outgoing or all.</param>
    /// <param name="status">open, all, created, shipped or received.</param>
    public Task<List<TransferSummary>> GetTransfersAsync(string token, string? warehouseId, string direction, string status, int top = 200, CancellationToken ct = default)
    {
        var req = WithToken(token);
        if (!string.IsNullOrWhiteSpace(warehouseId)) req["warehouseId"] = warehouseId;
        req["direction"] = direction;
        req["status"] = status;
        req["top"] = top;
        return CallAsync<List<TransferSummary>>("getTransfers", req, ct);
    }

    public Task<TransferDetail> GetTransferAsync(string token, string transferId, CancellationToken ct = default)
    {
        var req = WithToken(token);
        req["transferId"] = transferId;
        return CallAsync<TransferDetail>("getTransfer", req, ct);
    }

    public Task<TransferResult> CreateTransferAsync(string token, string fromWarehouseId, string toWarehouseId, bool shipNow, IEnumerable<NewTransferLine> lines, CancellationToken ct = default)
    {
        var req = WithToken(token);
        req["fromWarehouseId"] = fromWarehouseId;
        req["toWarehouseId"] = toWarehouseId;
        req["shipNow"] = shipNow;
        req["lines"] = new JsonArray(lines.Select(l => (JsonNode)new JsonObject
        {
            ["itemId"] = l.ItemId,
            ["qty"] = l.Qty,
            ["serials"] = new JsonArray(l.Serials.Select(s => (JsonNode)JsonValue.Create(s)!).ToArray())
        }).ToArray());
        return CallAsync<TransferResult>("createTransfer", req, ct);
    }

    /// <summary>Ships everything left to ship. Serial items need their scanned serial numbers per line.</summary>
    public Task<TransferResult> ShipTransferAsync(string token, string transferId, IDictionary<int, List<string>> serialsByLine, CancellationToken ct = default)
    {
        var req = WithToken(token);
        req["transferId"] = transferId;
        req["lines"] = new JsonArray(serialsByLine.Select(kv => (JsonNode)new JsonObject
        {
            ["lineNum"] = kv.Key,
            ["serials"] = new JsonArray(kv.Value.Select(s => (JsonNode)JsonValue.Create(s)!).ToArray())
        }).ToArray());
        return CallAsync<TransferResult>("shipTransfer", req, ct);
    }

    /// <param name="partial">false: receive everything in transit. true: receive only the given lines; the rest is reported missing.</param>
    public Task<TransferResult> ReceiveTransferAsync(string token, string transferId, bool partial, IEnumerable<ReceiveLine> lines, string? note, CancellationToken ct = default)
    {
        var req = WithToken(token);
        req["transferId"] = transferId;
        req["mode"] = partial ? "partial" : "full";
        if (!string.IsNullOrWhiteSpace(note)) req["note"] = note;
        if (partial)
        {
            req["lines"] = new JsonArray(lines.Select(l =>
            {
                var o = new JsonObject { ["lineNum"] = l.LineNum };
                if (l.Qty is not null) o["qty"] = l.Qty;
                if (l.Serials is not null) o["serials"] = new JsonArray(l.Serials.Select(s => (JsonNode)JsonValue.Create(s)!).ToArray());
                return (JsonNode)o;
            }).ToArray());
        }
        return CallAsync<TransferResult>("receiveTransfer", req, ct);
    }

    public Task<List<StockRow>> GetStockAsync(string token, string warehouseId, string? search, bool inStockOnly, int top = 500, CancellationToken ct = default)
    {
        var req = WithToken(token);
        req["warehouseId"] = warehouseId;
        if (!string.IsNullOrWhiteSpace(search)) req["search"] = search;
        req["inStockOnly"] = inStockOnly;
        req["top"] = top;
        return CallAsync<List<StockRow>>("getStock", req, ct);
    }

    public Task<List<SerialRow>> GetSerialsAsync(string token, string warehouseId, string itemId, CancellationToken ct = default)
    {
        var req = WithToken(token);
        req["warehouseId"] = warehouseId;
        req["itemId"] = itemId;
        return CallAsync<List<SerialRow>>("getSerials", req, ct);
    }

    private JsonObject WithToken(string token) => new() { ["token"] = token };

    private async Task<T> CallAsync<T>(string operation, JsonObject request, CancellationToken ct)
    {
        request["company"] ??= _options.Company;

        // D365 custom services take named parameters: the request travels as a JSON text in "_request".
        var body = new JsonObject { ["_request"] = request.ToJsonString() };

        using var message = new HttpRequestMessage(HttpMethod.Post, _options.BaseUrl.TrimEnd('/') + ServicePath + operation)
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
        };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await tokens.GetTokenAsync(ct));

        using var response = await http.SendAsync(message, ct);
        var text = await response.Content.ReadAsStringAsync(ct);

        if (!response.IsSuccessStatusCode)
        {
            log.LogError("D365 {Operation} returned HTTP {Status}: {Body}", operation, (int)response.StatusCode, Truncate(text));
            throw new PortalApiException("ERROR", response.StatusCode switch
            {
                System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden =>
                    "The portal cannot sign in to D365. Check the app registration and its D365 user.",
                _ => "D365 is not available right now. Try again in a minute."
            });
        }

        // The operation returns a string, so D365 wraps our JSON in a JSON string literal.
        if (text.StartsWith('"'))
        {
            text = JsonSerializer.Deserialize<string>(text) ?? "";
        }

        using var doc = JsonDocument.Parse(text);
        var root = doc.RootElement;
        var success = root.TryGetProperty("success", out var s) && s.ValueKind == JsonValueKind.True;

        if (!success)
        {
            var code = root.TryGetProperty("code", out var c) ? c.GetString() ?? "ERROR" : "ERROR";
            var msg = root.TryGetProperty("message", out var m) ? m.GetString() ?? "" : "";
            throw new PortalApiException(code, string.IsNullOrWhiteSpace(msg) ? "D365 refused the request." : msg);
        }

        if (!root.TryGetProperty("data", out var data) || data.ValueKind == JsonValueKind.Null)
        {
            return default!;
        }

        return data.Deserialize<T>(Json)!;
    }

    private static string Truncate(string text) => text.Length > 500 ? text[..500] : text;
}
