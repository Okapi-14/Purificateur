using UnityEngine;
using UnityEngine.SceneManagement;

public enum GameState { Title, Playing, Paused, Dead, Victory }

/// <summary>
/// Game flow (title, pause, death, victory), time effects (hitstop, slow motion),
/// player settings and shared references.
/// </summary>
[DefaultExecutionOrder(-100)]
public class GameManager : MonoBehaviour
{
    public static GameManager I;

    [Header("References")]
    public PlayerMotor player;
    public PlayerCombat playerCombat;
    public BossBase boss;
    public HUD hud;
    public FXManager fx;
    public Transform playerSpawn;

    [Header("State")]
    public GameState state = GameState.Title;
    public float runTime;
    public int parries, blocks, hitsTaken;

    // Survives scene reloads.
    public static bool titleSeen;
    public static int deaths;

    [Header("Settings (saved)")]
    public float sensitivity = 2f;
    public float warningIntensity = 1f;
    public float fov = 90f;
    public float volume = 1f;
    public bool invertY;

    float hitstopUntil, slowUntil, slowScale = 1f;
    float stateTime;

    public bool Playing => state == GameState.Playing;

    void Awake()
    {
        I = this;
        Time.timeScale = 1f;
        QualitySettings.shadowDistance = 110f;
        QualitySettings.vSyncCount = 1;
        LoadSettings();
        SoundBank.Init();
        if (titleSeen) state = GameState.Playing;

        if (System.Environment.CommandLine.Contains("-shots"))
        {
            if (boss is Boss) gameObject.AddComponent<DebugShots>();
            else gameObject.AddComponent<KnightShots>();
        }
        if (System.Environment.CommandLine.Contains("-menushots")) gameObject.AddComponent<MenuShots>();
    }

    void Update()
    {
        PInput.Poll();
        stateTime += Time.unscaledDeltaTime;

        switch (state)
        {
            case GameState.Title:
                if (Input.GetKeyDown(KeyCode.Escape)) hud.Menu.Back();
                break;
            case GameState.Playing:
                runTime += Time.deltaTime;
                if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P)) SetState(GameState.Paused);
                break;
            case GameState.Paused:
                if (Input.GetKeyDown(KeyCode.Escape) && !hud.Menu.Back()) SetState(GameState.Playing);
                break;
            case GameState.Dead:
            case GameState.Victory:
                if (stateTime > 1.5f && (Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space)))
                    Restart();
                break;
        }

        if (player && player.transform.position.y < -30f) RespawnPlayer();

        UpdateTimeScale();
        UpdateCursor();
    }

    public void SetState(GameState s)
    {
        state = s;
        stateTime = 0f;
        if (s != GameState.Paused) SaveSettings();
    }

    /// <summary>« Commencer » dans le menu d'accueil.</summary>
    public void StartGame()
    {
        titleSeen = true;
        SetState(GameState.Playing);
    }

    public void Quit()
    {
        SaveSettings();
        Application.Quit();
    }

    public void SetVolume(float v)
    {
        volume = v;
        AudioListener.volume = v * v; // l'oreille entend le volume de façon logarithmique
    }

    public void OnPlayerDeath()
    {
        deaths++;
        SlowMo(0.3f, 1.2f);
        SetState(GameState.Dead);
    }

    public void OnBossDefeated()
    {
        SetState(GameState.Victory);
    }

    public void Restart()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    void RespawnPlayer()
    {
        if (!playerSpawn) return;
        player.Teleport(playerSpawn.position, playerSpawn.eulerAngles.y);
    }

    // ---------------------------------------------------------------- time effects

    /// <summary>Freeze the game for a very short real-time duration (impact feel).</summary>
    public void Hitstop(float duration)
    {
        hitstopUntil = Mathf.Max(hitstopUntil, Time.unscaledTime + duration);
    }

    /// <summary>Slow motion for a real-time duration.</summary>
    public void SlowMo(float scale, float duration)
    {
        if (Time.unscaledTime < slowUntil) slowScale = Mathf.Min(slowScale, scale);
        else slowScale = scale;
        slowUntil = Mathf.Max(slowUntil, Time.unscaledTime + duration);
    }

    void UpdateTimeScale()
    {
        float ts = 1f;
        if (state == GameState.Paused || state == GameState.Title) ts = 0f;
        else if (Time.unscaledTime < hitstopUntil) ts = 0.02f;
        else if (Time.unscaledTime < slowUntil) ts = slowScale;
        Time.timeScale = ts;
        Time.fixedDeltaTime = 0.02f * Mathf.Max(ts, 0.05f);
    }

    void UpdateCursor()
    {
        bool locked = state == GameState.Playing;
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    // ---------------------------------------------------------------- settings

    void LoadSettings()
    {
        sensitivity = PlayerPrefs.GetFloat("sens", 2f);
        warningIntensity = PlayerPrefs.GetFloat("warn", 1f);
        fov = PlayerPrefs.GetFloat("fov", 90f);
        SetVolume(PlayerPrefs.GetFloat("volume", 1f));
        invertY = PlayerPrefs.GetInt("invy", 0) == 1;
    }

    public void SaveSettings()
    {
        PlayerPrefs.SetFloat("sens", sensitivity);
        PlayerPrefs.SetFloat("warn", warningIntensity);
        PlayerPrefs.SetFloat("fov", fov);
        PlayerPrefs.SetFloat("volume", volume);
        PlayerPrefs.SetInt("invy", invertY ? 1 : 0);
        PlayerPrefs.Save();
    }
}
