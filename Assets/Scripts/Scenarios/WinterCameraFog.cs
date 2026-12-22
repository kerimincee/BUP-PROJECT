using UnityEngine;

/// <summary>Depth fog for the flat cockpit view, including scenery that ignores Unity's scene fog.</summary>
[RequireComponent(typeof(Camera))]
public sealed class WinterCameraFog : MonoBehaviour
{
    Camera view;
    Material effect;
    DepthTextureMode previousDepthMode;

    public void Configure(float visibility, Color mist)
    {
        var shader = Resources.Load<Shader>("WinterDepthFog");
        if (shader == null || !shader.isSupported) return;
        view = GetComponent<Camera>();
        previousDepthMode = view.depthTextureMode;
        view.depthTextureMode |= DepthTextureMode.Depth;
        effect = new Material(shader);
        effect.SetFloat("_Visibility", visibility);
        effect.SetColor("_Mist", mist);
    }

    void OnRenderImage(RenderTexture source, RenderTexture destination)
    {
        if (effect != null) Graphics.Blit(source, destination, effect);
        else Graphics.Blit(source, destination);
    }

    void OnDisable()
    {
        if (view != null) view.depthTextureMode = previousDepthMode;
        if (effect != null) Destroy(effect);
        effect = null;
    }
}
