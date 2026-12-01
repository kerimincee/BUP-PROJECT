namespace Bup.Analytics.Core;

public static class DrivingReport
{
    public static string Reaction(ObservationEvent e, ObservationSession? session = null)
    {
        if (e.reaction_s >= 0f && (e.measurement_version < 2 || e.reaction_status == "measured")) return e.reaction_s.ToString("F2") + " s";
        if (e.measurement_version < 2)
        {
            if (e.scenario_id == 1) return "Uygulanmaz: ani tehlike içermeyen hız olayı";
            var hazard = session?.actions?.FirstOrDefault(a => a.kind == "pedestrian_released" && a.detail == "scenario_" + e.scenario_id);
            if (hazard != null && session != null)
            {
                var samples = session.samples.Where(s => s.scenario_id == e.scenario_id && s.time_s >= hazard.time_s && s.time_s <= e.time_s).OrderBy(s => s.time_s).ToList();
                var before = session.samples.LastOrDefault(s => s.scenario_id == e.scenario_id && s.time_s <= hazard.time_s && s.time_s >= hazard.time_s - 0.25f);
                if (before == null) return "Eski kayıtta tehlike başlangıcına yakın örnek yok";
                if (before != null && (before.brake > 0.1f || before.speed_kmh < 1f)) return "Başlangıca yakın örnekte zaten frenli / durmuş";
                var first = samples.FirstOrDefault(s => s.brake > 0.1f);
                if (first != null)
                {
                    float previous = hazard.time_s;
                    foreach (var sample in samples.TakeWhile(s => s.time_s <= first.time_s)) { if (sample.time_s - previous > 0.5f) return "Eski örneklerde boşluk var; ilk fren zamanı belirsiz"; previous = sample.time_s; }
                    return "≈" + Math.Max(0, first.time_s - hazard.time_s).ToString("F2") + " s (eski fren telemetrisi)";
                }
                if (samples.Count > 1 && samples.Last().time_s >= e.time_s - 0.25f) return "Bu aralıkta fren basışı yok (eski telemetri)";
            }
            return "Eski kayıtta tepki ölçümü yok";
        }
        return e.reaction_status switch {
            "not_required" => "Uygulanmaz: ani tehlike içermeyen hız olayı",
            "anticipated" => "Önceden frenli / durmuş; yeni tepki süresi uygulanmaz",
            "no_response" => "Tehlike sonrası fren/yavaşlama tepkisi yok",
            "not_triggered" => "Tehlike tetiklenmedi; değerlendirilemez",
            _ => "Tepki ölçümü mevcut değil" };
    }
    public static string Brake(ObservationEvent e) => e.measurement_version < 2 ? "Eski kayıtta fren mesafesi kaydedilmedi"
        : !e.approach_observed && e.brake_status == "not_pressed" ? "Yaklaşma ölçümü eksik; fren basışı değerlendirilemez"
        : e.brake_status == "already_braking_at_entry" ? "Ölçüm bölgesine fren basılı girdi; ilk basış mesafesi bilinmiyor"
        : e.brake_status == "measured" ? Distance(e.first_brake_distance_m) : "Bu olayın yaklaşım bölgesinde fren basışı kaydedilmedi";
    public static string Distance(float value) => value >= 0 ? value.ToString("F1") + " m önce" : (-value).ToString("F1") + " m geçtikten sonra";
    public static string Kind(string value) => value switch { "signal_pass" => "Işık geçişi", "signal_stop" => "Kırmızı ışıkta durma", "crosswalk_stop" => "Yaya geçidinde durma", "overtake" => "Sollama girişimi", "opposing_lane" => "Karşı şeride çıkış", "overspeed" => "Hız aşımı", "collision" => "Fiziksel temas", _ => value };
    public static string Outcome(string value) => value switch { "correct" => "Doğru", "error" => "Hata", _ => "Bilgi / inceleme" };
    public static string Light(string value) => value switch { "RED" => "Kırmızı", "RED_AND_YELLOW" => "Kırmızı + sarı", "GREEN" => "Yeşil", "BLINK_GREEN" => "Yanıp sönen yeşil", "YELLOW" => "Sarı", _ => "—" };
}
