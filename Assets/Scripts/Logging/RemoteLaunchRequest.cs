using System;

[Serializable]
public sealed class RemoteLaunchRequest
{
    public string session_id = "", participant_code = "", scenario_key = "five_event_city_v1", output_directory = "";
    public DrivingExperimentSettings configuration = new DrivingExperimentSettings();
}

[Serializable]
public sealed class DrivingExperimentSettings
{
    public string simulation_type = "driver";
    public float pedestrian_speed_mps = 1.5f, fast_vehicle_speed_kmh = 50f;
    public float pedestrian_red_seconds = 8f;
    public bool IsPedestrian => simulation_type == "pedestrian";
    public string ScenarioKey => IsPedestrian ? "pedestrian_route_v1" : "five_event_city_v1";
    // Saved simulation association; personal details remain in participants.
    public string participant_id = "";
    public int same_direction_cars = 12, oncoming_cars = 8;
    public float traffic_speed_kmh = 30f, speed_limit_kmh = 50f;
}
