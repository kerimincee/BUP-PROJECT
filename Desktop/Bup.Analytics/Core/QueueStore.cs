using System.Net.Http;
using System.Text;
using System.Text.Json;
namespace Bup.Analytics.Core;

public sealed class QueueConnection
{
    public string supabase_url { get; set; } = "";
    public string publishable_key { get; set; } = "";
    public string workspace_key { get; set; } = "";
    public static QueueConnection Load() => JsonSerializer.Deserialize<QueueConnection>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "queue.connection.json")), ObservationFiles.Json) ?? throw new InvalidDataException("Uygulama bağlantı dosyası eksik.");
}
public sealed class QueueRow
{
    public Guid id { get; set; }
    public string first_name { get; set; } = "";
    public string last_name { get; set; } = "";
    public string status { get; set; } = "";
    public DrivingExperimentSettings configuration { get; set; } = new();
    public DateTimeOffset created_at { get; set; }
    public DateTimeOffset? started_at { get; set; }
    public DateTimeOffset? ended_at { get; set; }
    public string? end_reason { get; set; }
    public int sample_count { get; set; }
    public int event_count { get; set; }
    public ObservationSession? result { get; set; }
    public string FullName => $"{first_name} {last_name}";
    public string Type => configuration.IsPedestrian ? "Yaya" : "Sürücü";
    public string Created => created_at.ToLocalTime().ToString("dd.MM.yyyy  HH:mm");
    public string State => status switch { "bekliyor" => "Bekliyor", "oynaniyor" => "Oynanıyor", "tamamlandi" => "Tamamlandı", "kesildi" => "Yarıda kesildi", _ => status };
    public string StateColor => status switch { "bekliyor" => "#FFF0CC", "oynaniyor" => "#DBEAFE", "tamamlandi" => "#D1FAE5", _ => "#FEE2E2" };
    public string StateInk => status switch { "bekliyor" => "#8A5800", "oynaniyor" => "#1D4ED8", "tamamlandi" => "#047857", _ => "#B91C1C" };
    public string Traffic => configuration.IsPedestrian ? "4 karşılaşma · Tek güzergâh" : $"{configuration.same_direction_cars} aynı / {configuration.oncoming_cars} karşı";
    public string Speeds => $"{configuration.traffic_speed_kmh:0} / {configuration.speed_limit_kmh:0} km/sa";
}
public sealed class QueueStore : IDisposable
{
    readonly HttpClient http;
    readonly QueueConnection connection;
    readonly Uri endpoint;
    public QueueStore(QueueConnection connection, HttpMessageHandler? handler = null)
    {
        this.connection = connection;
        if (!Uri.TryCreate(connection.supabase_url.TrimEnd('/') + "/rest/v1/rpc/bup_queue", UriKind.Absolute, out var uri)
            || uri.Scheme != "https" || uri.UserInfo.Length > 0 || !connection.publishable_key.StartsWith("sb_publishable_")
            || connection.workspace_key.Length < 32) throw new InvalidDataException("Uygulama bağlantısı geçersiz.");
        endpoint = uri;
        http = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30) };
        http.DefaultRequestHeaders.Add("apikey", connection.publishable_key);
    }
    public async Task<T> Call<T>(string action, object payload)
    {
        using var response = await http.PostAsync(endpoint, new StringContent(JsonSerializer.Serialize(new { p_key = connection.workspace_key, p_action = action, p_payload = payload }, ObservationFiles.Json), Encoding.UTF8, "application/json"));
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException(response.StatusCode == System.Net.HttpStatusCode.NotFound ? "Simülasyon kuyruğu veritabanında henüz etkinleştirilmedi." : $"Veritabanına ulaşılamadı (HTTP {(int)response.StatusCode}). Yeniden denenecek.");
        return JsonSerializer.Deserialize<T>(await response.Content.ReadAsStringAsync(), ObservationFiles.Json) ?? throw new InvalidDataException("Veritabanı yanıtı boş.");
    }
    public async Task<List<QueueRow>> List()
    {
        var rows = new List<QueueRow>();
        for (int offset = 0; ; offset += 100) { var page = await Call<List<QueueRow>>("list", new { offset }); rows.AddRange(page); if (page.Count < 100) return rows; }
    }
    public Task<QueueRow> Detail(Guid id) => Call<QueueRow>("detail", new { id });
    public void Dispose() => http.Dispose();
}
