using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Whole UI in IMGUI (no package needed): health, flasks, boss posture, weak point marker,
/// directional edge-of-screen attack warnings (white = parry, red = perilous), screen flashes,
/// title / pause (accessibility settings) / death / victory screens.
/// Designed on a 1920x1080 virtual canvas and scaled to the real screen.
/// </summary>
public class HUD : MonoBehaviour
{
    class Warning
    {
        public Func<Vector3> src;
        public float start, impact;
        public bool perilous;
    }

    readonly List<Warning> warnings = new List<Warning>();
    Texture2D texL, texR, texT, texB, texVignette, white;
    // Ornements en fer forgé (Resources/HUD). Si absents, l'ancien HUD simple est utilisé.
    Texture2D artVie, artBoss, artFiole, texDisc, texBarShade;
    const float VieScale = 0.62f, BossScale = 0.78f, FioleScale = 0.75f;
    static readonly Rect VieFill = new Rect(66, 186, 654, 26);      // zone de remplissage dans HUD_Vie (px de la texture)
    static readonly Vector2 VieFlasks = new Vector2(160, 228);
    static readonly Rect BossFill = new Rect(170, 140, 660, 10);    // zone de remplissage dans HUD_Boss
    GUIStyle sTitle, sBig, sMid, sSmall, sTiny, sCenter, sButton, sLabelLeft;
    float scale, W, H;

    Color flashColor; float flashAlpha, flashDur = 0.2f, flashStart;
    float hurtAlpha, dodgeAlpha, parryTextT = -10f, breakTextT = -10f;
    bool bossVisible;
    float bossShownAt;
    string msgTitle, msgHint; float msgT = -100f;

    // ------------------------------------------------------------------ API

    public void Warn(Func<Vector3> src, float secondsToImpact, bool perilous)
    {
        warnings.Add(new Warning { src = src, start = Time.time, impact = Time.time + Mathf.Max(0.1f, secondsToImpact), perilous = perilous });
    }
    public void ClearWarnings() { warnings.Clear(); }
    public void Flash(Color c, float duration) { flashColor = c; flashAlpha = c == Color.white ? 0.28f : 0.35f; flashDur = duration; flashStart = Time.unscaledTime; }
    public void Hurt(float amount) { hurtAlpha = Mathf.Max(hurtAlpha, amount); }
    public void DodgeFlash() { dodgeAlpha = 1f; }
    public void ParryText() { parryTextT = Time.unscaledTime; }
    public void BreakText() { breakTextT = Time.unscaledTime; }
    public void ShowBoss() { bossVisible = true; bossShownAt = Time.unscaledTime; }
    public void HideBoss() { bossVisible = false; }
    public void PhaseMessage(string title, string hint) { msgTitle = title; msgHint = hint; msgT = Time.unscaledTime; }

    // ------------------------------------------------------------------ setup

    void Awake()
    {
        white = Texture2D.whiteTexture;
        texL = Gradient(64, 1, (x, y) => Mathf.Pow(1f - x, 1.6f));
        texR = Gradient(64, 1, (x, y) => Mathf.Pow(x, 1.6f));
        texT = Gradient(1, 64, (x, y) => Mathf.Pow(y, 1.6f));
        texB = Gradient(1, 64, (x, y) => Mathf.Pow(1f - y, 1.6f));
        artVie = Resources.Load<Texture2D>("HUD/HUD_Vie");
        artBoss = Resources.Load<Texture2D>("HUD/HUD_Boss");
        artFiole = Resources.Load<Texture2D>("HUD/HUD_Fiole");
        texDisc = Gradient(64, 64, (x, y) =>
        {
            float d = Mathf.Sqrt((x - 0.5f) * (x - 0.5f) + (y - 0.5f) * (y - 0.5f)) * 2f;
            return Mathf.Clamp01((1f - d) * 6f);
        });
        // reflet vertical de la jauge (plus clair en haut, sombre en bas)
        texBarShade = Gradient(1, 32, (x, y) => Mathf.Lerp(0.55f, 0f, Mathf.Abs(y - 0.72f) * 2.2f));
        texVignette = Gradient(128, 128, (x, y) =>
        {
            float dx = x - 0.5f, dy = y - 0.5f;
            float d = Mathf.Sqrt(dx * dx + dy * dy) / 0.707f;
            return Mathf.Clamp01((d - 0.45f) / 0.55f);
        });
    }

    static Texture2D Gradient(int w, int h, Func<float, float, float> alpha)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
        t.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float fx = w > 1 ? x / (float)(w - 1) : 0.5f;
                float fy = h > 1 ? y / (float)(h - 1) : 0.5f;
                t.SetPixel(x, y, new Color(1f, 1f, 1f, alpha(fx, fy)));
            }
        t.Apply();
        return t;
    }

    void BuildStyles()
    {
        if (sTitle != null) return;
        sTitle = new GUIStyle(GUI.skin.label) { fontSize = 96, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        sBig = new GUIStyle(sTitle) { fontSize = 64 };
        sMid = new GUIStyle(GUI.skin.label) { fontSize = 30, alignment = TextAnchor.MiddleCenter, wordWrap = true };
        sSmall = new GUIStyle(GUI.skin.label) { fontSize = 22, alignment = TextAnchor.MiddleCenter, wordWrap = true };
        sTiny = new GUIStyle(GUI.skin.label) { fontSize = 18, alignment = TextAnchor.MiddleLeft };
        sCenter = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        sLabelLeft = new GUIStyle(GUI.skin.label) { fontSize = 22, alignment = TextAnchor.MiddleLeft, wordWrap = true };
        sButton = new GUIStyle(GUI.skin.button) { fontSize = 26 };
        foreach (var s in new[] { sTitle, sBig, sMid, sSmall, sTiny, sCenter, sLabelLeft }) s.normal.textColor = Color.white;
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        hurtAlpha = Mathf.Max(0f, hurtAlpha - dt * 1.6f);
        dodgeAlpha = Mathf.Max(0f, dodgeAlpha - dt * 4f);
        for (int i = warnings.Count - 1; i >= 0; i--)
            if (Time.time > warnings[i].impact + 0.25f) warnings.RemoveAt(i);
    }

    // ------------------------------------------------------------------ drawing

    void OnGUI()
    {
        BuildStyles();
        scale = Screen.height / 1080f;
        W = Screen.width / scale;
        H = 1080f;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

        var gm = GameManager.I;
        if (!gm) return;
        if (DebugShots.HideHud) return;

        DrawOverlays();
        if (gm.state == GameState.Playing || gm.state == GameState.Paused || gm.state == GameState.Dead)
        {
            DrawWarnings();
            DrawCoreMarker();
            DrawCrosshair();
            DrawPlayerBars();
            DrawBoss();
            DrawMessages();
        }

        switch (gm.state)
        {
            case GameState.Title: DrawTitle(); break;
            case GameState.Paused: DrawPause(); break;
            case GameState.Dead: DrawDead(); break;
            case GameState.Victory: DrawVictory(); break;
        }
        GUI.color = Color.white;
    }

    void Rect(float x, float y, float w, float h, Color c)
    {
        GUI.color = c;
        GUI.DrawTexture(new Rect(x, y, w, h), white);
    }

    void Text(Rect r, string s, GUIStyle st, Color c, bool shadow = true)
    {
        if (shadow)
        {
            GUI.color = new Color(0f, 0f, 0f, c.a * 0.8f);
            GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), s, st);
        }
        GUI.color = c;
        GUI.Label(r, s, st);
    }

    void Diamond(Vector2 c, float size, Color col)
    {
        var m = GUI.matrix;
        GUIUtility.RotateAroundPivot(45f, c * scale);
        Rect(c.x - size / 2, c.y - size / 2, size, size, col);
        GUI.matrix = m;
    }

    void DrawOverlays()
    {
        float k = 1f - Mathf.Clamp01((Time.unscaledTime - flashStart) / flashDur);
        if (k > 0f) { var c = flashColor; c.a = flashAlpha * k; Rect(0, 0, W, H, c); }
        if (hurtAlpha > 0f)
        {
            GUI.color = new Color(0.75f, 0.02f, 0.02f, hurtAlpha * 0.85f);
            GUI.DrawTexture(new Rect(0, 0, W, H), texVignette);
        }
        var gm = GameManager.I;
        if (gm.playerCombat && gm.state == GameState.Playing)
        {
            float low = 1f - gm.playerCombat.health / gm.playerCombat.maxHealth;
            if (low > 0.6f)
            {
                GUI.color = new Color(0.5f, 0f, 0f, (low - 0.6f) * 1.2f * (0.75f + 0.25f * Mathf.Sin(Time.time * 6f)));
                GUI.DrawTexture(new Rect(0, 0, W, H), texVignette);
            }
        }
        if (dodgeAlpha > 0f)
        {
            GUI.color = new Color(0.6f, 0.85f, 1f, dodgeAlpha * 0.35f);
            GUI.DrawTexture(new Rect(0, 0, W, H), texVignette);
        }
    }

    void DrawWarnings()
    {
        var gm = GameManager.I;
        var cam = gm.playerCombat ? gm.playerCombat.cam : Camera.main;
        if (!cam) return;
        float intensity = gm.warningIntensity;
        bool anyPeril = false, anyNormal = false;
        float centerAlpha = 0f;

        foreach (var w in warnings)
        {
            float now = Time.time;
            float k = Mathf.Clamp01((now - w.start) / Mathf.Max(0.05f, w.impact - w.start));
            float a = 0.2f + 0.45f * k * k;
            float g = now - (w.impact - 0.3f);
            a += Mathf.Exp(-(g * g) / (2f * 0.05f * 0.05f)) * 0.7f; // glint pulse
            if (now > w.impact) a *= 1f - Mathf.Clamp01((now - w.impact) / 0.25f);
            a = Mathf.Clamp01(a * intensity);
            if (a <= 0.001f) continue;

            Vector3 v = w.src() - cam.transform.position;
            Vector3 local = cam.transform.InverseTransformDirection(v);
            float ang = Mathf.Atan2(local.x, local.z);
            float right = Mathf.Clamp01(Mathf.Sin(ang)), left = Mathf.Clamp01(-Mathf.Sin(ang));
            float front = Mathf.Clamp01(Mathf.Cos(ang)), back = Mathf.Clamp01(-Mathf.Cos(ang));
            float up = Mathf.Clamp01(local.y / Mathf.Max(1f, v.magnitude) * 1.5f);
            Color c = w.perilous ? new Color(1f, 0.1f, 0.06f, 1f) : new Color(1f, 0.93f, 0.78f, 1f);
            float edgeW = W * 0.16f, edgeH = H * 0.2f;

            GUI.color = new Color(c.r, c.g, c.b, a * Mathf.Clamp01(left + front * 0.35f));
            GUI.DrawTexture(new Rect(0, 0, edgeW, H), texL);
            GUI.color = new Color(c.r, c.g, c.b, a * Mathf.Clamp01(right + front * 0.35f));
            GUI.DrawTexture(new Rect(W - edgeW, 0, edgeW, H), texR);
            GUI.color = new Color(c.r, c.g, c.b, a * Mathf.Clamp01(front * 0.6f + up));
            GUI.DrawTexture(new Rect(0, 0, W, edgeH), texT);
            GUI.color = new Color(c.r, c.g, c.b, a * back);
            GUI.DrawTexture(new Rect(0, H - edgeH, W, edgeH), texB);

            if (w.perilous) anyPeril = true; else anyNormal = true;
            centerAlpha = Mathf.Max(centerAlpha, a);
        }

        // Center danger symbol: always for perilous attacks, optional for all attacks.
        if (anyPeril || (anyNormal && gm.centerSymbol))
        {
            Vector2 c = new Vector2(W / 2f, H / 2f - 130f);
            Color col = anyPeril ? new Color(0.9f, 0.08f, 0.05f, centerAlpha) : new Color(1f, 0.9f, 0.7f, centerAlpha);
            Diamond(c, 62f, new Color(0f, 0f, 0f, centerAlpha * 0.6f));
            Diamond(c, 54f, col);
            Text(new Rect(c.x - 40, c.y - 40, 80, 80), "!", sBig, new Color(1f, 1f, 1f, centerAlpha), false);
            if (anyPeril) Text(new Rect(c.x - 200, c.y + 34, 400, 30), "PÉRILLEUX : ESQUIVEZ", sCenter, new Color(1f, 0.3f, 0.25f, centerAlpha));
        }
    }

    void DrawCoreMarker()
    {
        var gm = GameManager.I;
        if (!gm.boss || !gm.boss.core || !gm.boss.core.gameObject.activeInHierarchy) return;
        var cam = gm.playerCombat.cam;
        Vector3 wp = gm.boss.core.transform.position;
        Vector3 sp = cam.WorldToScreenPoint(wp);
        float dist = Vector3.Distance(cam.transform.position, wp);
        if (sp.z <= 0f || dist > 45f) return;
        Vector2 p = new Vector2(sp.x / scale, (Screen.height - sp.y) / scale);
        bool targetable = gm.playerCombat.CoreTargetable;
        float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * 6.28f);
        float a = targetable ? 1f : (gm.boss.Staggered ? 0.85f : 0.4f);
        float size = targetable ? 26f : 16f;
        Diamond(p, size + 6f, new Color(0f, 0f, 0f, a * 0.5f));
        Color cc = gm.boss.CoreColor;
        Diamond(p, size * pulse, new Color(cc.r, cc.g, cc.b, a));
        if (targetable)
            Text(new Rect(W / 2f - 300, H / 2f + 40, 600, 36), gm.boss.CoreActionText, sCenter, Color.Lerp(gm.boss.CoreColor, Color.white, 0.25f));
    }

    void DrawCrosshair()
    {
        var gm = GameManager.I;
        Color c = gm.playerCombat.CoreTargetable ? new Color(1f, 0.6f, 0.2f, 0.95f) : new Color(1f, 1f, 1f, 0.75f);
        Rect(W / 2f - 3f, H / 2f - 3f, 6f, 6f, new Color(0f, 0f, 0f, 0.5f));
        Rect(W / 2f - 2f, H / 2f - 2f, 4f, 4f, c);
        if (gm.playerCombat.Blocking)
        {
            Rect(W / 2f - 22f, H / 2f + 14f, 44f, 3f, new Color(0.8f, 0.9f, 1f, 0.8f));
        }
        float since = Time.unscaledTime - parryTextT;
        if (since < 0.6f)
        {
            float a = 1f - since / 0.6f;
            Text(new Rect(W / 2f - 150, H / 2f - 80 - since * 30f, 300, 40), "PARADE", sCenter, new Color(1f, 0.95f, 0.8f, a));
        }
    }

    void DrawPlayerBars()
    {
        if (artVie) { DrawPlayerBarsOrne(); return; }
        var pc = GameManager.I.playerCombat;
        float x = 48f, y = H - 78f, w = 380f, h = 16f;
        Text(new Rect(x, y - 30, 200, 26), "VITALITÉ", sTiny, new Color(1f, 1f, 1f, 0.8f));
        Rect(x - 2, y - 2, w + 4, h + 4, new Color(0f, 0f, 0f, 0.6f));
        Rect(x, y, w, h, new Color(0.15f, 0.05f, 0.05f, 0.9f));
        Rect(x, y, w * Mathf.Clamp01(pc.DisplayHealth / pc.maxHealth), h, new Color(1f, 0.85f, 0.7f, 0.9f));
        Rect(x, y, w * Mathf.Clamp01(pc.health / pc.maxHealth), h, new Color(0.78f, 0.12f, 0.1f, 1f));
        for (int i = 0; i < pc.maxFlasks; i++)
        {
            bool full = i < pc.flasks;
            Rect(x + i * 30f, y + 28f, 22f, 22f, new Color(0f, 0f, 0f, 0.6f));
            Rect(x + i * 30f + 3f, y + 31f, 16f, 16f, full ? new Color(1f, 0.6f, 0.2f, 1f) : new Color(0.25f, 0.2f, 0.18f, 0.8f));
        }
        Text(new Rect(x + pc.maxFlasks * 30f + 6f, y + 26f, 200, 26), "[R] soin", sTiny, new Color(1f, 1f, 1f, 0.6f));
    }

    /// Barre de vie en haut à gauche, sertie dans la demi-fleur de lys en fer forgé.
    void DrawPlayerBarsOrne()
    {
        var pc = GameManager.I.playerCombat;
        float k = VieScale, ox = 0f, oy = 8f;
        var f = new Rect(ox + VieFill.x * k, oy + VieFill.y * k, VieFill.width * k, VieFill.height * k);
        float hp = Mathf.Clamp01(pc.health / pc.maxHealth), lag = Mathf.Clamp01(pc.DisplayHealth / pc.maxHealth);
        Rect(f.x, f.y, f.width, f.height, new Color(0.05f, 0.015f, 0.015f, 0.85f));
        Rect(f.x, f.y, f.width * lag, f.height, new Color(0.95f, 0.78f, 0.55f, 0.85f));
        float low = 1f - hp;
        var red = Color.Lerp(new Color(0.62f, 0.07f, 0.06f), new Color(0.85f, 0.1f, 0.06f), low > 0.6f ? 0.5f + 0.5f * Mathf.Sin(Time.time * 6f) : 0f);
        Rect(f.x, f.y, f.width * hp, f.height, red);
        GUI.color = new Color(1f, 0.75f, 0.6f, 0.6f);
        GUI.DrawTexture(new Rect(f.x, f.y, f.width * hp, f.height), texBarShade);
        GUI.color = Color.white;
        GUI.DrawTexture(new Rect(ox, oy, artVie.width * k, artVie.height * k), artVie);

        // fioles d'énergie : fluide bleu serti de fer, éteintes quand vides
        float fs = (artFiole ? artFiole.width : 56f) * FioleScale;
        for (int i = 0; i < pc.maxFlasks; i++)
        {
            bool full = i < pc.flasks;
            var c = new Vector2(ox + VieFlasks.x * k + i * fs * 1.05f, oy + VieFlasks.y * k);
            float glow = full ? 0.85f + 0.15f * Mathf.Sin(Time.time * 2.5f + i) : 0f;
            GUI.color = full ? new Color(0.2f, 0.55f, 1f, glow) : new Color(0.08f, 0.09f, 0.12f, 0.9f);
            GUI.DrawTexture(new Rect(c.x + 6f * FioleScale, c.y + 9f * FioleScale, 44f * FioleScale, 44f * FioleScale), texDisc);
            if (full)
            {
                GUI.color = new Color(0.35f, 0.7f, 1f, 0.35f * glow);
                GUI.DrawTexture(new Rect(c.x - 6f, c.y - 3f, fs + 12f, fs + 12f), texDisc);
            }
            GUI.color = Color.white;
            if (artFiole) GUI.DrawTexture(new Rect(c.x, c.y, fs, fs), artFiole);
        }
        Text(new Rect(ox + VieFlasks.x * k + pc.maxFlasks * fs * 1.05f + 4f, oy + VieFlasks.y * k + fs * 0.25f, 200, 26), "[R] soin", sTiny, new Color(1f, 0.9f, 0.8f, 0.55f));
    }

    void DrawBoss()
    {
        if (artBoss) { DrawBossOrne(); return; }
        var gm = GameManager.I;
        var b = gm.boss;
        if (!bossVisible || !b) return;
        float a = Mathf.Clamp01((Time.unscaledTime - bossShownAt) / 0.8f);
        float w = 560f, h = 10f, cx = W / 2f, y = 64f;

        Text(new Rect(cx - 300, 14, 600, 40), b.bossName, sCenter, new Color(1f, 0.92f, 0.85f, a));
        // Cores remaining (3 phases).
        for (int i = 0; i < 3; i++)
        {
            bool alive = i >= b.phase - 1;
            Vector2 p = new Vector2(cx + 200f + i * 26f, 34f);
            Diamond(p, 16f, new Color(0f, 0f, 0f, a * 0.6f));
            Color cc = b.CoreColor;
            Diamond(p, 12f, alive ? new Color(cc.r, cc.g, cc.b, a) : new Color(0.3f, 0.25f, 0.22f, a * 0.8f));
        }

        // Posture bar fills from the center outward, like a stress gauge.
        Rect(cx - w / 2 - 2, y - 2, w + 4, h + 4, new Color(0f, 0f, 0f, 0.6f * a));
        Rect(cx - w / 2, y, w, h, new Color(0.12f, 0.1f, 0.1f, 0.8f * a));
        float r = b.PostureRatio;
        Color pc = r < 0.5f ? Color.Lerp(new Color(1f, 0.85f, 0.4f), new Color(1f, 0.55f, 0.15f), r * 2f)
                            : Color.Lerp(new Color(1f, 0.55f, 0.15f), new Color(1f, 0.15f, 0.08f), (r - 0.5f) * 2f);
        if (b.Staggered) pc = Color.Lerp(new Color(1f, 0.85f, 0.3f), Color.white, 0.5f + 0.5f * Mathf.Sin(Time.time * 18f));
        pc.a = a;
        float fw = w * r;
        Rect(cx - fw / 2, y, fw, h, pc);
        Rect(cx - 1, y - 4, 2, h + 8, new Color(1f, 1f, 1f, 0.5f * a));
        Text(new Rect(cx - 100, y + 12, 200, 24), "POSTURE", sTiny.Center(), new Color(1f, 1f, 1f, 0.5f * a));

        float since = Time.unscaledTime - breakTextT;
        if (since < 1.6f)
        {
            float k = since < 0.15f ? since / 0.15f : 1f - Mathf.Clamp01((since - 1.1f) / 0.5f);
            Text(new Rect(cx - 500, H / 2f - 260, 1000, 120), "POSTURE BRISÉE", sBig, new Color(1f, 0.75f, 0.3f, k));
        }
        if (b.Staggered)
            Text(new Rect(cx - 400, H / 2f + 80, 800, 34), "Le cœur est exposé : frappez-le !", sSmall, new Color(1f, 0.75f, 0.35f, 0.7f + 0.3f * Mathf.Sin(Time.time * 8f)));
    }

    /// Barre de posture du boss sous un fronton forgé (fleur de lys et rinceaux).
    void DrawBossOrne()
    {
        var b = GameManager.I.boss;
        if (!bossVisible || !b) return;
        float a = Mathf.Clamp01((Time.unscaledTime - bossShownAt) / 0.8f);
        float k = BossScale, w = artBoss.width * k, ox = W / 2f - w / 2f, oy = 4f;
        var f = new Rect(ox + BossFill.x * k, oy + BossFill.y * k, BossFill.width * k, BossFill.height * k);
        float cx = W / 2f;

        Rect(f.x, f.y, f.width, f.height, new Color(0.04f, 0.035f, 0.03f, 0.8f * a));
        float r = b.PostureRatio;
        Color pc = r < 0.5f ? Color.Lerp(new Color(1f, 0.85f, 0.4f), new Color(1f, 0.55f, 0.15f), r * 2f)
                            : Color.Lerp(new Color(1f, 0.55f, 0.15f), new Color(1f, 0.15f, 0.08f), (r - 0.5f) * 2f);
        if (b.Staggered) pc = Color.Lerp(new Color(1f, 0.85f, 0.3f), Color.white, 0.5f + 0.5f * Mathf.Sin(Time.time * 18f));
        pc.a = a;
        float fw = f.width * r;
        Rect(cx - fw / 2f, f.y, fw, f.height, pc);
        GUI.color = new Color(1f, 1f, 1f, 0.5f * a);
        GUI.DrawTexture(new Rect(cx - fw / 2f, f.y, fw, f.height), texBarShade);
        GUI.color = new Color(1f, 1f, 1f, a);
        GUI.DrawTexture(new Rect(ox, oy, w, artBoss.height * k), artBoss);

        float ny = f.yMax + 10f;
        Text(new Rect(cx - 300, ny, 600, 34), b.bossName.ToUpperInvariant(), sCenter, new Color(0.95f, 0.85f, 0.7f, a));
        for (int i = 0; i < 3; i++)
        {
            bool alive = i >= b.phase - 1;
            Vector2 p = new Vector2(cx - 26f + i * 26f, ny + 44f);
            Diamond(p, 14f, new Color(0f, 0f, 0f, a * 0.6f));
            Diamond(p, 10f, alive ? new Color(1f, 0.55f, 0.15f, a) : new Color(0.3f, 0.25f, 0.22f, a * 0.8f));
        }

        float since = Time.unscaledTime - breakTextT;
        if (since < 1.6f)
        {
            float kk = since < 0.15f ? since / 0.15f : 1f - Mathf.Clamp01((since - 1.1f) / 0.5f);
            Text(new Rect(cx - 500, H / 2f - 260, 1000, 120), "POSTURE BRISÉE", sBig, new Color(1f, 0.75f, 0.3f, kk));
        }
        if (b.Staggered)
            Text(new Rect(cx - 400, H / 2f + 80, 800, 34), "Le cœur est exposé : frappez-le !", sSmall, new Color(1f, 0.75f, 0.35f, 0.7f + 0.3f * Mathf.Sin(Time.time * 8f)));
    }

    void DrawMessages()
    {
        float t = Time.unscaledTime - msgT;
        if (t > 5.5f || string.IsNullOrEmpty(msgTitle)) return;
        float a = Mathf.Clamp01(t / 0.4f) * (1f - Mathf.Clamp01((t - 4.5f) / 1f));
        Text(new Rect(W / 2f - 600, 150, 1200, 110), msgTitle, sBig, new Color(1f, 0.92f, 0.85f, a));
        Text(new Rect(W / 2f - 520, 250, 1040, 70), msgHint, sSmall, new Color(1f, 0.75f, 0.45f, a));
    }

    // ------------------------------------------------------------------ screens

    void Dim(float a) { Rect(0, 0, W, H, new Color(0.02f, 0.03f, 0.05f, a)); }

    void DrawTitle()
    {
        Dim(0.78f);
        Text(new Rect(0, 120, W, 140), "PURIFICATEUR", sTitle, new Color(1f, 0.9f, 0.8f));
        Text(new Rect(0, 240, W, 50), GameManager.I.boss ? GameManager.I.boss.TitleLine : "Prototype", sMid, new Color(1f, 0.6f, 0.25f));

        string[,] rows =
        {
            { "ZQSD / WASD", "Se déplacer" },
            { "Espace", "Sauter, double saut, wall climb (face à un mur)" },
            { "Saut le long d'un mur", "Wallrun (maintenir avancer)" },
            { "Maj", "Dash / esquive (invulnérable un court instant)" },
            { "Ctrl ou C", "S'accroupir, glisser en courant" },
            { "Clic gauche", "Attaquer (combo de 3)" },
            { "Clic droit", "Bloquer. Juste avant l'impact : PARADE" },
            { "Clic près du cœur", "Briser le cœur (phase suivante)" },
            { "R", "Soin (3 fioles)" },
            { "Échap", "Pause et réglages" },
        };
        float y = 330f, x = W / 2f - 420f;
        for (int i = 0; i < rows.GetLength(0); i++)
        {
            Text(new Rect(x, y + i * 38f, 300, 34), rows[i, 0], sLabelLeft, new Color(1f, 0.75f, 0.45f));
            Text(new Rect(x + 310, y + i * 38f, 600, 34), rows[i, 1], sLabelLeft, Color.white);
        }
        Text(new Rect(0, 740, W, 70), "Signal blanc : parez ou bloquez.   Signal rouge : esquivez, sautez ou fuyez.\nLe cœur du boss change de place à chaque phase.", sSmall, new Color(0.85f, 0.88f, 0.95f));
        float a = 0.6f + 0.4f * Mathf.Sin(Time.unscaledTime * 3f);
        Text(new Rect(0, 860, W, 50), "Cliquez pour commencer", sMid, new Color(1f, 1f, 1f, a));
    }

    void DrawPause()
    {
        var gm = GameManager.I;
        Dim(0.75f);
        Text(new Rect(0, 90, W, 100), "PAUSE", sBig, Color.white);
        float x = W / 2f - 300f, y = 230f, w = 600f;

        GUI.color = Color.white;
        if (GUI.Button(new Rect(x, y, w, 56), "Reprendre", sButton)) gm.SetState(GameState.Playing);
        if (GUI.Button(new Rect(x, y + 70, w, 56), "Recommencer le combat", sButton)) gm.Restart();
        y += 170f;

        Text(new Rect(x, y, w, 30), "Sensibilité de la souris : " + gm.sensitivity.ToString("0.0"), sLabelLeft, Color.white);
        GUI.color = Color.white;
        gm.sensitivity = GUI.HorizontalSlider(new Rect(x, y + 36, w, 24), gm.sensitivity, 0.3f, 6f);
        y += 74f;
        Text(new Rect(x, y, w, 30), "Intensité des alertes en bord d'écran : " + Mathf.RoundToInt(gm.warningIntensity * 100f) + " %", sLabelLeft, Color.white);
        GUI.color = Color.white;
        gm.warningIntensity = GUI.HorizontalSlider(new Rect(x, y + 36, w, 24), gm.warningIntensity, 0f, 2f);
        y += 74f;
        Text(new Rect(x, y, w, 30), "Champ de vision : " + Mathf.RoundToInt(gm.fov), sLabelLeft, Color.white);
        GUI.color = Color.white;
        gm.fov = GUI.HorizontalSlider(new Rect(x, y + 36, w, 24), gm.fov, 70f, 110f);
        y += 80f;
        GUI.color = Color.white;
        gm.centerSymbol = GUI.Toggle(new Rect(x, y, w, 36), gm.centerSymbol, "  Symbole d'alerte au centre pour toutes les attaques", sToggle());
        gm.invertY = GUI.Toggle(new Rect(x, y + 44, w, 36), gm.invertY, "  Inverser l'axe vertical", sToggle());
        y += 110f;
        GUI.color = Color.white;
        if (GUI.Button(new Rect(x, y, w, 56), "Quitter le jeu", sButton)) Application.Quit();
        Text(new Rect(0, H - 60, W, 30), "Échap pour reprendre", sSmall, new Color(1f, 1f, 1f, 0.6f));
    }

    GUIStyle toggleStyle;
    GUIStyle sToggle()
    {
        if (toggleStyle == null)
        {
            toggleStyle = new GUIStyle(GUI.skin.toggle) { fontSize = 22 };
            toggleStyle.normal.textColor = Color.white;
            toggleStyle.onNormal.textColor = new Color(1f, 0.75f, 0.45f);
        }
        return toggleStyle;
    }

    void DrawDead()
    {
        var gm = GameManager.I;
        float t = Mathf.Clamp01((Time.unscaledTime - deadShownAt()) / 1.2f);
        Rect(0, 0, W, H, new Color(0.15f, 0f, 0f, 0.55f * t));
        Text(new Rect(0, 330, W, 140), "MORT", sTitle, new Color(0.85f, 0.1f, 0.08f, t));
        Text(new Rect(0, 470, W, 50), gm.boss ? gm.boss.DeathLine : "", sMid, new Color(1f, 0.85f, 0.8f, t));
        Text(new Rect(0, 540, W, 40), "Morts : " + GameManager.deaths, sSmall, new Color(1f, 1f, 1f, 0.7f * t));
        if (t >= 1f) Text(new Rect(0, 640, W, 50), "Cliquez pour réessayer", sMid, new Color(1f, 1f, 1f, 0.6f + 0.4f * Mathf.Sin(Time.unscaledTime * 3f)));
    }

    float deadAt = -1f;
    float deadShownAt()
    {
        if (deadAt < 0f) deadAt = Time.unscaledTime;
        return deadAt;
    }

    void DrawVictory()
    {
        var gm = GameManager.I;
        Dim(0.65f);
        Text(new Rect(0, 220, W, 140), gm.boss ? gm.boss.VictoryTitle : "VICTOIRE", sTitle, new Color(1f, 0.75f, 0.35f));
        int m = Mathf.FloorToInt(gm.runTime / 60f), s = Mathf.FloorToInt(gm.runTime % 60f);
        string stats = "Temps : " + m + " min " + s.ToString("00") + " s\n"
                     + "Parades : " + gm.parries + "     Blocages : " + gm.blocks + "\n"
                     + "Coups encaissés : " + gm.hitsTaken + "     Morts : " + GameManager.deaths;
        Text(new Rect(0, 400, W, 160), stats, sMid, Color.white);
        Text(new Rect(0, 640, W, 50), "Cliquez pour rejouer", sMid, new Color(1f, 1f, 1f, 0.6f + 0.4f * Mathf.Sin(Time.unscaledTime * 3f)));
    }
}

static class GUIStyleExt
{
    public static GUIStyle Center(this GUIStyle s)
    {
        return new GUIStyle(s) { alignment = TextAnchor.MiddleCenter };
    }
}
