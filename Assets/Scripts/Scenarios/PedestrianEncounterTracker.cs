using System;

/// <summary>Geometry is supplied by the scene. Scores observable actions, never inferred awareness.</summary>
public sealed class PedestrianEncounterTracker
{
    public const int WinterStage = 4;

    public struct Frame
    {
        public float delta_s, time_s, progress_m, lateral_m, speed_mps;
        public bool green, phone, looking_left, looking_right, vehicle_passed, contact, inside_blind_zone;
        public float vehicle_distance_m, vehicle_ttc_s, vehicle_clearance_m;
        public bool vehicle_visible, looking_at_vehicle;
    }
    public readonly int Stage;
    public readonly PedestrianEncounterMeasurement Measurement = new PedestrianEncounterMeasurement();
    public bool Entered { get; private set; }
    public bool Exited { get; private set; }
    public bool Contact { get; private set; }
    public bool OffCrossing { get; private set; }
    public bool UnsafeGap { get; private set; }
    public bool WaitedForVehicle { get; private set; }
    public float EntryTime { get; private set; }
    float leftDwell, rightDwell, stopDwell;
    bool phoneAtEntry, vehicleCleared;
    public PedestrianEncounterTracker(int stage) { Stage = stage; }

    public void Tick(Frame frame)
    {
        if (Exited) return;
        float dt = Math.Max(0, frame.delta_s);
        if (Stage == WinterStage)
        {
            if (frame.vehicle_visible && Measurement.vehicle_visible_at_s < 0)
                Measurement.vehicle_visible_at_s = frame.time_s;
            if (frame.vehicle_visible && frame.looking_at_vehicle && Measurement.first_vehicle_look_s < 0)
                Measurement.first_vehicle_look_s = frame.time_s - Measurement.vehicle_visible_at_s;
        }
        if (!Entered && frame.progress_m < 0 && frame.progress_m >= -4 && Math.Abs(frame.lateral_m) <= 2.25f && frame.speed_mps < 0.15f)
            Measurement.waiting_s += dt;
        // Truck encounter: observations only count at the actual visibility edge, before the live lane.
        if (Stage == 2 && frame.progress_m >= 2.4f && frame.progress_m <= 4.8f && Math.Abs(frame.lateral_m) <= 6f)
        {
            leftDwell = frame.looking_left ? leftDwell + dt : 0;
            rightDwell = frame.looking_right ? rightDwell + dt : 0;
            stopDwell = frame.speed_mps < 0.15f ? stopDwell + dt : 0;
            Measurement.checked_left |= leftDwell >= 0.25f;
            Measurement.checked_right |= rightDwell >= 0.25f;
            Measurement.stopped_at_visibility_edge |= stopDwell >= 0.5f;
        }
        if (Stage == 2 && frame.inside_blind_zone)
            Measurement.entered_blind_zone = true;
        if (!Entered && frame.progress_m >= 0)
        {
            Entered = true; EntryTime = frame.time_s;
            Measurement.entry_signal = Stage == 0 ? (frame.green ? "GREEN" : "RED") : "not_applicable";
            Measurement.vehicle_distance_m = frame.vehicle_distance_m;
            Measurement.vehicle_ttc_s = frame.vehicle_ttc_s;
            phoneAtEntry = frame.phone;
            WaitedForVehicle = frame.vehicle_passed;
            if (Stage == WinterStage && !frame.vehicle_passed &&
                frame.vehicle_ttc_s >= 0f && frame.vehicle_ttc_s < 3f) UnsafeGap = true;
        }
        if (!Entered) return;
        Contact |= frame.contact;
        OffCrossing |= Math.Abs(frame.lateral_m) > (Stage == 2 ? 6f : 2.25f);
        if (frame.progress_m <= 8.4f && frame.phone) Measurement.phone_crossing_s += dt;
        if (frame.vehicle_clearance_m >= 0 && (Measurement.minimum_vehicle_distance_m < 0 || frame.vehicle_clearance_m < Measurement.minimum_vehicle_distance_m))
            Measurement.minimum_vehicle_distance_m = frame.vehicle_clearance_m;
        // Measure the choice at the traffic conflict lane too; an early road entry can still yield safely.
        float conflictProgress = Stage == 2 || Stage == WinterStage ? 6.45f : 1.95f;
        if (Stage >= 2 && !vehicleCleared && frame.progress_m >= conflictProgress - 1.18f && frame.progress_m <= conflictProgress + 1.18f)
        {
            UnsafeGap |= !frame.vehicle_passed && frame.vehicle_ttc_s >= 0 && frame.vehicle_ttc_s < 3f;
            WaitedForVehicle = frame.vehicle_passed;
            vehicleCleared = frame.vehicle_passed;
        }
        if (frame.progress_m >= 8.4f) Exited = true;
    }

    public ObservationEvent Result()
    {
        var result = new ObservationEvent { scenario_id = Stage + 1, measurement_version = 2,
            title = new[] { "Yaya ışığı", "Telefon ve dikkat", "Kamyon ve görüş kontrolü", "Hızlı araç ve geçiş kararı", "Gece ve karda güvenli geçiş" }[Stage],
            pedestrian = Measurement, approach_observed = true, collision = Contact,
            phone_opened = phoneAtEntry || Measurement.phone_crossing_s > 0, reaction_s = -1, reaction_status = "not_required" };
        if (!Exited) result.findings.Add("Karşıya geçiş tamamlanmadı; bu karşılaşma değerlendirilemedi.");
        if (Contact) result.findings.Add("Araçla fiziksel temas oluştu.");
        if (OffCrossing) result.findings.Add("Tanımlı geçiş koridorunun dışından yola girildi veya geçildi.");
        if (Stage == 0 && Entered && Measurement.entry_signal != "GREEN") result.findings.Add("Yola kırmızı yaya ışığında girildi.");
        if (result.phone_opened) result.findings.Add("Karşıya geçerken oyun içi telefon kullanıldı.");
        if (Stage == 2)
        {
            if (Measurement.entered_blind_zone) result.findings.Add("Kamyonun tanımlı ön kör nokta bölgesinden geçildi.");
            if (!Measurement.stopped_at_visibility_edge) result.findings.Add("Kamyonun görüşü kapattığı bölümden sonra, araç şeridinden önce durma kaydedilmedi.");
            if (!Measurement.checked_left || !Measurement.checked_right) result.findings.Add("Görüş noktasında iki yöne kamera çevirme kaydı eksik.");
        }
        if (UnsafeGap) result.findings.Add("Yaklaşan araçla 3 saniyeden kısa süre aralığında çatışma şeridine girildi.");
        if (Stage == 3 && Exited && !WaitedForVehicle) result.findings.Add("Hızlı aracın geçmesi beklenmeden karşıya geçildi.");
        if (Stage == 0 && Entered && Measurement.entry_signal == "GREEN") result.positives.Add("Yola yeşil yaya ışığında girildi.");
        if (Stage == 1 && Exited && !result.phone_opened) result.positives.Add("Geçiş sırasında oyun içi telefon kullanılmadı.");
        if (Stage == 2 && Measurement.stopped_at_visibility_edge && Measurement.checked_left && Measurement.checked_right)
            result.positives.Add("Görüş noktasında durma ve iki yöne kamera çevirme kaydedildi.");
        if (Stage == 2 && Exited && !Measurement.entered_blind_zone) result.positives.Add("Kamyonun tanımlı ön kör nokta bölgesinin dışından geçildi.");
        if (Stage >= 2 && WaitedForVehicle) result.positives.Add("Yaklaşan aracın geçmesi beklendi.");
        if (Stage == WinterStage && Exited && !UnsafeGap && !WaitedForVehicle && !Contact)
            result.positives.Add("Araçla tehlikeli zaman aralığına girmeden geçildi.");
        result.passed = Exited && result.findings.Count == 0;
        Measurement.outcome = !Exited ? "incomplete" : result.passed ? "correct" : "error";
        result.yielded = WaitedForVehicle;
        result.reason = result.findings.Count > 0 ? string.Join(" ", result.findings) : string.Join(" ", result.positives);
        return result;
    }
}
