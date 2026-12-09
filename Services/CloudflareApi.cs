using System.Net.Http.Headers;
using System.Text.Json;

namespace McpPilotUI.Services;

/// <summary>
/// Minimal Cloudflare API client (v0.3.5) — used ONLY by the
/// "Delete Cloudflare settings" button, and ONLY when the user has
/// entered an API token + Account ID + Zone ID in Settings.
///
/// The token is stored only in settings.json next to the exe, is never
/// written to logs, and is only sent to https://api.cloudflare.com.
/// It can be revoked anytime in the Cloudflare dashboard
/// (My Profile &gt; API Tokens). Without a token the delete button only
/// removes local files and the user must delete the tunnel + DNS record
/// in the Cloudflare dashboard by hand.
/// </summary>
public static class CloudflareApi
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(30),
    };

    static CloudflareApi()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("McpPilotUI/" + AppUpdateService.GetCurrentVersionTag().TrimStart('v'));
        Http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    }

    private static HttpRequestMessage Request(HttpMethod method, string url, string token)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    /// <summary>Reads "success" + the first Cloudflare error message from an API answer.</summary>
    private static (bool Success, string Message) ParseResult(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var success = root.TryGetProperty("success", out var ok) && ok.GetBoolean();
            if (success)
            {
                return (true, string.Empty);
            }

            if (root.TryGetProperty("errors", out var errors) &&
                errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() > 0)
            {
                var first = errors[0];
                var code = first.TryGetProperty("code", out var c) ? c.GetRawText() : "?";
                var message = first.TryGetProperty("message", out var m) ? m.GetString() ?? string.Empty : string.Empty;
                return (false, "Cloudflare API error " + code + ": " + message);
            }

            return (false, "Cloudflare API returned success=false with no error detail.");
        }
        catch
        {
            return (false, "Cloudflare API returned an unreadable answer.");
        }
    }

    /// <summary>Deletes a tunnel in Zero Trust: DELETE /accounts/{id}/cfd_tunnel/{tunnel_id}.</summary>
    public static async Task<(bool Ok, string Detail)> DeleteTunnelAsync(string token, string accountId, string tunnelId)
    {
        try
        {
            var url = "https://api.cloudflare.com/client/v4/accounts/" + Uri.EscapeDataString(accountId) +
                "/cfd_tunnel/" + Uri.EscapeDataString(tunnelId);
            using var response = await Http.SendAsync(Request(HttpMethod.Delete, url, token));
            var body = await response.Content.ReadAsStringAsync();
            var (success, message) = ParseResult(body);
            if (success)
            {
                return (true, "Tunnel " + tunnelId + " deleted in Cloudflare Zero Trust.");
            }

            // 404 = already gone (deleted in the dashboard before) — that is fine.
            if (message.Contains("404") || message.Contains("not found", StringComparison.OrdinalIgnoreCase))
            {
                return (true, "Tunnel " + tunnelId + " was already deleted in Cloudflare Zero Trust.");
            }

            return (false, "Could not delete the tunnel in Cloudflare Zero Trust: " + message);
        }
        catch (Exception ex)
        {
            return (false, "Could not reach the Cloudflare API to delete the tunnel: " + ex.Message);
        }
    }

    /// <summary>
    /// Deletes the DNS record(s) for a domain in a zone: list records named
    /// exactly the domain, then DELETE each one. Returns how many were deleted.
    /// </summary>
    public static async Task<(bool Ok, string Detail, int DeletedCount)> DeleteDnsRecordsAsync(string token, string zoneId, string domain)
    {
        try
        {
            var listUrl = "https://api.cloudflare.com/client/v4/zones/" + Uri.EscapeDataString(zoneId) +
                "/dns_records?name=" + Uri.EscapeDataString(domain) + "&per_page=100";
            using var listResponse = await Http.SendAsync(Request(HttpMethod.Get, listUrl, token));
            var listBody = await listResponse.Content.ReadAsStringAsync();
            var (listOk, listMessage) = ParseResult(listBody);
            if (!listOk)
            {
                return (false, "Could not list DNS records for " + domain + ": " + listMessage, 0);
            }

            var recordIds = new List<string>();
            using (var doc = JsonDocument.Parse(listBody))
            {
                if (doc.RootElement.TryGetProperty("result", out var result) &&
                    result.ValueKind == JsonValueKind.Array)
                {
                    foreach (var record in result.EnumerateArray())
                    {
                        var name = record.TryGetProperty("name", out var n) ? n.GetString() : null;
                        var id = record.TryGetProperty("id", out var i) ? i.GetString() : null;
                        if (string.Equals(name, domain, StringComparison.OrdinalIgnoreCase) &&
                            !string.IsNullOrWhiteSpace(id))
                        {
                            recordIds.Add(id!);
                        }
                    }
                }
            }

            if (recordIds.Count == 0)
            {
                return (true, "No DNS record for " + domain + " found in Cloudflare (already deleted).", 0);
            }

            var deleted = 0;
            foreach (var recordId in recordIds)
            {
                var deleteUrl = "https://api.cloudflare.com/client/v4/zones/" + Uri.EscapeDataString(zoneId) +
                    "/dns_records/" + Uri.EscapeDataString(recordId);
                using var deleteResponse = await Http.SendAsync(Request(HttpMethod.Delete, deleteUrl, token));
                var deleteBody = await deleteResponse.Content.ReadAsStringAsync();
                var (ok, message) = ParseResult(deleteBody);
                if (!ok)
                {
                    return (false, "Deleted " + deleted + " DNS record(s) for " + domain + ", then failed: " + message, deleted);
                }

                deleted++;
            }

            return (true, "Deleted " + deleted + " DNS record(s) for " + domain + " in Cloudflare.", deleted);
        }
        catch (Exception ex)
        {
            return (false, "Could not reach the Cloudflare API to delete the DNS record: " + ex.Message, 0);
        }
    }
}
