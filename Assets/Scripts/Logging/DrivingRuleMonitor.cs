using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Observable driving rules. Yellow and overtaking without a measured risk remain informational.</summary>
public sealed class DrivingRuleMonitor
{
    sealed class Signal
    {
        public readonly List<CarTrafficLight> Heads = new List<CarTrafficLight>();
        public float At, Previous, Brake = -1f, Stop = -1f, StoppedAt = -1f;
        public bool Passed, StopReported, EnteredBraking, InApproach;
        public string Name;
    }
    sealed class Crossing
    {
        public CityDrivingRoute.Event Item;
        public float StoppedAt = -1f;
        public bool Reported;
    }
    readonly CityDrivingRoute route;
    readonly Rigidbody driver;
    readonly Action<ObservationAssessment> report;
    readonly List<Signal> signals = new List<Signal>();
    readonly List<Crossing> crossings = new List<Crossing>();
    readonly List<Rigidbody> cars = new List<Rigidbody>();
    readonly float limit;
    public float FrontExtent { get; private set; } = 2.4f;
    public float RearExtent { get; private set; } = 2.4f;
    public bool GeometryMeasured { get; private set; }
    public int SignalCount => signals.Count;
    public int CrossingCount => crossings.Count;
    float previousBrake, overspeedStart = -1f, peakSpeed, leftStart = -1f;
    bool initial = true, overtaking, overtakeRisk, passedTarget;
    string riskReason;
    Rigidbody lead, target;

    public DrivingRuleMonitor(CityDrivingRoute route, Rigidbody driver, float limit, Action<ObservationAssessment> report,
        CarTrafficLight[] lights, IEnumerable<Rigidbody> traffic)
    {
        this.route = route; this.driver = driver; this.limit = limit; this.report = report;
        MeasureVehicle();
        if (traffic != null) cars.AddRange(traffic);
        foreach (var e in route.Events) if (e.MarkedCrossing) crossings.Add(new Crossing { Item = e });
        foreach (var light in lights)
        {
            if (light == null || !light.isActiveAndEnabled) continue;
            float lateral; float at = route.Project(light.StopLinePosition, 0f, route.Length, out lateral);
            Vector3 forward; route.Sample(at, out forward);
            if (lateral > 12f || Vector3.Dot(forward, light.ApproachDirection) > -0.7f) continue;
            Signal group = signals.Find(s => Mathf.Abs(s.At - at) < 2f);
            if (group == null) { group = new Signal { At = at, Name = (light.transform.parent != null ? light.transform.parent.name : light.name) + " · rota " + at.ToString("F1") + " m" }; signals.Add(group); }
            group.Heads.Add(light);
        }
    }
    void MeasureVehicle()
    {
        float front = 0f, rear = 0f;
        foreach (var collider in driver.GetComponentsInChildren<Collider>())
        {
            if (!collider.enabled || collider.isTrigger || collider.GetComponentInParent<Rigidbody>() != driver) continue;
            Bounds b = collider.bounds;
            for (int x = -1; x <= 1; x += 2) for (int y = -1; y <= 1; y += 2) for (int z = -1; z <= 1; z += 2)
            {
                var box = collider as BoxCollider;
                Vector3 world = box != null ? box.transform.TransformPoint(box.center + Vector3.Scale(box.size * 0.5f, new Vector3(x,y,z)))
                    : b.center + Vector3.Scale(b.extents, new Vector3(x,y,z));
                Vector3 local = driver.transform.InverseTransformPoint(world);
                front = Mathf.Max(front, local.z); rear = Mathf.Max(rear, -local.z);
            }
        }
        if (front > 0.5f && front < 5f) FrontExtent = front;
        if (rear > 0.5f && rear < 5f) RearExtent = rear;
        GeometryMeasured = front > 0.5f && front < 5f && rear > 0.5f && rear < 5f;
    }
    public void Tick(float time, float progress, float speed, float brake)
    {
        Vector3 forward; Vector3 centre = route.Sample(progress, out forward);
        bool aligned = Vector3.Dot((driver.rotation * Vector3.forward), forward) > 0.7f;
        float side = Vector3.Dot(driver.position - centre, Vector3.Cross(Vector3.up, forward));
        float frontProgress = progress + FrontExtent * Mathf.Max(0f, Vector3.Dot((driver.rotation * Vector3.forward), forward));
        foreach (var signal in signals)
        {
            float gap = signal.At - frontProgress;
            bool consistent; LightState state = ReadSignal(signal, out consistent);
            bool stopRequired = state == LightState.RED || state == LightState.RED_AND_YELLOW;
            bool approach = !signal.Passed && gap > 0f && gap < 80f && aligned && Mathf.Abs(side) < 6f;
            if (approach && consistent)
            {
                if (!signal.InApproach && brake > 0.1f && (initial || previousBrake > 0.1f)) signal.EnteredBraking = true;
                signal.InApproach = true;
                if (signal.Brake < 0f && brake > 0.1f && previousBrake <= 0.1f && !initial) signal.Brake = gap;
                if (speed < 1f)
                {
                    if (signal.StoppedAt < 0f) signal.StoppedAt = time;
                    if (time - signal.StoppedAt >= 0.5f && !signal.StopReported && stopRequired)
                    {
                        signal.StopReported = true; signal.Stop = gap;
                        Emit("signal_stop", signal.Name, "correct", "Kırmızı ışıkta durma çizgisinden önce durdu.", speed, signal.Brake, gap, state.ToString());
                    }
                }
                else signal.StoppedAt = -1f;
            }
            if (!initial && !signal.Passed && signal.Previous > 0f && gap <= 0f && gap > -25f && aligned && Mathf.Abs(side) < 6f)
            {
                signal.Passed = true;
                string outcome = !consistent ? "info" : stopRequired ? "error" : state == LightState.GREEN || state == LightState.BLINK_GREEN ? "correct" : "info";
                string detail = !consistent ? "Aynı yaklaşımın sinyal lambaları tutarsız; geçiş puanlanmadı."
                    : stopRequired ? "Ön tampon durma çizgisini kırmızı ışıkta geçti."
                    : outcome == "correct" ? "Durma çizgisini yeşil ışıkta geçti."
                    : "Durma çizgisini sarı ışıkta geçti; ayrı inceleme gerekir.";
                if (signal.Brake < 0f && signal.EnteredBraking) detail += " Yaklaşım bölgesine zaten fren basılı girdi; ilk fren mesafesi belirlenemedi.";
                Emit("signal_pass", signal.Name, outcome, detail, speed, signal.Brake, signal.Stop, state.ToString());
            }
            signal.Previous = gap;
        }
        foreach (var crossing in crossings)
        {
            var e = crossing.Item;
            float distance = Vector3.Dot(e.Center - driver.position, e.Forward);
            float lateral = Mathf.Abs(Vector3.Dot(driver.position - e.Center, e.Right));
            bool overlap = distance - FrontExtent <= 1.3f && distance + RearExtent >= -1.3f && lateral < CityDrivingRoute.SidewalkOffset
                && Vector3.Dot((driver.rotation * Vector3.forward), e.Forward) > 0.7f;
            if (overlap && speed < 1f)
            {
                if (crossing.StoppedAt < 0f) crossing.StoppedAt = time;
                if (!crossing.Reported && time - crossing.StoppedAt >= 0.5f)
                {
                    crossing.Reported = true;
                    Emit("crosswalk_stop", e.Location, "error", "Araç gövdesi yaya geçidi alanındayken en az 0,5 saniye durdu.", speed, -1, distance - FrontExtent);
                }
            }
            else crossing.StoppedAt = -1f;
        }
        if (speed > limit + 0.5f)
        {
            if (overspeedStart < 0f) overspeedStart = time;
            peakSpeed = Mathf.Max(peakSpeed, speed);
        }
        else FlushSpeed(time);
        bool maneuver = route.Maneuvers.Exists(m => progress >= m.Start - 5f && progress <= m.End + 5f);
        bool left = aligned && side < -CityDrivingRoute.LaneOffset && side > -8f && speed > 5f && !maneuver;
        if (!left && leftStart < 0f) lead = FindLead(forward);
        if (left)
        {
            if (leftStart < 0f) { leftStart = time; target = lead; overtaking = target != null; overtakeRisk = passedTarget = false; riskReason = ""; }
            if (target != null && Vector3.Dot(target.position - driver.position, forward) < -FrontExtent - 2f) passedTarget = true;
            foreach (var car in cars)
            {
                if (car == null || !car.gameObject.activeInHierarchy || Vector3.Dot((car.rotation * Vector3.forward), forward) > -0.7f) continue;
                Vector3 delta = car.position - driver.position;
                if (Vector3.Dot(delta, forward) > 0f && delta.magnitude < 30f && Mathf.Abs(Vector3.Dot(delta, Vector3.Cross(Vector3.up, forward))) < 3f)
                    { overtakeRisk = true; riskReason = "Karşıdan gelen araç 30 metre içindeydi."; }
            }
            foreach (var e in route.Events) if (e.MarkedCrossing && Mathf.Abs(e.Distance - progress) < 30f) { overtakeRisk = true; riskReason = "Yaya geçidine 30 metreden yakınken karşı şeride çıktı."; }
            foreach (var s in signals) if (Mathf.Abs(s.At - progress) < 30f) { overtakeRisk = true; riskReason = "Sinyal kontrollü kavşağa 30 metreden yakınken karşı şeride çıktı."; }
        }
        else FlushLane(time, speed);
        previousBrake = brake; initial = false;
    }
    Rigidbody FindLead(Vector3 forward)
    {
        Rigidbody found = null; float gap = 35f;
        foreach (var car in cars)
        {
            if (car == null || !car.gameObject.activeInHierarchy || Vector3.Dot((car.rotation * Vector3.forward), forward) < 0.7f) continue;
            Vector3 delta = car.position - driver.position; float along = Vector3.Dot(delta, forward);
            if (along > FrontExtent && along < gap && Mathf.Abs(Vector3.Dot(delta, Vector3.Cross(Vector3.up, forward))) < 3f) { found = car; gap = along; }
        }
        return found;
    }
    static LightState ReadSignal(Signal signal, out bool consistent)
    {
        consistent = true; bool found = false; LightState state = LightState.LOOP_BACK;
        foreach (var light in signal.Heads)
        {
            if (light == null || !light.isActiveAndEnabled) continue;
            if (found && state != light.State) consistent = false;
            state = light.State; found = true;
        }
        if (!found) consistent = false;
        return state;
    }
    void FlushSpeed(float time)
    {
        if (overspeedStart >= 0f && time - overspeedStart >= 0.5f)
            Emit("overspeed", "Güzergâh", "error", "Hız sınırının üzerinde sürüş.", peakSpeed, duration: time - overspeedStart);
        overspeedStart = -1f; peakSpeed = 0f;
    }
    void FlushLane(float time, float speed)
    {
        if (leftStart < 0f) return;
        if (time - leftStart >= 0.3f)
            Emit(overtaking ? "overtake" : "opposing_lane", "Güzergâh", overtakeRisk ? "error" : "info",
                (overtaking ? passedTarget ? "Öndeki aracı karşı şeride çıkarak geçti. " : "Öndeki araç için karşı şeride çıkıp sollama girişimi yaptı. " : "Karşı şeride çıktı. ")
                + (overtakeRisk ? riskReason : "Ek risk ölçülmedi; tek başına hatalı sollama olarak puanlanmadı."), speed, duration: time - leftStart);
        leftStart = -1f;
    }
    public void Finish(float time, float speed) { FlushSpeed(time); FlushLane(time, speed); }
    void Emit(string kind, string place, string outcome, string detail, float speed, float brake = -1f, float stop = -1f, string signal = "", float duration = 0f)
    {
        report(new ObservationAssessment { kind = kind, location = place, outcome = outcome, detail = detail, speed_kmh = speed,
            first_brake_distance_m = brake, stop_distance_m = stop, signal_state = signal, duration_s = duration });
    }
}
