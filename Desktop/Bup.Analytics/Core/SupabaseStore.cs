using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Bup.Analytics.Core;

public sealed class SupabaseStore : IDisposable
{
    readonly HttpClient http;
    readonly Uri endpoint;
    string accessToken = "", refreshToken = "";
    DateTimeOffset expires;
    public string UserId { get; private set; } = "";
    public string ProjectFingerprint => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(endpoint.AbsoluteUri)))[..16];

    public SupabaseStore(string url, string publishableKey, HttpMessageHandler? handler = null)
    {
        if (!Uri.TryCreate(url.Trim().TrimEnd('/') + "/", UriKind.Absolute, out var parsed)
            || parsed.Scheme != "https" || !string.IsNullOrEmpty(parsed.UserInfo) || parsed.AbsolutePath != "/"
            || !string.IsNullOrEmpty(parsed.Query) || !string.IsNullOrEmpty(parsed.Fragment))
            throw new ArgumentException("Supabase proje URL’si https://proje.supabase.co biçiminde olmalı.");
        // Shipped clients only use publishable keys. JWT/service-role and secret keys are rejected.
        if (!publishableKey.Trim().StartsWith("sb_publishable_", StringComparison.Ordinal))
            throw new ArgumentException("Publishable key kullan: sb_publishable_... Gizli anahtar kullanma.");
        endpoint = parsed;
        http = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(45) };
        http.DefaultRequestHeaders.Add("apikey", publishableKey.Trim());
    }

    public async Task SignIn(string email, string password)
    {
        var response = await http.PostAsync(new Uri(endpoint, "auth/v1/token?grant_type=password"), Body(new { email, password }));
        await ReadAuth(response);
    }

    public async Task SignUp(string email, string password)
    {
        using var response = await http.PostAsync(new Uri(endpoint, "auth/v1/signup"), Body(new { email, password }));
        Ensure(response);
    }

    public async Task<T> Request<T>(HttpMethod method, string path, object? value = null, string? prefer = null)
    {
        if (!path.StartsWith("rest/v1/", StringComparison.Ordinal) || path.Contains("://")) throw new ArgumentException("Invalid API path.");
        await Authenticate();
        using var request = new HttpRequestMessage(method, new Uri(endpoint, path));
        if (prefer != null) request.Headers.Add("Prefer", prefer);
        if (value != null) request.Content = Body(value);
        using var response = await http.SendAsync(request);
        Ensure(response);
        string text = await response.Content.ReadAsStringAsync();
        if (typeof(T) == typeof(string)) return (T)(object)text;
        return JsonSerializer.Deserialize<T>(text, ObservationFiles.Json) ?? throw new InvalidDataException("Sunucu yanıtı boş.");
    }

    public Task<T> Rpc<T>(string function, object args) => Request<T>(HttpMethod.Post, "rest/v1/rpc/" + function, args);

    public async Task<List<T>> Rows<T>(string table, string order = "created_at.desc")
    {
        if (!new[] { "participants", "experiments", "stations", "experiment_sessions", "telemetry_batches", "event_results" }.Contains(table))
            throw new ArgumentException("Desteklenmeyen tablo.");
        var rows = new List<T>();
        for (int offset = 0; ; offset += 100)
        {
            var page = await Request<List<T>>(HttpMethod.Get, $"rest/v1/{table}?select=*&order={Uri.EscapeDataString(order)}&limit=100&offset={offset}");
            rows.AddRange(page);
            if (page.Count < 100) return rows;
        }
    }

    async Task ReadAuth(HttpResponseMessage response)
    {
        using (response)
        {
            if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"Oturum açılamadı (HTTP {(int)response.StatusCode}). Hesap/şifreyi ve Supabase ayarlarını kontrol et.");
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            accessToken = json.RootElement.GetProperty("access_token").GetString()!;
            refreshToken = json.RootElement.GetProperty("refresh_token").GetString()!;
            UserId = json.RootElement.GetProperty("user").GetProperty("id").GetString()!;
            expires = DateTimeOffset.UtcNow.AddSeconds(json.RootElement.GetProperty("expires_in").GetInt32());
        }
    }

    async Task Authenticate()
    {
        if (string.IsNullOrEmpty(accessToken)) throw new InvalidOperationException("Önce oturum aç.");
        if (DateTimeOffset.UtcNow > expires.AddSeconds(-60))
            await ReadAuth(await http.PostAsync(new Uri(endpoint, "auth/v1/token?grant_type=refresh_token"), Body(new { refresh_token = refreshToken })));
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
    }

    public async Task Upload(ObservationSession session)
    {
        ObservationFiles.Validate(session);
        if (session.status == "in_progress") throw new InvalidOperationException("Devam eden oturum buluta gönderilmez.");
        await Authenticate();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(endpoint, "rest/v1/driving_sessions?on_conflict=id"));
        request.Headers.Add("Prefer", "resolution=merge-duplicates,return=minimal");
        request.Content = Body(new { id = session.session_id, participant_code = session.participant_code,
            started_utc = session.started_utc, status = session.status, schema_version = session.schema_version, data = session });
        using var response = await http.SendAsync(request);
        Ensure(response);
    }

    public async Task<List<SessionRow>> Fetch()
    {
        await Authenticate();
        var result = new List<SessionRow>();
        // Explicit pagination: Supabase's default maximum must not silently truncate history.
        for (int offset = 0; ; offset += 100)
        {
            using var response = await http.GetAsync(new Uri(endpoint, $"rest/v1/driving_sessions?select=data&order=started_utc.desc,id.asc&limit=100&offset={offset}"));
            Ensure(response);
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            int count = 0;
            foreach (var row in doc.RootElement.EnumerateArray())
            {
                var session = row.GetProperty("data").Deserialize<ObservationSession>(ObservationFiles.Json)!;
                ObservationFiles.Validate(session);
                result.Add(new SessionRow(session, "Supabase", null)); count++;
            }
            if (count < 100) break;
        }
        return result;
    }

    static StringContent Body(object value) => new(JsonSerializer.Serialize(value, ObservationFiles.Json), Encoding.UTF8, "application/json");
    static void Ensure(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Supabase isteği başarısız (HTTP {(int)response.StatusCode}). Migration, kullanıcı yetkisi ve bağlantıyı kontrol et. Yerel kayıt korunuyor.");
    }
    public void Dispose() { accessToken = refreshToken = ""; UserId = ""; http.Dispose(); }
}
