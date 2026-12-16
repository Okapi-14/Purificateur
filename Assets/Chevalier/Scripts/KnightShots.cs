using System.Collections;
using System.IO;
using UnityEngine;

/// <summary>
/// Test automatique du Chevalier (lancer le build avec « -shots &lt;dossier&gt; » dans la scène Arena_Chevalier) :
/// réveil, chaque attaque, parade, posture brisée, les 3 phases et le coup de grâce à mains nues,
/// avec des captures d'écran et un log.txt.
/// </summary>
public class KnightShots : MonoBehaviour
{
    string dir;
    StreamWriter log;
    GameManager gm;
    KnightBoss boss;
    Camera debugCam;
    Vector2 botMove, botLook;
    bool pAttack, pBlock, blockHeld;

    IEnumerator Start()
    {
        string[] args = System.Environment.GetCommandLineArgs();
        dir = Path.Combine(Application.persistentDataPath, "shots_chevalier");
        for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-shots") dir = args[i + 1];
        Directory.CreateDirectory(dir);
        log = new StreamWriter(Path.Combine(dir, "log.txt")) { AutoFlush = true };
        Application.logMessageReceived += (msg, stack, type) =>
        {
            if (type == LogType.Exception || type == LogType.Error) log.WriteLine("[" + type + "] " + msg + "\n" + stack);
        };

        gm = GameManager.I;
        boss = gm.boss as KnightBoss;
        PInput.botFill = FillInput;
        yield return null;
        gm.SetState(GameState.Playing);
        boss.aiEnabled = false;
        gm.playerCombat.maxHealth = gm.playerCombat.health = 100000f;

        debugCam = new GameObject("DebugCam").AddComponent<Camera>();
        debugCam.depth = 10; debugCam.fieldOfView = 40f; debugCam.nearClipPlane = 0.05f; debugCam.farClipPlane = 300f;
        debugCam.clearFlags = CameraClearFlags.SolidColor; debugCam.backgroundColor = RenderSettings.fogColor;
        DebugShots.HideHud = true;

        Vector3 c = boss.transform.position;
        Vector3 f = boss.transform.forward, r = boss.transform.right;
        gm.player.Teleport(c + f * 14f, boss.transform.eulerAngles.y + 180f);
        yield return WR(1f);
        Place(c + f * 4.5f + r * 2.2f + Vector3.up * 1.6f, c + Vector3.up * 1.0f);
        yield return Shot("K01_endormi");

        // ---------------------------------------------------------- réveil
        boss.aiEnabled = true;
        gm.player.Teleport(c + f * 8f, boss.transform.eulerAngles.y + 180f);
        float t0 = Time.time;
        while (boss.mode == KnightBoss.Mode.Dormant && Time.time - t0 < 3f) yield return null;
        Log("Réveil : mode=" + boss.mode);
        yield return W(2.2f);
        Place(c + f * 4.2f - r * 1.8f + Vector3.up * 1.5f, c + Vector3.up * 1.6f);
        yield return Shot("K02_reveil_cri");
        yield return W(2.2f);
        boss.aiEnabled = false;
        boss.ForceIdle();
        yield return W(0.8f);

        // ---------------------------------------------------------- plans fixes
        c = boss.transform.position; f = boss.transform.forward; r = boss.transform.right;
        Place(c + f * 4.6f + r * 1.6f + Vector3.up * 1.5f, c + Vector3.up * 1.25f); yield return Shot("K03_face_3quarts");
        Place(c + f * 1.3f + r * 0.35f + Vector3.up * 2.15f, boss.head.position); yield return Shot("K04_casque");
        Place(c + f * 0.9f + r * 0.15f + Vector3.up * 1.8f, boss.heartBone.position); yield return Shot("K05_coeur_cage");
        Place(c - f * 3.2f - r * 1.4f + Vector3.up * 2.2f, c + Vector3.up * 1.5f); yield return Shot("K06_dos_valve_cape");
        Place(c + r * 4.5f + Vector3.up * 1.4f, c + Vector3.up * 1.2f); yield return Shot("K07_profil");
        debugCam.enabled = false;
        LookAt(boss.heartBone.position);
        yield return Shot("K08_vue_joueur");
        debugCam.enabled = true;

        // ---------------------------------------------------------- attaques
        KnightBoss.Atk[] atks = { KnightBoss.Atk.Slash, KnightBoss.Atk.Combo, KnightBoss.Atk.Thrust, KnightBoss.Atk.Leap, KnightBoss.Atk.Kick };
        float[] impacts = { 0.92f, 2.3f, 1.08f, 1.3f, 0.55f };
        float[] dists = { 6f, 6f, 6f, 9f, 3f };
        for (int i = 0; i < atks.Length; i++)
        {
            yield return Attack(atks[i], impacts[i], dists[i], "K1" + i + "_" + atks[i]);
        }

        // ---------------------------------------------------------- parade
        boss.ForceIdle();
        c = boss.transform.position; f = boss.transform.forward;
        gm.player.Teleport(c + f * 2.4f, boss.transform.eulerAngles.y + 180f);
        LookAt(boss.hips.position + Vector3.up * 0.4f);
        yield return W(0.5f);
        int parries0 = gm.parries;
        boss.StartAttack(KnightBoss.Atk.Slash);
        float tp = boss.tempo[boss.phase - 1];
        yield return W((0.92f - 0.1f) / tp);
        pBlock = true; blockHeld = true;
        yield return W(0.4f);
        blockHeld = false;
        Log("Parade : parades " + parries0 + " -> " + gm.parries + ", posture=" + boss.posture.ToString("0"));
        yield return W(1.5f);

        // ---------------------------------------------------------- IA libre (le bot bloque et attaque)
        boss.ForceIdle();
        boss.ResumeAI();
        float aiStart = Time.realtimeSinceStartup; int frames = 0; string seen = ""; KnightBoss.Atk last = KnightBoss.Atk.None;
        int b0 = gm.blocks, p0 = gm.parries, h0 = gm.hitsTaken;
        while (Time.realtimeSinceStartup - aiStart < 22f)
        {
            frames++;
            Vector3 to = boss.transform.position - gm.player.transform.position; to.y = 0f;
            LookAt(boss.hips.position + Vector3.up * 0.3f);
            botMove = to.magnitude > 2.6f ? new Vector2(0f, 1f) : Vector2.zero;
            blockHeld = true;
            if (!boss.Staggered && !boss.CoreOpen && Random.value < 0.03f) { blockHeld = false; pAttack = true; }
            if (boss.atk != KnightBoss.Atk.None && boss.atk != last) seen += boss.atk + " ";
            last = boss.atk;
            yield return null;
        }
        float fps = frames / (Time.realtimeSinceStartup - aiStart);
        boss.aiEnabled = false; blockHeld = false; botMove = Vector2.zero;
        Log("IA 22 s : attaques [" + seen + "] blocages +" + (gm.blocks - b0) + " parades +" + (gm.parries - p0) + " coups +" + (gm.hitsTaken - h0) + " | " + fps.ToString("0") + " i/s");
        while (boss.mode == KnightBoss.Mode.Attack || boss.mode == KnightBoss.Mode.Stagger || boss.mode == KnightBoss.Mode.Recoil) yield return null;
        boss.ForceIdle();
        if (boss.phase != 1) { Log("(l'IA libre a fait avancer la phase : " + boss.phase + ", remise en phase 1)"); boss.ForcePhase(1); }

        // ---------------------------------------------------------- phases 1 -> 2 -> 3 (posture brisée puis point faible)
        for (int ph = 1; ph <= 2; ph++)
        {
            boss.ForceIdle();
            boss.posture = 0f;
            yield return W(0.8f);
            c = boss.transform.position; f = boss.transform.forward; r = boss.transform.right;
            Place(ph == 1 ? c - f * 2.5f + r * 1.2f + Vector3.up * 2.0f : c + f * 2.2f + r * 0.8f + Vector3.up * 2.2f, boss.core.transform.position);
            yield return Shot("K2" + ph + "_point_faible_phase" + ph);
            boss.ForceStagger();
            yield return W(0.9f);
            Place(c + f * 3f + r * 1.5f + Vector3.up * 1.4f, c + Vector3.up * 0.9f);
            yield return Shot("K2" + ph + "b_posture_brisee");
            gm.player.Teleport(c + f * 1.9f, boss.transform.eulerAngles.y + 180f);
            yield return W(0.2f);
            LookAt(boss.core.transform.position);
            yield return null;
            Log("Phase " + ph + " : point faible visable=" + gm.playerCombat.CoreTargetable);
            debugCam.enabled = false;
            yield return Shot("K2" + ph + "c_vue_joueur_coeur");
            pAttack = true;
            yield return W(0.9f);
            debugCam.enabled = true;
            Place(c + f * 4f - r * 2f + Vector3.up * 1.7f, c + Vector3.up * 1.4f);
            yield return Shot("K2" + ph + "d_changement_phase");
            yield return W(2.6f);
            Log("Après le coup : phase=" + boss.phase + " mode=" + boss.mode);
        }

        // ---------------------------------------------------------- phase 3 : cœur à nu, coup de grâce
        boss.ForceIdle();
        yield return W(1f);
        c = boss.transform.position; f = boss.transform.forward; r = boss.transform.right;
        Place(c + f * 1.1f + r * 0.4f + Vector3.up * 1.85f, boss.heartBone.position);
        yield return Shot("K30_coeur_a_nu");
        Place(c + f * 4.5f + r * 2f + Vector3.up * 1.5f, c + Vector3.up * 1.3f);
        yield return Shot("K31_phase3");
        foreach (var a in new[] { KnightBoss.Atk.Nova, KnightBoss.Atk.Grab, KnightBoss.Atk.Wave })
            yield return Attack(a, a == KnightBoss.Atk.Nova ? 1.35f : a == KnightBoss.Atk.Grab ? 1.4f : 1.05f, a == KnightBoss.Atk.Grab ? 1.4f : 6f, "K3" + (int)a + "_" + a);

        boss.ForceIdle();
        boss.posture = 0f;
        yield return W(1f);
        c = boss.transform.position; f = boss.transform.forward;
        gm.player.Teleport(c + f * 1.6f, boss.transform.eulerAngles.y + 180f);
        yield return W(0.3f);
        LookAt(boss.core.transform.position);
        yield return null;
        Log("Phase 3 : cœur visable=" + gm.playerCombat.CoreTargetable + " coup de grâce à mains nues=" + boss.HandFinisherNow);
        debugCam.enabled = false;
        pAttack = true;
        float fs = Time.realtimeSinceStartup;
        float[] at = { 0.25f, 0.5f, 0.75f, 1.05f, 1.35f, 1.75f, 2.12f, 2.32f, 2.55f, 3.1f, 3.9f };
        for (int i = 0; i < at.Length; i++)
        {
            while (Time.realtimeSinceStartup - fs < at[i]) yield return null;
            yield return Shot("K4" + i.ToString("00") + "_coup_de_grace");
        }
        debugCam.enabled = true;
        c = boss.transform.position; f = boss.transform.forward; r = boss.transform.right;
        Place(c + f * 3.2f + r * 2.2f + Vector3.up * 1.6f, c + Vector3.up * 1.2f);
        yield return Shot("K50_petales_exterieur");
        Log("Fin du coup de grâce : boss mode=" + boss.mode + " joueur=" + gm.playerCombat.cstate);
        yield return WR(3f);
        yield return Shot("K51_chevalier_mort");
        debugCam.enabled = false;
        DebugShots.HideHud = false;
        while (gm.state != GameState.Victory && Time.realtimeSinceStartup - fs < 15f) yield return null;
        yield return WR(1.2f);
        yield return Shot("K52_victoire");
        Log("État final : " + gm.state);
        log.Close();
        Application.Quit();
    }

    IEnumerator Attack(KnightBoss.Atk a, float impact, float dist, string shot)
    {
        boss.ForceIdle();
        yield return W(0.6f);
        Vector3 c = boss.transform.position, f = boss.transform.forward, r = boss.transform.right;
        gm.player.Teleport(c + f * dist, boss.transform.eulerAngles.y + 180f);
        LookAt(boss.hips.position);
        yield return W(0.2f);
        Place(c + r * 5.5f + f * 2.5f + Vector3.up * 1.8f, c + f * 1.5f + Vector3.up * 1.1f);
        boss.StartAttack(a);
        float tp = boss.tempo[boss.phase - 1];
        float h0 = gm.playerCombat.health;
        yield return W(Mathf.Max(0f, impact - 0.05f) / tp);
        yield return Shot(shot);
        while (boss.mode == KnightBoss.Mode.Attack) yield return null;
        Log("Attaque " + a + " : dégâts au joueur " + (h0 - gm.playerCombat.health).ToString("0") + ", mode=" + boss.mode);
    }

    void FillInput()
    {
        PInput.move = botMove;
        PInput.look = botLook;
        PInput.attackDown = pAttack; pAttack = false;
        PInput.blockDown = pBlock; pBlock = false;
        PInput.blockHeld = blockHeld;
    }

    void LookAt(Vector3 p)
    {
        Vector3 d = p - gm.player.cameraHolder.position;
        gm.player.SetLook(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg);
    }

    void Place(Vector3 pos, Vector3 lookAt)
    {
        debugCam.enabled = true;
        debugCam.transform.position = pos;
        debugCam.transform.rotation = Quaternion.LookRotation(lookAt - pos);
    }

    IEnumerator Shot(string name)
    {
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
        yield return null;
    }

    static IEnumerator W(float s) { float end = Time.time + s; while (Time.time < end) yield return null; }
    static IEnumerator WR(float s) { float end = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < end) yield return null; }

    void Log(string s) { Debug.Log("[TEST] " + s); log.WriteLine(s); }
}
