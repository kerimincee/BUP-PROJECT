using System.Text.Json;

namespace Bup.Analytics.Core;

public static class ObservationFiles
{
    public static readonly JsonSerializerOptions Json = new() { IncludeFields = true, WriteIndented = true };

    public static ObservationSession Read(string path)
    {
        if (new FileInfo(path).Length > 25_000_000) throw new InvalidDataException("Gözlem dosyası 25 MB sınırını aşıyor.");
        var session = JsonSerializer.Deserialize<ObservationSession>(File.ReadAllText(path), Json)
            ?? throw new InvalidDataException("Gözlem dosyası boş.");
        Validate(session);
        return session;
    }

    public static void Validate(ObservationSession session)
    {
        if (session.schema_version != 1 || !Guid.TryParseExact(session.session_id, "D", out _)
            || string.IsNullOrWhiteSpace(session.participant_code) || session.participant_code.Length > 64
            || !DateTimeOffset.TryParse(session.started_utc, out _)
            || session.status is not ("in_progress" or "completed" or "aborted" or "interrupted")
            || session.samples == null || session.events == null || session.actions == null
            || session.samples.Count > 100000 || session.events.Count > 100)
            throw new InvalidDataException("Desteklenmeyen veya eksik gözlem belgesi.");
        if (session.assessments != null && (session.assessments.Count > 10000 || session.assessments.Any(a => a == null || !float.IsFinite(a.time_s)
            || a.time_s < 0 || !float.IsFinite(a.speed_kmh) || a.speed_kmh < 0 || !float.IsFinite(a.duration_s) || a.duration_s < 0)))
            throw new InvalidDataException("Geçersiz ayrıntılı sürüş değerlendirmesi.");
        float previous = -1f;
        foreach (var sample in session.samples)
        {
            if (sample == null || !float.IsFinite(sample.time_s) || sample.time_s < previous || sample.time_s < 0
                || !float.IsFinite(sample.speed_kmh) || sample.speed_kmh < 0
                || !float.IsFinite(sample.brake) || !float.IsFinite(sample.route_distance_m))
                throw new InvalidDataException("Geçersiz zaman veya telemetri ölçümü.");
            previous = sample.time_s;
        }
        if (!float.IsFinite(session.duration_s) || session.duration_s < 0 || !float.IsFinite(session.speed_limit_kmh) || session.speed_limit_kmh <= 0)
            throw new InvalidDataException("Geçersiz süre veya hız sınırı.");
    }
}

public sealed record SessionRow(ObservationSession Session, string Source, string? Path)
{
    public string Participant => Session.participant_code;
    public string Started => DateTimeOffset.Parse(Session.started_utc).ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss");
    public string Status => Session.status switch { "completed" => "Tamamlandı", "aborted" => "Sonlandırıldı", "interrupted" => "Yarıda kaldı", _ => "Devam ediyor" };
    public string Result => $"{Session.events.Count(e => e.passed)} / {Session.events.Count}";
}
