using UnityEngine;
using UnityEngine.UI;

// A world-space canvas is rendered by both XR eyes; IMGUI is only a desktop overlay.
public sealed class ScenarioVrHud
{
    GameObject root;
    Text speed, navigation, phone;
    Camera attached;
    public static Camera FindView(Transform participant)
    {
        foreach (var camera in participant.GetComponentsInChildren<Camera>())
            if (camera.isActiveAndEnabled && camera.targetTexture == null && camera.stereoTargetEye != StereoTargetEyeMask.None)
                return camera;
        return null;
    }
    public void Show(Camera camera, string speedText, string navigationText, string phoneText)
    {
        if (!UnityEngine.XR.XRSettings.isDeviceActive || camera == null || !camera.isActiveAndEnabled)
        { Hide(); return; }
        if (root == null || attached != camera)
        {
            Dispose(); attached = camera;
            root = new GameObject("Scenario VR HUD", typeof(RectTransform), typeof(Canvas));
            // Respect the actual view mask, including rigs that hide their own layer.
            int layer = LayerMask.NameToLayer("UI");
            if (layer < 0 || (camera.cullingMask & (1 << layer)) == 0)
            {
                layer = 0;
                while (layer < 31 && (camera.cullingMask & (1 << layer)) == 0) layer++;
            }
            root.layer = layer;
            root.transform.SetParent(camera.transform, false);
            var rect = (RectTransform)root.transform;
            rect.sizeDelta = new Vector2(1000, 600);
            rect.localPosition = new Vector3(0, -0.12f, Mathf.Max(1.5f, camera.nearClipPlane + 0.5f));
            rect.localScale = Vector3.one * 0.001f;
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = camera;
            speed = Panel("Speed", new Vector2(-300, -180), new Vector2(350, 100), 30);
            navigation = Panel("Navigation", new Vector2(0, 180), new Vector2(520, 140), 30);
            phone = Panel("Phone", new Vector2(280, -130), new Vector2(360, 180), 25);
        }
        root.SetActive(true);
        speed.text = speedText; navigation.text = navigationText; phone.text = phoneText;
        phone.transform.parent.gameObject.SetActive(!string.IsNullOrEmpty(phoneText));
    }
    Text Panel(string name, Vector2 position, Vector2 size, int fontSize)
    {
        var panel = new GameObject(name, typeof(RectTransform), typeof(Image));
        panel.layer = root.layer; panel.transform.SetParent(root.transform, false);
        var rect = (RectTransform)panel.transform; rect.sizeDelta = size; rect.anchoredPosition = position;
        panel.GetComponent<Image>().color = new Color(0.025f, 0.06f, 0.10f, 0.92f);
        panel.GetComponent<Image>().raycastTarget = false;
        var label = new GameObject("Text", typeof(RectTransform), typeof(Text));
        label.layer = root.layer; label.transform.SetParent(panel.transform, false);
        var textRect = (RectTransform)label.transform;
        textRect.anchorMin = Vector2.zero; textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(12, 8); textRect.offsetMax = new Vector2(-12, -8);
        var text = label.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = fontSize; text.color = Color.white; text.alignment = TextAnchor.MiddleCenter;
        text.horizontalOverflow = HorizontalWrapMode.Wrap; text.raycastTarget = false;
        return text;
    }
    public void Hide() { if (root != null) root.SetActive(false); }
    public void Dispose()
    {
        if (root != null) Object.Destroy(root);
        root = null; attached = null;
    }
}
