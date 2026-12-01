using UnityEngine;

/// <summary>Shared, responsive launch shell. Only drawn before driving starts.</summary>
public static class LaunchMenuGUI
{
    public static GUIStyle Button { get; private set; }
    public static GUIStyle PrimaryButton { get; private set; }
    public static GUIStyle SelectedButton { get; private set; }
    public static GUIStyle TextField { get; private set; }
    static GUIStyle title, subtitle, heroTitle, heroBody, eyebrow, stepLabel, footer, cardStyle, shadowStyle;
    static Texture2D background, card, shadow, tint, button, hover, primary, selected;
    static GUISkin skin;
    static bool backgroundLoaded;
    static Matrix4x4 previousMatrix;
    static Color previousColor;

    static void Ensure()
    {
        ProfessionalGUI.Ensure();
        if (!backgroundLoaded)
        {
            background = Resources.Load<Texture2D>("UI/LaunchBackground");
            backgroundLoaded = true;
        }
        if (skin == GUI.skin && Button != null) return;
        skin = GUI.skin;
        // Reuse generated assets across skin changes instead of leaking textures.
        if (card == null)
        {
            card = Rounded(new Color(0.035f, 0.065f, 0.09f, 0.97f));
            shadow = Rounded(new Color(0f, 0f, 0f, 0.28f));
            button = Rounded(new Color(0.10f, 0.16f, 0.20f));
            hover = Rounded(new Color(0.17f, 0.28f, 0.33f));
            primary = Rounded(new Color(0.04f, 0.65f, 0.62f));
            selected = Rounded(new Color(0.10f, 0.35f, 0.36f));
            tint = new Texture2D(2, 64, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < 64; y++) for (int x = 0; x < 2; x++)
                tint.SetPixel(x, y, new Color(0.015f, 0.04f, 0.06f, Mathf.Lerp(0.88f, 0.30f, y / 63f)));
            tint.Apply();
        }
        Button = ButtonStyle(button, hover);
        PrimaryButton = ButtonStyle(primary, hover);
        SelectedButton = ButtonStyle(selected, hover);
        title = new GUIStyle(ProfessionalGUI.Header) { fontSize = 29, margin = new RectOffset(0, 0, 12, 7) };
        subtitle = new GUIStyle(ProfessionalGUI.SubHeader) { fontSize = 14, margin = new RectOffset(0, 0, 0, 14) };
        heroTitle = new GUIStyle(ProfessionalGUI.Header) { fontSize = 46 };
        cardStyle = new GUIStyle { normal = { background = card }, border = new RectOffset(16, 16, 16, 16) };
        shadowStyle = new GUIStyle { normal = { background = shadow }, border = new RectOffset(16, 16, 16, 16) };
        heroBody = new GUIStyle(ProfessionalGUI.Label) { fontSize = 18, normal = { textColor = new Color(0.77f, 0.84f, 0.86f) } };
        eyebrow = new GUIStyle(ProfessionalGUI.Section) { fontSize = 12, normal = { textColor = new Color(0.34f, 0.9f, 0.82f) } };
        stepLabel = new GUIStyle(ProfessionalGUI.Muted) { fontSize = 11, alignment = TextAnchor.MiddleCenter };
        footer = new GUIStyle(ProfessionalGUI.Muted) { fontSize = 11, alignment = TextAnchor.MiddleCenter };
        TextField = new GUIStyle(GUI.skin.textField)
        {
            fontSize = 18, fixedHeight = 48f, padding = new RectOffset(16, 16, 13, 10),
            border = new RectOffset(16, 16, 16, 16),
            normal = { background = button, textColor = Color.white },
            focused = { background = selected, textColor = Color.white }
        };
    }

    public static void Begin(string heading, string description, int step, ref Vector2 scroll)
    {
        Ensure();
        previousMatrix = GUI.matrix;
        previousColor = GUI.color;
        GUI.color = Color.white;
        // Render the photograph at native screen size before scaling the menu contents.
        if (background != null) GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), background, ScaleMode.ScaleAndCrop);
        else Fill(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0.025f, 0.06f, 0.08f));
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), tint);
        float scale = Mathf.Clamp(Screen.height / 900f, 0.8f, 1.15f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        float width = Screen.width / scale, height = Screen.height / scale;
        bool wide = width >= 1000f;
        float shellWidth = Mathf.Min(wide ? 1100f : 600f, width - 40f);
        float shellHeight = Mathf.Min(700f, height - 100f);
        var shell = new Rect((width - shellWidth) * 0.5f, (height - shellHeight) * 0.5f, shellWidth, shellHeight);
        float cardWidth = wide ? 600f : shellWidth;
        var panel = new Rect(shell.xMax - cardWidth, shell.y, cardWidth, shell.height);
        if (wide)
        {
            float leftWidth = shellWidth - cardWidth - 54f;
            GUI.Label(new Rect(shell.x, shell.y + 22f, leftWidth, 26f), "BUP  /  SÜRÜŞ SİMÜLATÖRÜ", eyebrow);
            Fill(new Rect(shell.x, shell.y + 88f, 44f, 3f), new Color(0.2f, 0.85f, 0.77f));
            GUI.Label(new Rect(shell.x, shell.y + 118f, leftWidth, 150f), "Her sürüş,\nyeni bir karar.", heroTitle);
            GUI.Label(new Rect(shell.x, shell.y + 286f, leftWidth - 20f, 120f),
                "Şehrin ritmine katıl.\nYolu gözlemle, güvenle ilerle.", heroBody);
            GUI.Label(new Rect(shell.x, shell.yMax - 80f, leftWidth, 48f), "ŞEHİR İÇİ SÜRÜŞ\nYaya etkileşimi ve sürücü değerlendirmesi", subtitle);
        }
        GUI.Box(new Rect(panel.x - 8f, panel.y + 8f, panel.width + 16f, panel.height + 12f), GUIContent.none, shadowStyle);
        GUI.Box(panel, GUIContent.none, cardStyle);
        Fill(new Rect(panel.x + 32f, panel.y, panel.width - 64f, 3f), new Color(0.2f, 0.85f, 0.77f));
        GUILayout.BeginArea(new Rect(panel.x + 32f, panel.y + 24f, panel.width - 64f, panel.height - 48f));
        GUILayout.BeginHorizontal();
        string[] steps = { "01  OTURUM", "02  HAZIRLIK", "03  SÜRÜŞ" };
        for (int i = 0; i < steps.Length; i++)
        {
            Color old = GUI.color;
            GUI.color = i == step - 1 ? new Color(0.35f, 0.95f, 0.85f) : new Color(0.68f, 0.75f, 0.79f);
            GUILayout.Label(steps[i], stepLabel, GUILayout.Height(24f));
            GUI.color = old;
        }
        GUILayout.EndHorizontal();
        GUILayout.Label(heading, title);
        GUILayout.Label(description, subtitle);
        scroll = GUILayout.BeginScrollView(scroll, false, false);
    }

    public static void End()
    {
        GUILayout.EndScrollView();
        GUILayout.Space(12f);
        GUILayout.Label("BUP  •  Güvenli sürüş için her karar önemli.", footer, GUILayout.Height(20f));
        GUILayout.EndArea();
        GUI.matrix = previousMatrix;
        GUI.color = previousColor;
    }

    static GUIStyle ButtonStyle(Texture2D normal, Texture2D over)
    {
        return new GUIStyle(ProfessionalGUI.Button)
        {
            fixedHeight = 48f, fontSize = 15, wordWrap = true,
            border = new RectOffset(16, 16, 16, 16), margin = new RectOffset(0, 0, 5, 5),
            normal = { background = normal, textColor = Color.white },
            hover = { background = over, textColor = Color.white },
            active = { background = over, textColor = Color.white },
            focused = { background = over, textColor = Color.white }
        };
    }

    static Texture2D Rounded(Color color)
    {
        var texture = new Texture2D(64, 64, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
        {
            float dx = Mathf.Max(16f - (x + 0.5f), x + 0.5f - 48f, 0f);
            float dy = Mathf.Max(16f - (y + 0.5f), y + 0.5f - 48f, 0f);
            var pixel = color;
            pixel.a *= Mathf.Clamp01(16.5f - Mathf.Sqrt(dx * dx + dy * dy));
            texture.SetPixel(x, y, pixel);
        }
        texture.Apply();
        return texture;
    }

    static void Fill(Rect rect, Color color)
    {
        Color old = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = old;
    }
}
