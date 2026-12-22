using System.Globalization;
using System.Text;

namespace Bup.Analytics.Core;

public static class PedestrianReport
{
    public static void ExportCsv(ObservationSession session, string path)
    {
        var csv = new StringBuilder("session_id,scenario_id,title,outcome,waiting_s,entry_signal,phone_crossing_s,vehicle_distance_m,vehicle_ttc_s,minimum_vehicle_distance_m,checked_left,checked_right,stopped_at_visibility_edge,entered_blind_zone,waited_for_vehicle,contact,reason,vehicle_visible_at_s,first_vehicle_look_s\r\n");
        foreach (var e in session.events)
        {
            var m = e.pedestrian;
            object?[] row = { session.session_id, e.scenario_id, e.title, m?.outcome ?? "unavailable", m?.waiting_s, m?.entry_signal,
                m?.phone_crossing_s, Available(m?.vehicle_distance_m), Available(m?.vehicle_ttc_s), Available(m?.minimum_vehicle_distance_m),
                m?.checked_left, m?.checked_right, m?.stopped_at_visibility_edge, m?.entered_blind_zone, e.yielded, e.collision, e.reason, Available(m?.vehicle_visible_at_s), Available(m?.first_vehicle_look_s) };
            csv.AppendLine(string.Join(",", row.Select(Escape)));
        }
        File.WriteAllText(path, csv.ToString(), new UTF8Encoding(true));
    }
    static float? Available(float? value) => value >= 0 ? value : null;
    static string Escape(object? value)
    {
        string text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        if (text.Length > 0 && "=+-@".Contains(text[0])) text = "'" + text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }
}
