using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Menu du jeu (accueil et pause) : continuer, options, touches, quitter. Dessiné par le HUD sur son canevas
/// virtuel de 1080 de haut. Souris ou clavier (flèches, Entrée, Échap).
/// </summary>
public class GameMenu
{
    public enum Page { Main, Options, Keys }

    class Item
    {
        public string label;
        public Action click;                    // bouton, ou bascule si value est renseigné
        public Func<string> value;
        public Func<float> get; public Action<float> set; public float min, max, step; // curseur
        public Action released;
        public bool gap;                        // espace au-dessus de la ligne
        public bool IsSlider => get != null;
        public bool IsRow => get != null || value != null;
    }

    static readonly Color Ivory = new Color(0.90f, 0.85f, 0.76f);
    static readonly Color Gold = new Color(1f, 0.76f, 0.38f);
    static readonly Color Iron = new Color(0.42f, 0.35f, 0.27f);

    readonly HUD hud;
    readonly List<Item> items = new List<Item>();
    readonly List<Rect> rects = new List<Rect>();
    Page page;
    bool pauseMenu, built;
    int selected, pressed = -1, dragging = -1, capturing = -1, captureFrame;
    float ignoreMouseUntil, noticeT = -10f;
    string notice;
    Vector2 lastMouse;

    public GameMenu(HUD hud) { this.hud = hud; }

    static GameManager GM => GameManager.I;

    // ------------------------------------------------------------------ navigation

    /// <summary>Ouvre une page (aussi utilisé par le bot de captures).</summary>
    public void Show(Page p)
    {
        if (built && page != Page.Main) GM.SaveSettings();
        page = p;
        pauseMenu = GM.state == GameState.Paused;
        built = true;
        selected = 0;
        pressed = dragging = capturing = -1;
        Build();
    }

    /// <summary>À appeler quand le menu n'est plus affiché : la prochaine ouverture repart de la première page.</summary>
    public void Close()
    {
        built = false;
        page = Page.Main;
        pressed = dragging = capturing = -1;
    }

    /// <summary>Échap : annule la saisie d'une touche ou revient à la première page. Faux s'il n'y a plus rien à fermer.</summary>
    public bool Back()
    {
        if (capturing >= 0) { capturing = -1; return true; }
        if (!built || page == Page.Main) return false;
        Show(Page.Main);
        return true;
    }

    void Build()
    {
        items.Clear();
        switch (page)
        {
            case Page.Main:
                if (pauseMenu)
                {
                    Button("Continuer la partie", () => GM.SetState(GameState.Playing));
                    Button("Recommencer le combat", () => GM.Restart());
                }
                else Button("Commencer", () => GM.StartGame());
                Button("Options", () => Show(Page.Options));
                Button("Touches", () => Show(Page.Keys));
                Button("Quitter", () => GM.Quit());
                break;

            case Page.Options:
                Slider("Volume du son", () => GM.volume, v => GM.SetVolume(v), 0f, 1f, 0.05f, Percent(() => GM.volume))
                    .released = () => SoundBank.Play2D("parry", 0.6f);
                Slider("Sensibilité de la souris", () => GM.sensitivity, v => GM.sensitivity = v, 0.3f, 6f, 0.1f, () => GM.sensitivity.ToString("0.0"));
                Slider("Champ de vision", () => GM.fov, v => GM.fov = v, 70f, 110f, 1f, () => Mathf.RoundToInt(GM.fov) + "°");
                Slider("Lueurs au bord de l'écran", () => GM.warningIntensity, v => GM.warningIntensity = v, 0f, 2f, 0.05f, Percent(() => GM.warningIntensity));
                Toggle("Inverser l'axe vertical", () => GM.invertY, v => GM.invertY = v);
                Toggle("Plein écran", () => Screen.fullScreen, v => Screen.fullScreen = v);
                Button("Retour", () => Show(Page.Main)).gap = true;
                break;

            case Page.Keys:
                for (int i = 0; i < KeyBinds.Count; i++)
                {
                    int index = i;
                    var a = (GameAction)i;
                    items.Add(new Item
                    {
                        label = KeyBinds.Label(a),
                        value = () => capturing == index ? "Appuyez sur une touche" : KeyBinds.Name(a),
                        click = () => { capturing = index; captureFrame = Time.frameCount; },
                    });
                }
                Button("Rétablir les touches d'origine", () => { KeyBinds.ResetAll(); Notice("Touches d'origine rétablies."); }).gap = true;
                Button("Retour", () => Show(Page.Main));
                break;
        }
    }

    Item Button(string label, Action click)
    {
        var it = new Item { label = label, click = click };
        items.Add(it);
        return it;
    }

    Item Slider(string label, Func<float> get, Action<float> set, float min, float max, float step, Func<string> value)
    {
        var it = new Item { label = label, get = get, set = set, min = min, max = max, step = step, value = value };
        items.Add(it);
        return it;
    }

    void Toggle(string label, Func<bool> get, Action<bool> set)
    {
        items.Add(new Item { label = label, value = () => get() ? "Oui" : "Non", click = () => set(!get()) });
    }

    static Func<string> Percent(Func<float> f) => () => Mathf.RoundToInt(f() * 100f) + " %";

    void Notice(string s) { notice = s; noticeT = Time.unscaledTime; }

    // ------------------------------------------------------------------ keyboard

    /// <summary>Clavier et saisie d'une nouvelle touche, une fois par image.</summary>
    public void Tick()
    {
        if (!built || pauseMenu != (GM.state == GameState.Paused)) Show(Page.Main);

        if (capturing >= 0)
        {
            if (Time.frameCount == captureFrame) return;
            var key = KeyBinds.Pressed();
            if (key == KeyCode.None || key == KeyCode.Escape) return; // Échap passe par Back()
            string refusal = KeyBinds.Rebind((GameAction)capturing, key, Input.inputString);
            if (refusal != null) Notice(refusal);
            capturing = -1;
            ignoreMouseUntil = Time.unscaledTime + 0.15f; // le clic saisi ne doit pas activer une ligne
            return;
        }

        if (Input.GetKeyDown(KeyCode.DownArrow)) selected = (selected + 1) % items.Count;
        if (Input.GetKeyDown(KeyCode.UpArrow)) selected = (selected + items.Count - 1) % items.Count;
        var it = items[selected];
        if (it.IsSlider)
        {
            float dir = (Input.GetKeyDown(KeyCode.RightArrow) ? 1f : 0f) - (Input.GetKeyDown(KeyCode.LeftArrow) ? 1f : 0f);
            if (dir != 0f)
            {
                it.set(Mathf.Clamp(it.get() + dir * it.step, it.min, it.max));
                it.released?.Invoke();
            }
        }
        else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) it.click();
    }

    // ------------------------------------------------------------------ drawing

    public void Draw(float W, float H)
    {
        if (!built) return; // le premier Tick construit la page

        hud.Shade(pauseMenu ? 0.62f : 0.5f);
        float cx = W / 2f;
        string title = page == Page.Options ? "Options" : page == Page.Keys ? "Touches" : pauseMenu ? "Pause" : "Purificateur";
        bool cover = page == Page.Main && !pauseMenu;
        float top = cover ? 170f : page == Page.Main ? 130f : 40f;
        hud.Ornament(cx, top, cover ? 1f : 0.7f);
        float titleY = top + (cover ? 120f : 84f);
        hud.Text(new Rect(0, titleY, W, cover ? 190 : 120), title, cover ? hud.sTitle : hud.sBig, Ivory);

        float rowH = page == Page.Main ? 76f : page == Page.Options ? 78f : 56f;
        float y = titleY + (cover ? 250f : page == Page.Main ? 170f : 150f);
        Layout(cx, y, rowH);
        HandleMouse();

        // HandleMouse a pu changer de page : on redessine tout à l'événement suivant
        for (int i = 0; i < items.Count && i < rects.Count; i++) DrawItem(items[i], rects[i], i == selected, i == capturing);

        float since = Time.unscaledTime - noticeT;
        if (since < 3f) hud.Text(new Rect(0, H - 74f, W, 40), notice, hud.sSmall, new Color(Gold.r, Gold.g, Gold.b, Mathf.Clamp01(3f - since)));
    }

    void Layout(float cx, float y, float rowH)
    {
        rects.Clear();
        foreach (var it in items)
        {
            if (it.gap) y += rowH * 0.35f;
            float w = it.IsRow ? 980f : 560f;
            rects.Add(new Rect(cx - w / 2f, y, w, rowH));
            y += rowH;
        }
    }

    void DrawItem(Item it, Rect r, bool sel, bool capture)
    {
        Color c = sel ? Gold : Ivory;
        if (!it.IsRow)
        {
            hud.Text(r, it.label, page == Page.Main ? hud.sMenu : hud.sMenuSmall, c);
            if (sel)
            {
                float half = (page == Page.Main ? hud.sMenu : hud.sMenuSmall).CalcSize(new GUIContent(it.label)).x / 2f + 34f;
                hud.Diamond(new Vector2(r.center.x - half, r.center.y + 2f), 11f, Gold);
                hud.Diamond(new Vector2(r.center.x + half, r.center.y + 2f), 11f, Gold);
            }
            return;
        }

        if (sel) hud.Rect(r.x - 20f, r.y + 3f, r.width + 40f, r.height - 6f, new Color(1f, 0.76f, 0.38f, 0.07f));
        hud.Text(new Rect(r.x, r.y, 500, r.height), it.label, hud.sLabelLeft, c);
        if (it.IsSlider)
        {
            var t = Track(r);
            float k = Mathf.InverseLerp(it.min, it.max, it.get());
            hud.Rect(t.x, t.center.y - 2f, t.width, 4f, Iron);
            hud.Rect(t.x, t.center.y - 2f, t.width * k, 4f, c);
            hud.Diamond(new Vector2(t.x + t.width * k, t.center.y), 20f, new Color(0f, 0f, 0f, 0.7f));
            hud.Diamond(new Vector2(t.x + t.width * k, t.center.y), 14f, c);
        }
        Color vc = capture ? new Color(Gold.r, Gold.g, Gold.b, 0.6f + 0.4f * Mathf.Sin(Time.unscaledTime * 5f)) : c;
        hud.Text(new Rect(r.xMax - 420f, r.y, 420, r.height), it.value(), hud.sLabelRight, vc);
    }

    static Rect Track(Rect row) => new Rect(row.x + 480f, row.y, 360f, row.height);

    void HandleMouse()
    {
        var e = Event.current;
        if (dragging >= 0 && (e.rawType == EventType.MouseUp || (e.type == EventType.Repaint && !Input.GetMouseButton(0))))
        {
            items[dragging].released?.Invoke();
            dragging = -1;
        }
        if (capturing >= 0 || Time.unscaledTime < ignoreMouseUntil) { pressed = -1; return; }

        Vector2 m = e.mousePosition;
        int over = rects.FindIndex(r => r.Contains(m));
        // la souris immobile ne reprend pas la sélection au clavier
        if (dragging < 0 && over >= 0 && (m - lastMouse).sqrMagnitude > 1f) selected = over;
        lastMouse = m;

        if (e.type == EventType.MouseDown && e.button == 0 && over >= 0)
        {
            selected = over;
            if (items[over].IsSlider) { if (m.x > Track(rects[over]).x - 20f) { dragging = over; Drag(m.x); } }
            else pressed = over;
            e.Use();
        }
        else if (e.type == EventType.MouseDrag && dragging >= 0) { Drag(m.x); e.Use(); }
        else if (e.type == EventType.MouseUp && e.button == 0)
        {
            int p = pressed;
            pressed = -1;
            if (p >= 0 && p == over) { e.Use(); items[p].click(); }
        }
    }

    void Drag(float x)
    {
        var it = items[dragging];
        var t = Track(rects[dragging]);
        float v = Mathf.Lerp(it.min, it.max, Mathf.Clamp01((x - t.x) / t.width));
        it.set(Mathf.Clamp(Mathf.Round(v / it.step) * it.step, it.min, it.max));
    }
}
