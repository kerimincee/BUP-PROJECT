#nullable disable
using System;
using System.Collections.Generic;

// Shared wire contract: Unity JsonUtility and desktop System.Text.Json IncludeFields.
[Serializable]
public sealed class ObservationSession
{
    public int schema_version = 1;
    public int measurement_version;
    public int monitored_signals, monitored_crosswalks, planned_encounters;
    public string distance_measurement_basis;
    public string session_id, participant_code, started_utc, ended_utc, end_reason;
    public string scenario_code = "five_event_city_v1";
    public string status = "in_progress";
    public float duration_s, speed_limit_kmh;
    public List<ObservationSample> samples = new List<ObservationSample>();
    public List<ObservationEvent> events = new List<ObservationEvent>();
    public List<ObservationAction> actions = new List<ObservationAction>();
    public List<ObservationAssessment> assessments = new List<ObservationAssessment>();
}

[Serializable]
public sealed class ObservationSample
{
    public float time_s, speed_kmh, throttle, brake, steering_deg;
    public float x, y, z, heading_deg, route_m, route_distance_m;
    public int scenario_id;
    public string phase, blinker;
    public bool handbrake, phone_opened;
}

[Serializable]
public sealed class ObservationEvent
{
    public PedestrianEncounterMeasurement pedestrian;
    public int measurement_version;
    public int scenario_id;
    public string title, reason;
    public bool passed, phone_opened, unsafe_pass, collision, near_miss, yielded;
    public float time_s, max_speed_kmh, overspeed_s, decision_speed_kmh, reaction_s, closest_pedestrian_m;
    public string reaction_status, brake_status;
    public float first_brake_distance_m = -1f, stop_distance_m = -1f;
    public bool stopped_on_crossing;
    public float winter_entry_speed_kmh = -1f, winter_braking_travel_m = -1f;
    public bool approach_observed;
    public List<string> findings = new List<string>();
    public List<string> positives = new List<string>();
}

[Serializable]
public sealed class PedestrianEncounterMeasurement
{
    public string entry_signal, outcome;
    public float waiting_s, phone_crossing_s;
    public float vehicle_distance_m = -1f, vehicle_ttc_s = -1f;
    public float minimum_vehicle_distance_m = -1f;
    public float vehicle_visible_at_s = -1f, first_vehicle_look_s = -1f;
    public bool checked_left, checked_right, stopped_at_visibility_edge, entered_blind_zone;
}

[Serializable]
public sealed class ObservationAssessment
{
    public string kind, location, outcome, detail, signal_state;
    public float time_s, speed_kmh, duration_s;
    public float first_brake_distance_m = -1f, stop_distance_m = -1f;
}

[Serializable]
public sealed class ObservationAction
{
    public float time_s;
    public string kind, detail;
}
