using System.Text.Json;

namespace Bup.Analytics.Core;

public sealed class Participant
{
    public Guid id { get; set; }
    public string code { get; set; } = "";
    public string? display_name { get; set; }
    public int? birth_year { get; set; }
    public override string ToString() => string.IsNullOrWhiteSpace(display_name) ? code : $"{code} — {display_name}";
}
public sealed class Experiment
{
    [System.Text.Json.Serialization.JsonIgnore] public string ParticipantLabel { get; set; } = "Katılımcı seçilmeli";
    public Guid id { get; set; }
    public string name { get; set; } = "";
    public string scenario_key { get; set; } = "five_event_city_v1";
    public DrivingExperimentSettings configuration { get; set; } = new();
    public int SameCars => configuration.same_direction_cars;
    public int OncomingCars => configuration.oncoming_cars;
    public float TrafficSpeed => configuration.traffic_speed_kmh;
    public float SpeedLimit => configuration.speed_limit_kmh;
    public override string ToString() => name;
}
public sealed class Station
{
    public Guid id { get; set; }
    public string name { get; set; } = "";
    public Guid? device_user_id { get; set; }
    public DateTimeOffset? last_seen_at { get; set; }
    public bool enabled { get; set; }
    public string[] supported_scenarios { get; set; } = [];
    public bool Online => enabled && last_seen_at.HasValue && DateTimeOffset.UtcNow - last_seen_at.Value < TimeSpan.FromSeconds(30);
    public override string ToString() => $"{name} — {(Online ? "Çevrimiçi" : "Çevrimdışı")}";
}
public sealed class ExperimentRun
{
    public Guid id { get; set; }
    public Guid owner_id { get; set; }
    public Guid station_id { get; set; }
    public string participant_code { get; set; } = "";
    public string scenario_key { get; set; } = "";
    public DrivingExperimentSettings configuration { get; set; } = new();
    public string status { get; set; } = "";
    public string upload_status { get; set; } = "";
    public string? end_reason { get; set; }
    public DateTimeOffset created_at { get; set; }
    public string ShortId => id.ToString()[..8];
    public string Started => created_at.ToLocalTime().ToString("dd.MM HH:mm:ss");
}
public sealed class StationCommand
{
    public Guid id { get; set; }
    public Guid session_id { get; set; }
    public string kind { get; set; } = "";
    public DateTimeOffset expires_at { get; set; }
}
public sealed class TelemetryBatch
{
    public int sequence { get; set; }
    public List<ObservationSample> samples { get; set; } = [];
}
public sealed class EventRow
{
    public int sequence { get; set; }
    public JsonElement result { get; set; }
}

public sealed class ConnectionSettings
{
    public string supabase_url { get; set; } = "https://xswiifzvgyncdtwaapvj.supabase.co";
    public string publishable_key { get; set; } = "";
    public string email { get; set; } = "";
    public string station_id { get; set; } = "";
    public string executable { get; set; } = "";
    public static string PathName => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BUP", "Analytics", "settings.json");
    public static ConnectionSettings Load()
    {
        string path = File.Exists(PathName) ? PathName : Path.Combine(AppContext.BaseDirectory, "connection.example.json");
        try { return JsonSerializer.Deserialize<ConnectionSettings>(File.ReadAllText(path), ObservationFiles.Json) ?? new(); }
        catch (IOException) { return new(); }
        catch (JsonException) { return new(); }
    }
    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathName)!);
        File.WriteAllText(PathName, JsonSerializer.Serialize(this, ObservationFiles.Json));
    }
}
