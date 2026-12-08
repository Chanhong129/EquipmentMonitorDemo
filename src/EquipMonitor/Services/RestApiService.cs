using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace EquipMonitor.Services;

public record RestResult(bool Success, int StatusCode, long ElapsedMs, string Body, DateTime Time, string Url)
{
    public string Summary => Success ? $"{StatusCode} OK · {ElapsedMs} ms" : $"{(StatusCode > 0 ? StatusCode.ToString() : "ERR")} · {ElapsedMs} ms";
}

/// <summary>REST API(MES/상위 시스템) 전송 — HttpClient 로 JSON POST</summary>
public class RestApiService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public async Task<RestResult> PostJsonAsync(string url, string json, string? bearerToken)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
            if (!string.IsNullOrWhiteSpace(bearerToken))
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken.Trim());
            req.Headers.UserAgent.ParseAdd("EquipMonitorPro/1.0");
            using var resp = await Http.SendAsync(req);
            var body = await resp.Content.ReadAsStringAsync();
            sw.Stop();
            return new RestResult(resp.IsSuccessStatusCode, (int)resp.StatusCode, sw.ElapsedMilliseconds, Pretty(body), DateTime.Now, url);
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new RestResult(false, 0, sw.ElapsedMilliseconds, ex.Message, DateTime.Now, url);
        }
    }

    private static string Pretty(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return JsonSerializer.Serialize(doc.RootElement, JsonOptions);
        }
        catch
        {
            return body;
        }
    }
}
