using System;
using System.IO;
using System.Text;
using UnityEngine;
using VehicleBehaviour;

/// <summary>Durable local outbox. Desktop sync sends completed documents to Supabase.
/// No credentials or network requests occur in the simulation loop.</summary>
public sealed class DrivingObservationRecorder
{
    readonly ObservationSession session;
    readonly string folder, workingPath, readyPath;
    readonly float start;
    float nextSample, nextCheckpoint;
    string previousPhase;
    bool previousPhone, closed, writeWarning;

    public string FilePath => closed ? readyPath : workingPath;
    public bool Closed => closed;

    public DrivingObservationRecorder(string participantCode, float speedLimit, string scenarioCode = "five_event_city_v1", int plannedEncounters = 0)
    {
        start = Time.time;
        session = new ObservationSession
        {
            measurement_version = 2, scenario_code = scenarioCode,
            session_id = Guid.NewGuid().ToString(), started_utc = DateTime.UtcNow.ToString("O"),
            participant_code = string.IsNullOrWhiteSpace(participantCode) ? "P-" + Guid.NewGuid().ToString("N").Substring(0, 8) : participantCode.Trim(),
            speed_limit_kmh = speedLimit, planned_encounters = plannedEncounters
        };
        if (RemoteDrivingSession.Request != null)
        {
            session.session_id = RemoteDrivingSession.Request.session_id;
            session.participant_code = RemoteDrivingSession.Request.participant_code;
        }
        folder = RemoteDrivingSession.Request != null ? RemoteDrivingSession.Request.output_directory
            : Path.Combine(Application.persistentDataPath, "ObservationOutbox");
        workingPath = Path.Combine(folder, session.session_id + ".partial.json");
        readyPath = Path.Combine(folder, session.session_id + ".ready.json");
        Action("session_started", session.scenario_code);
        Save(false);
    }

    public void Sample(WheelVehicle vehicle, Rigidbody body, float speed, float routeProgress,
        float routeDistance, int scenarioId, string phase, bool phone)
    {
        if (closed || vehicle == null || body == null) return;
        session.duration_s = Mathf.Max(0f, Time.time - start);
        if (previousPhase != phase) { Action("phase_changed", phase); previousPhase = phase; }
        if (phone && !previousPhone) Action("phone_opened", "scenario_" + scenarioId);
        previousPhone = phone;
        if (Time.time >= nextSample)
        {
            var blinkers = vehicle.GetComponentInChildren<CarBlinkers>();
            session.samples.Add(new ObservationSample
            {
                time_s = session.duration_s, speed_kmh = speed, throttle = vehicle.Throttle,
                brake = vehicle.breaking, steering_deg = vehicle.Steering, handbrake = vehicle.Handbrake,
                x = body.position.x, y = body.position.y, z = body.position.z,
                heading_deg = body.rotation.eulerAngles.y, route_m = routeProgress, route_distance_m = routeDistance,
                scenario_id = scenarioId, phase = phase, phone_opened = phone,
                blinker = blinkers != null ? blinkers.State.ToString() : "unavailable"
            });
            nextSample = Time.time + 0.1f;
        }
        if (Time.time >= nextCheckpoint) { Save(false); nextCheckpoint = Time.time + 5f; }
    }

    public void Action(string kind, string detail)
    {
        if (closed) return;
        session.actions.Add(new ObservationAction { time_s = Mathf.Max(0f, Time.time - start), kind = kind, detail = detail });
    }

    public void PedestrianSample(ObservationSample sample)
    {
        if (closed) return;
        session.duration_s = Mathf.Max(0f, Time.time - start);
        if (Time.time >= nextSample)
        {
            sample.time_s = session.duration_s;
            session.samples.Add(sample);
            nextSample = Time.time + 0.1f;
        }
        if (Time.time >= nextCheckpoint) { Save(false); nextCheckpoint = Time.time + 5f; }
    }

    public void Event(ObservationEvent result)
    {
        if (closed) return;
        result.time_s = Mathf.Max(0f, Time.time - start);
        session.events.Add(result);
        Action("event_evaluated", result.scenario_id + ": " + result.reason);
        Save(false);
    }

    public void Assessment(ObservationAssessment value)
    {
        if (closed) return;
        value.time_s = Mathf.Max(0f, Time.time - start);
        session.assessments.Add(value);
        Action("driving_assessment", value.detail);
    }
    public void Coverage(int signals, int crossings, bool measuredGeometry) { session.monitored_signals = signals; session.monitored_crosswalks = crossings; session.distance_measurement_basis = measuredGeometry ? "collider_geometry" : "estimated_2.4m"; }

    public void End(string status, string reason)
    {
        if (closed) return;
        Action("session_ended", reason);
        session.status = status;
        session.end_reason = reason;
        session.ended_utc = DateTime.UtcNow.ToString("O");
        session.duration_s = Mathf.Max(0f, Time.time - start);
        // Keep retrying on End if a disk error prevented the atomic final file.
        closed = Save(true);
    }

    bool Save(bool final)
    {
        try
        {
            Directory.CreateDirectory(folder);
            string target = final ? readyPath : workingPath;
            string temporary = target + ".tmp";
            File.WriteAllText(temporary, JsonUtility.ToJson(session), new UTF8Encoding(false));
            if (File.Exists(target)) File.Replace(temporary, target, null);
            else File.Move(temporary, target);
            if (final && File.Exists(workingPath)) File.Delete(workingPath);
            writeWarning = false;
            return true;
        }
        catch (Exception exception)
        {
            if (!writeWarning) Debug.LogWarning("Gözlem kaydı diske yazılamadı: " + exception.GetType().Name);
            writeWarning = true;
            return false;
        }
    }
}
