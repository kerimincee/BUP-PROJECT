using System.Collections.Generic;
using UnityEngine;

/// <summary>Collider-free snow cover following the road and leaving driven tyre tracks visible.</summary>
public sealed class WinterRoadSnow : MonoBehaviour
{
    Mesh mesh;
    Material material;

    public static GameObject Create(CityDrivingRoute route, float start, Transform parent)
    {
        var road = new GameObject("Winter road snow");
        road.transform.SetParent(parent, false);
        road.AddComponent<WinterRoadSnow>().Lay(route, start);
        return road;
    }

    void Lay(CityDrivingRoute route, float start)
    {
        float[] offsets = { -6.55f, -5.7f, -4.85f, -4.5f, -3.75f, -3f, -2.25f,
            -1.5f, -0.75f, 0f, 0.75f, 1.5f, 2.05f };
        var vertices = new List<Vector3>();
        var uv = new List<Vector2>();
        var triangles = new List<int>();
        int rows = Mathf.CeilToInt((route.Length - start + 8f) / 1.5f) + 1;
        for (int row = 0; row < rows; row++)
        {
            float distance = Mathf.Min(route.Length + 8f, start + row * 1.5f);
            Vector3 point = route.Sample(distance, out Vector3 forward);
            point += forward * Mathf.Max(0f, distance - route.Length);
            Vector3 across = Vector3.Cross(Vector3.up, forward);
            foreach (float offset in offsets)
            {
                Vector3 vertex = point + across * offset;
                if (Physics.Raycast(vertex + Vector3.up * 0.45f, Vector3.down, out var hit, 0.9f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) vertex.y = hit.point.y;
                vertices.Add(transform.InverseTransformPoint(vertex + Vector3.up * 0.011f));
                uv.Add(new Vector2(offset, distance - start));
            }
            if (row == 0) continue;
            for (int column = 0; column < offsets.Length - 1; column++)
            {
                int a = (row - 1) * offsets.Length + column, b = a + offsets.Length;
                triangles.Add(a); triangles.Add(b); triangles.Add(a + 1);
                triangles.Add(a + 1); triangles.Add(b); triangles.Add(b + 1);
            }
        }
        mesh = new Mesh { name = "Winter road snow strip" };
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
        GetOrCreateRenderer();
    }

    void GetOrCreateRenderer()
    {
        var shader = Resources.Load<Shader>("WinterRoadSnow");
        if (shader == null || !shader.isSupported) return;
        material = new Material(shader);
        gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = gameObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
        if (material != null) Destroy(material);
    }
}
