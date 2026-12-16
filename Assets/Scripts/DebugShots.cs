using System.Collections;
using System.IO;
using UnityEngine;

/// <summary>
/// Automatic test run, started with the "-shots &lt;folder&gt;" command-line argument.
/// A bot drives the player to check movement (wallrun, wall climb, slide, dash, double jump),
/// parries a boss attack, executes the weak point through all phases,
/// and screenshots the arena and every boss attack. Results go to log.txt in the folder.
/// </summary>
public class DebugShots : MonoBehaviour
{
    public static bool HideHud;

    string dir;
    StreamWriter log;
    GameManager gm;
    Camera debugCam;

    Vector2 botMove, botLook;
    bool pJump, pDash, pCrouchDown, pAttack, pBlock, crouchHeld, blockHeld;

    IEnumerator Start()
    {
        string[] args = System.Environment.GetCommandLineArgs();
        dir = Path.Combine(Application.persistentDataPath, "shots");
        for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-shots") dir = args[i + 1];
        Directory.CreateDirectory(dir);
        log = new StreamWriter(Path.Combine(dir, "log.txt")) { AutoFlush = true };
        Application.logMessageReceived += (msg, stack, type) =>
        {
            if (type == LogType.Exception || type == LogType.Error) log.WriteLine("[" + type + "] " + msg + "\n" + stack);
        };

        gm = GameManager.I;
        PInput.botFill = FillInput;
        yield return null;
        gm.SetState(GameState.Playing);
        gm.boss.aiEnabled = false;
        yield return W(0.8f);
        yield return Shot("01_spawn_player_view");

        yield return MovementTests();

        // ---------------------------------------------------------- overview shots
        debugCam = new GameObject("DebugCam").AddComponent<Camera>();
        debugCam.depth = 10;
        debugCam.fieldOfView = 60f;
        debugCam.farClipPlane = 400f;
        debugCam.clearFlags = CameraClearFlags.SolidColor;
        debugCam.backgroundColor = RenderSettings.fogColor;
        HideHud = true;

        Place(new Vector3(0f, 75f, -85f), new Vector3(0f, 0f, 0f));
        yield return Shot("02_arena_overview");
        Place(new Vector3(-55f, 40f, -40f), new Vector3(-5f, 5f, 5f));
        yield return Shot("03_arena_west");
        Place(new Vector3(50f, 30f, -30f), new Vector3(15f, 5f, 5f));
        yield return Shot("04_arena_east");

        // ---------------------------------------------------------- boss attacks
        var boss = (Boss)gm.boss;
        gm.player.Teleport(new Vector3(0f, 0f, -38f), 0f);
        Boss.Atk[] atks = { Boss.Atk.Sweep, Boss.Atk.Slam, Boss.Atk.Combo, Boss.Atk.Backhand, Boss.Atk.Stomp, Boss.Atk.HighSwipe };
        float[] impacts = { 1.0f, 1.3f, 0.85f, 0.74f, 1.0f, 0.95f };
        for (int i = 0; i < atks.Length; i++)
        {
            Vector3 c = boss.transform.position;
            boss.StartAttack(atks[i]);
            Place(c + boss.transform.TransformDirection(new Vector3(16f, 4f, 9f)), c + Vector3.up * 5f);
            yield return W(impacts[i] - 0.3f);
            yield return Shot("10_" + atks[i] + "_a_windup");
            yield return W(0.3f - 0.05f);
            yield return Shot("10_" + atks[i] + "_b_impact");
            yield return W(2.5f);
            Log("Attack " + atks[i] + " done, boss mode=" + boss.mode);
        }

        // ---------------------------------------------------------- player view of a sweep + parry test
        Destroy(debugCam.gameObject);
        HideHud = false;
        boss.transform.position = new Vector3(0f, 0f, 14f);
        Vector3 front = boss.transform.position + boss.transform.forward * 8f;
        gm.player.Teleport(front, boss.transform.eulerAngles.y + 180f);
        LookAt(boss.hips.position);
        yield return W(0.5f);
        int parriesBefore = gm.parries;
        boss.StartAttack(Boss.Atk.Sweep);
        yield return W(0.72f);
        yield return Shot("20_player_view_glint");
        yield return W(0.15f);
        pBlock = true; blockHeld = true;   // press block ~0.1 s before impact
        yield return W(0.05f);
        yield return Shot("21_player_view_parry");
        yield return W(0.4f);
        blockHeld = false;
        Log("Parry test: parries " + parriesBefore + " -> " + gm.parries + ", posture=" + boss.posture.ToString("0") + ", health=" + gm.playerCombat.health);
        yield return W(1.5f);

        // Perilous: slam with a dash to the side.
        float hpBefore = gm.playerCombat.health;
        boss.StartAttack(Boss.Atk.Slam);
        yield return W(1.0f);
        yield return Shot("22_player_view_perilous");
        botMove = new Vector2(1f, 0f); pDash = true;
        yield return W(0.6f);
        botMove = Vector2.zero;
        Log("Dodge test (slam + dash right): health " + hpBefore + " -> " + gm.playerCombat.health);
        yield return W(2f);

        // ---------------------------------------------------------- free AI fight for 25 s (robustness)
        {
            int b0 = gm.blocks, p0 = gm.parries, h0 = gm.hitsTaken;
            boss.aiEnabled = true;
            blockHeld = true;
            gm.hud.ShowBoss(); // the bot skips the intro roar that normally shows the boss bar
            string modes = "";
            Boss.Atk lastSeen = Boss.Atk.None;
            float nextTap = 0f;
            bool shotDone = false;
            int frames = 0; float worst = 0f;
            for (float t = 0f; t < 25f; t += Time.deltaTime)
            {
                gm.playerCombat.health = gm.playerCombat.maxHealth;
                if (boss.atk != Boss.Atk.None && boss.atk != lastSeen) { modes += boss.atk + " "; }
                lastSeen = boss.atk;
                if (t > nextTap) { pBlock = true; nextTap = t + Random.Range(0.5f, 1.2f); }
                frames++; worst = Mathf.Max(worst, Time.unscaledDeltaTime);
                if (t > 12f && !shotDone) { shotDone = true; yield return Shot("23_ai_fight"); }
                yield return null;
            }
            blockHeld = false;
            boss.aiEnabled = false;
            Log("Performance (AI fight, rain): " + (frames / 25f).ToString("0") + " fps average, worst frame " + (worst * 1000f).ToString("0") + " ms");
            Log("AI fight 25 s: attacks [" + modes + "] blocks +" + (gm.blocks - b0) + " parries +" + (gm.parries - p0) + " hits +" + (gm.hitsTaken - h0) + " posture=" + boss.posture.ToString("0") + " mode=" + boss.mode);
            while (boss.mode != Boss.Mode.Idle && boss.mode != Boss.Mode.Dormant) yield return null;
            gm.playerCombat.health = gm.playerCombat.maxHealth;
            boss.posture = 0f;
        }

        // ---------------------------------------------------------- phases and executions
        for (int ph = 1; ph <= 3; ph++)
        {
            gm.playerCombat.health = gm.playerCombat.maxHealth;
            yield return W(0.5f);
            // View of the core socket for this phase.
            debugCam = new GameObject("DebugCam").AddComponent<Camera>();
            debugCam.depth = 10; debugCam.fieldOfView = 55f; debugCam.clearFlags = CameraClearFlags.SolidColor; debugCam.backgroundColor = RenderSettings.fogColor;
            HideHud = true;
            Vector3 bc = boss.transform.position;
            Vector3 camPos = ph == 1 ? bc + boss.transform.TransformDirection(new Vector3(6f, 9f, -12f))
                           : ph == 2 ? bc + boss.transform.TransformDirection(new Vector3(7f, 1.5f, 6f))
                           : bc + boss.transform.TransformDirection(new Vector3(5f, 17f, -6f));
            Place(camPos, boss.core.transform.position);
            yield return Shot("30_phase" + ph + "_core_location");
            Destroy(debugCam.gameObject);
            HideHud = false;

            boss.ForceStagger();
            yield return W(1.2f);
            Vector3 corePos = boss.core.transform.position;
            Vector3 stand = boss.transform.position + boss.transform.forward * 6.3f;
            gm.player.Teleport(stand, boss.transform.eulerAngles.y + 180f);
            yield return null;
            LookAt(corePos);
            yield return W(0.3f);
            LookAt(boss.core.transform.position);
            yield return W(0.1f);
            yield return Shot("31_phase" + ph + "_staggered_player_view");
            Log("Phase " + ph + ": core targetable=" + gm.playerCombat.CoreTargetable + " dist=" + Vector3.Distance(gm.player.cameraHolder.position, boss.core.transform.position).ToString("0.0"));
            Vector3 before = gm.player.transform.position;
            pAttack = true;
            yield return W(0.25f);
            yield return Shot("32_phase" + ph + "_core_strike");
            yield return W(0.9f);
            Log("Core strike knockback: " + Vector3.Distance(Flat(before), Flat(gm.player.transform.position)).ToString("0.0") + " m, core open during transition=" + boss.CoreOpen);
            yield return W(3.1f);
            Log("After core strike: phase=" + boss.phase + " mode=" + boss.mode);
            if (ph < 3) { boss.mode = Boss.Mode.Idle; }
        }
        yield return W(2f);
        debugCam = new GameObject("DebugCam").AddComponent<Camera>();
        debugCam.depth = 10; debugCam.fieldOfView = 60f; debugCam.clearFlags = CameraClearFlags.SolidColor; debugCam.backgroundColor = RenderSettings.fogColor;
        Place(boss.transform.position + new Vector3(18f, 10f, -18f), boss.transform.position + Vector3.up * 2f);
        yield return Shot("40_boss_shattered");
        Destroy(debugCam.gameObject);
        yield return W(2f);
        HideHud = false;
        yield return Shot("41_victory_screen");
        Log("Final state: " + gm.state);
        log.Close();
        Application.Quit();
    }

    IEnumerator MovementTests()
    {
        var m = gm.player;

        // Wallrun along W1 (wall on the left).
        m.Teleport(new Vector3(-11.9f, 0.05f, -26.5f), 0f);
        yield return W(0.3f);
        botMove = new Vector2(0f, 1f);
        yield return W(0.35f);
        pJump = true;
        yield return Track("Wallrun", 1.6f, PlayerMotor.MState.WallRun);
        yield return Shot("05_wallrun");
        botMove = Vector2.zero;
        yield return W(1f);

        // Wall climb on W1 (facing it).
        m.Teleport(new Vector3(-11.85f, 0.05f, -18f), -90f);
        yield return W(0.3f);
        botMove = new Vector2(0f, 1f);
        yield return W(0.05f);
        pJump = true;
        yield return Track("WallClimb", 1.2f, PlayerMotor.MState.WallClimb);
        botMove = Vector2.zero;
        yield return W(1f);

        // Climb onto the house roof via crates then the house wall (mantle).
        // Slide.
        m.Teleport(new Vector3(0f, 0.05f, -38f), 0f);
        yield return W(0.3f);
        botMove = new Vector2(0f, 1f);
        yield return W(0.5f);
        pCrouchDown = true; crouchHeld = true;
        yield return Track("Slide", 1.0f, PlayerMotor.MState.Slide);
        crouchHeld = false;
        yield return W(0.3f);

        // Dash.
        pDash = true;
        yield return Track("Dash", 0.4f, PlayerMotor.MState.Dash);
        botMove = Vector2.zero;
        yield return W(0.5f);

        // Double jump height.
        float y0 = m.transform.position.y, maxY = y0;
        pJump = true;
        for (float t = 0f; t < 1.2f; t += Time.deltaTime)
        {
            if (t > 0.3f && t < 0.32f + Time.deltaTime) pJump = true;
            maxY = Mathf.Max(maxY, m.transform.position.y);
            yield return null;
        }
        Log("Double jump: max height " + (maxY - y0).ToString("0.00") + " m (expected about 3.5 to 3.8)");
        yield return W(0.5f);
    }

    IEnumerator Track(string label, float duration, PlayerMotor.MState expected)
    {
        var m = gm.player;
        bool seen = false;
        string seq = "";
        PlayerMotor.MState last = (PlayerMotor.MState)(-1);
        Vector3 start = m.transform.position;
        float maxY = start.y, maxSpeed = 0f;
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            if (m.state != last) { seq += m.state + "@" + t.ToString("0.00") + " "; last = m.state; }
            if (m.state == expected) seen = true;
            maxY = Mathf.Max(maxY, m.transform.position.y);
            maxSpeed = Mathf.Max(maxSpeed, new Vector2(m.velocity.x, m.velocity.z).magnitude);
            yield return null;
        }
        Log(label + ": " + (seen ? "OK" : "FAILED") + " | states " + seq + "| moved " + Vector3.Distance(start, m.transform.position).ToString("0.0")
            + " m, max height " + (maxY - start.y).ToString("0.0") + " m, max speed " + maxSpeed.ToString("0.0"));
    }

    void FillInput()
    {
        PInput.move = botMove;
        PInput.look = botLook;
        PInput.jumpDown = pJump; pJump = false;
        PInput.dashDown = pDash; pDash = false;
        PInput.crouchDown = pCrouchDown; pCrouchDown = false;
        PInput.crouchHeld = crouchHeld;
        PInput.attackDown = pAttack; pAttack = false;
        PInput.blockDown = pBlock; pBlock = false;
        PInput.blockHeld = blockHeld;
    }

    void LookAt(Vector3 p)
    {
        Vector3 d = p - gm.player.cameraHolder.position;
        float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        float pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
        gm.player.SetLook(yaw, pitch);
    }

    void Place(Vector3 pos, Vector3 lookAt)
    {
        debugCam.transform.position = pos;
        debugCam.transform.rotation = Quaternion.LookRotation(lookAt - pos);
    }

    IEnumerator Shot(string name)
    {
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
        yield return null;
        yield return null;
    }

    static Vector3 Flat(Vector3 v) { return new Vector3(v.x, 0f, v.z); }

    static IEnumerator W(float s)
    {
        float end = Time.time + s;
        while (Time.time < end) yield return null;
    }

    void Log(string s)
    {
        Debug.Log("[TEST] " + s);
        log.WriteLine(s);
    }
}
