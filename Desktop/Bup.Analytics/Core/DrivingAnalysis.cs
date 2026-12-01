using System.Globalization;
using System.Text;

namespace Bup.Analytics.Core;

public sealed record DrivingAnalysis(double MaxSpeed, double AverageSpeed, double OverspeedSeconds,
    double CoveredSeconds, int HardBrakingEpisodes, int PhoneEvents, double MaxRouteDistance, int Contacts)
{
    public static DrivingAnalysis From(ObservationSession session)
    {
        double area = 0, covered = 0, overspeed = 0;
        int braking = 0;
        bool wasHardBraking = false;
        for (int i = 1; i < session.samples.Count; i++)
        {
            var a = session.samples[i - 1]; var b = session.samples[i];
            double dt = b.time_s - a.time_s;
            if (dt <= 0 || dt > 1) { wasHardBraking = false; continue; }
            area += (a.speed_kmh + b.speed_kmh) * 0.5 * dt;
            covered += dt;
            // Sampled estimate; not a continuous-time violation detector.
            if (a.speed_kmh > session.speed_limit_kmh + 0.5) overspeed += dt;
            bool hard = (b.speed_kmh - a.speed_kmh) / 3.6 / dt < -3;
            if (hard && !wasHardBraking) braking++;
            wasHardBraking = hard;
        }
        return new DrivingAnalysis(session.samples.Select(s => (double)s.speed_kmh).DefaultIfEmpty(0).Max(),
            covered > 0 ? area / covered : 0, overspeed, covered, braking,
            session.actions.Count(a => a.kind == "phone_opened"),
            session.samples.Select(s => (double)s.route_distance_m).DefaultIfEmpty(0).Max(),
            session.actions.Count(a => a.kind == "physical_contact"));
    }

    public static void ExportCsv(ObservationSession session, string path)
    {
        var csv = new StringBuilder("time_s,speed_kmh,throttle,brake,steering_deg,route_m,route_distance_m,scenario_id,phone_opened\n");
        foreach (var s in session.samples)
            csv.AppendLine(FormattableString.Invariant($"{s.time_s},{s.speed_kmh},{s.throttle},{s.brake},{s.steering_deg},{s.route_m},{s.route_distance_m},{s.scenario_id},{(s.phone_opened ? 1 : 0)}"));
        File.WriteAllText(path, csv.ToString(), new UTF8Encoding(true));
    }
    public static void ExportAssessmentsCsv(ObservationSession session, string path)
    {
        var csv = new StringBuilder("time_s,kind,outcome,location,detail,signal_state,speed_kmh,first_brake_distance_m,stop_distance_m,duration_s\n");
        static string Quote(string value) => "\"" + (value ?? "").Replace("\"", "\"\"") + "\"";
        foreach (var a in session.assessments ?? new List<ObservationAssessment>())
            csv.AppendLine(FormattableString.Invariant($"{a.time_s},{Quote(a.kind)},{Quote(a.outcome)},{Quote(a.location)},{Quote(a.detail)},{Quote(a.signal_state)},{a.speed_kmh},{(a.first_brake_distance_m < 0 ? "" : a.first_brake_distance_m.ToString(CultureInfo.InvariantCulture))},{(a.stop_distance_m < 0 ? "" : a.stop_distance_m.ToString(CultureInfo.InvariantCulture))},{a.duration_s}"));
        File.WriteAllText(path, csv.ToString(), new UTF8Encoding(true));
    }
}
