using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Applies local course weather and restores the scene and tyre settings on exit.</summary>
public sealed class WinterStageEnvironment : IDisposable
{
    public const float VisibilityMetres = 36f;
    public const float DrivingVisibilityMetres = 26f;
    public const float IceGrip = 0.48f;

    readonly bool fog = RenderSettings.fog;
    readonly FogMode fogMode = RenderSettings.fogMode;
    readonly Color fogColor = RenderSettings.fogColor;
    readonly float fogStart = RenderSettings.fogStartDistance, fogEnd = RenderSettings.fogEndDistance;
    readonly AmbientMode ambientMode = RenderSettings.ambientMode;
    readonly Color ambientLight = RenderSettings.ambientLight;
    readonly float reflectionIntensity = RenderSettings.reflectionIntensity;
    readonly Material skybox = RenderSettings.skybox;
    readonly Dictionary<Light, float> daylight = new Dictionary<Light, float>();
    readonly Dictionary<Camera, (CameraClearFlags flags, Color background)> cameras =
        new Dictionary<Camera, (CameraClearFlags, Color)>();
    readonly List<(WheelCollider wheel, WheelFrictionCurve forward, WheelFrictionCurve sideways)> tyres =
        new List<(WheelCollider, WheelFrictionCurve, WheelFrictionCurve)>();
    readonly GameObject snow;
    readonly Material snowMaterial;
    GameObject driverLight;
    WinterCameraFog drivingFog;
    bool disposed;

    public WinterStageEnvironment(Transform participant, WheelCollider[] wheels = null, float visibilityMetres = VisibilityMetres)
    {
        var night = new Color(0.045f, 0.065f, 0.1f);
        var mist = wheels != null ? new Color(0.27f, 0.32f, 0.39f) : night;
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.20f, 0.24f, 0.34f);
        RenderSettings.reflectionIntensity = 0.35f;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = mist;
        RenderSettings.fogStartDistance = 8f;
        RenderSettings.fogEndDistance = visibilityMetres;
        foreach (var light in UnityEngine.Object.FindObjectsOfType<Light>())
        {
            if (light.type != LightType.Directional) continue;
            daylight.Add(light, light.intensity);
            light.intensity *= 0.18f;
        }
        foreach (var camera in Camera.allCameras)
        {
            if (camera.clearFlags != CameraClearFlags.Skybox && camera.clearFlags != CameraClearFlags.SolidColor) continue;
            cameras.Add(camera, (camera.clearFlags, camera.backgroundColor));
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = mist;
        }
        if (wheels != null)
        {
            foreach (var wheel in wheels)
            {
                var forward = wheel.forwardFriction;
                var sideways = wheel.sidewaysFriction;
                tyres.Add((wheel, forward, sideways));
                forward.stiffness *= IceGrip;
                sideways.stiffness *= IceGrip;
                wheel.forwardFriction = forward;
                wheel.sidewaysFriction = sideways;
            }
            driverLight = AddHeadlight(participant, new Vector3(0f, 0.85f, 1.85f), 65f, visibilityMetres);
        }

        snow = new GameObject("Winter Snow");
        snow.transform.position = participant.position + Vector3.up * 6f;
        var particles = snow.AddComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = particles.main;
        main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(3.5f, 5f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.07f);
        main.startColor = new Color(0.85f, 0.91f, 1f, 0.8f);
        main.maxParticles = 1500;
        var emission = particles.emission;
        emission.rateOverTime = 280f;
        var shape = particles.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(22f, 4f, 26f);
        var velocity = particles.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);
        velocity.y = new ParticleSystem.MinMaxCurve(-2.7f, -1.8f);
        velocity.z = new ParticleSystem.MinMaxCurve(-0.25f, 0.35f);
        snowMaterial = new Material(Shader.Find("Sprites/Default"));
        particles.GetComponent<ParticleSystemRenderer>().sharedMaterial = snowMaterial;
        particles.Play();
    }

    public void AttachDrivingFog(Camera camera)
    {
        if (disposed || camera == null || UnityEngine.XR.XRSettings.isDeviceActive ||
            (drivingFog != null && drivingFog.gameObject == camera.gameObject)) return;
        if (drivingFog != null)
        {
            drivingFog.enabled = false;
            UnityEngine.Object.Destroy(drivingFog);
        }
        drivingFog = camera.gameObject.AddComponent<WinterCameraFog>();
        drivingFog.Configure(DrivingVisibilityMetres, RenderSettings.fogColor);
    }

    public void Follow(Transform participant)
    {
        if (snow != null) snow.transform.position = participant.position + Vector3.up * 6f;
    }

    public static GameObject AddHeadlight(Transform vehicle, Vector3 localPosition, float angle, float range = VisibilityMetres)
    {
        var root = new GameObject("Winter Headlight");
        root.transform.SetParent(vehicle, false);
        root.transform.localPosition = localPosition;
        root.transform.localRotation = Quaternion.Euler(4f, 0f, 0f);
        var light = root.AddComponent<Light>();
        light.type = LightType.Spot;
        light.color = new Color(0.84f, 0.91f, 1f);
        light.range = range;
        light.spotAngle = angle;
        light.intensity = 2.4f;
        return root;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        RenderSettings.fog = fog;
        RenderSettings.fogMode = fogMode;
        RenderSettings.fogColor = fogColor;
        RenderSettings.fogStartDistance = fogStart;
        RenderSettings.fogEndDistance = fogEnd;
        RenderSettings.ambientMode = ambientMode;
        RenderSettings.ambientLight = ambientLight;
        RenderSettings.reflectionIntensity = reflectionIntensity;
        RenderSettings.skybox = skybox;
        foreach (var item in daylight)
            if (item.Key != null) item.Key.intensity = item.Value;
        foreach (var item in cameras)
        {
            if (item.Key == null) continue;
            item.Key.clearFlags = item.Value.flags;
            item.Key.backgroundColor = item.Value.background;
        }
        foreach (var tyre in tyres)
        {
            if (tyre.wheel == null) continue;
            tyre.wheel.forwardFriction = tyre.forward;
            tyre.wheel.sidewaysFriction = tyre.sideways;
        }
        if (drivingFog != null)
        {
            drivingFog.enabled = false;
            UnityEngine.Object.Destroy(drivingFog);
        }
        if (snow != null) UnityEngine.Object.Destroy(snow);
        if (snowMaterial != null) UnityEngine.Object.Destroy(snowMaterial);
        if (driverLight != null) UnityEngine.Object.Destroy(driverLight);
    }
}
