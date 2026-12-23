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

    float K => boss.K;
    Vector3 c, f, r;
    void Diag()
    {
        var cam = gm.playerCombat.cam;
        Vector3 cp = cam.transform.position, d = boss.core.transform.position - cp;
        string hit = "rien";
        if (Physics.Raycast(cp, d.normalized, out RaycastHit h, d.magnitude + 1f, ~((1 << 2) | (1 << 8)), QueryTriggerInteraction.Ignore)) hit = h.collider.name + " à " + h.distance.ToString("0.0");
        Log("   diag : CoreOpen=" + boss.CoreOpen + " stagger=" + boss.Staggered + " dist=" + d.magnitude.ToString("0.0") + " angle=" + Vector3.Angle(cam.transform.forward, d).ToString("0") + " rayon->" + hit + " cam=" + cp.ToString("0.0") + " cœur=" + boss.core.transform.position.ToString("0.0") + " boss=" + boss.transform.position.ToString("0.0"));
    }

    Vector3 home; float homeYaw;
    void Frame() { c = boss.transform.position; f = boss.transform.forward; r = boss.transform.right; }
    /// <summary>Point dans le repère du chevalier, en unités du modèle (1 ≈ 4,5 m).</summary>
    Vector3 B(float x, float y, float z) => c + r * x * K + Vector3.up * y * K + f * z * K;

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
        home = boss.transform.position; homeYaw = boss.transform.eulerAngles.y;
        PInput.botFill = FillInput;
        KnightIntroCinematic.Skip = false;
        yield return null;
        gm.SetState(GameState.Playing);
        boss.aiEnabled = false;
        gm.playerCombat.maxHealth = gm.playerCombat.health = 100000f;

        debugCam = new GameObject("DebugCam").AddComponent<Camera>();
        debugCam.depth = 10; debugCam.fieldOfView = 45f; debugCam.nearClipPlane = 0.1f; debugCam.farClipPlane = 400f;
        debugCam.clearFlags = CameraClearFlags.SolidColor; debugCam.backgroundColor = RenderSettings.fogColor;
        DebugShots.HideHud = true;

        Frame();
        Log("Échelle du chevalier : " + K.ToString("0.00") + " (hauteur ≈ " + (2.42f * K).ToString("0.0") + " m)");
        gm.player.Teleport(B(0f, 0f, 9f), boss.transform.eulerAngles.y + 180f);
        yield return WR(1f);
        Place(B(2.2f, 1.3f, 5.5f), B(0f, 1.0f, 0f));
        yield return Shot("K01_endormi");

        // ---------------------------------------------------------- lumières de l'arène (vue joueur depuis l'entrée, vue haute)
        debugCam.enabled = false;
        gm.player.Teleport(gm.playerSpawn.position, gm.playerSpawn.eulerAngles.y);
        yield return WR(0.4f);
        LookAt(B(0f, 1.2f, 0f));
        yield return WR(0.2f);
        yield return Shot("L01_lumieres_vue_joueur");
        Place(new Vector3(-30f, 26f, -44f), new Vector3(0f, 0f, 2f));
        yield return Shot("L02_lumieres_vue_haute");
        Place(new Vector3(20f, 4f, -20f), new Vector3(-6f, 0f, 6f));
        yield return Shot("L03_lumieres_sol");

        // ---------------------------------------------------------- réveil
        debugCam.enabled = false;   // sinon les captures C0x viennent de la caméra fixe de L03
        boss.aiEnabled = true;
        gm.player.Teleport(B(0f, 0f, 5f), boss.transform.eulerAngles.y + 180f);
        float t0 = Time.time;
        while (boss.mode == KnightBoss.Mode.Dormant && Time.time - t0 < 3f) yield return null;
        Log("Réveil : mode=" + boss.mode + " (cinématique)");
        // cinématique d'intro vue par la caméra du joueur (la caméra de debug est coupée)
        float c0 = Time.time;
        DebugShots.HideHud = false;   // laisser l'ATH dessiner les bandes noires de la cinématique
        foreach (var (ct, cname) in new[] { (1.6f, "C01_cine_approche"), (4.3f, "C02_cine_coeur_sort"), (5.8f, "C03_cine_coeur_epaule"),
                                           (6.95f, "C04_cine_trois_cibles"), (8.1f, "C05_cine_cri"), (9.4f, "C06_cine_retour") })
        {
            while (Time.time - c0 < ct) yield return null;
            yield return Shot(cname);
        }
        while (boss.mode == KnightBoss.Mode.Intro && Time.time - c0 < 14f) yield return null;
        Log("Fin de cinématique après " + (Time.time - c0).ToString("0.0") + " s, point faible sur " + (boss.core ? boss.core.transform.parent?.name : "?"));
        KnightIntroCinematic.Skip = true;
        DebugShots.HideHud = true;
        boss.aiEnabled = false;
        boss.ForceIdle();
        yield return W(1.0f);

        // ---------------------------------------------------------- plans fixes
        Frame();
        gm.player.Teleport(B(0f, 0f, 9f), boss.transform.eulerAngles.y + 180f);
        yield return W(0.3f);
        Place(B(1.6f, 0.9f, 4.4f), B(0f, 1.2f, 0f)); yield return Shot("K03_face_3quarts");
        Place(B(0.35f, 2.25f, 1.1f), boss.head.position + Vector3.up * 0.3f * K); yield return Shot("K04_casque_tete");
        Place(B(0.25f, 1.8f, 0.95f), boss.heartBone.position); yield return Shot("K05_coeur_cage");
        Place(B(-1.4f, 2.0f, -3.0f), B(0f, 1.5f, 0f)); yield return Shot("K06_dos_cape");
        Place(B(4.2f, 1.3f, 0.3f), B(0f, 1.2f, 0f)); yield return Shot("K07_profil");
        Place(B(1.0f, 2.25f, 0.4f), boss.socketShoulderR.position); yield return Shot("K09_point_faible_epaule");
        debugCam.enabled = false;
        LookAt(B(0f, 1.5f, 0f));
        yield return W(0.2f);
        yield return Shot("K08_vue_joueur");
        yield return Flask();
        debugCam.enabled = true;

        // ---------------------------------------------------------- attaques (unités du modèle pour la distance du joueur)
        yield return Attack(KnightBoss.Atk.Slash, 2.0f, new[] { 0.75f, 0.94f }, "K10_Slash");
        yield return Attack(KnightBoss.Atk.Combo, 2.0f, new[] { 0.62f, 0.8f, 0.98f, 1.24f, 1.32f, 1.5f, 2.1f, 2.32f, 2.5f }, "K11_Combo", true);
        yield return Attack(KnightBoss.Atk.Thrust, 3.2f, new[] { 1.1f }, "K12_Thrust");
        yield return Attack(KnightBoss.Atk.Leap, 4.0f, new[] { 0.95f, 1.32f }, "K13_Leap");
        yield return Attack(KnightBoss.Atk.Kick, 1.0f, new[] { 0.6f, 0.74f }, "K14_Pietinement");
        yield return Attack(KnightBoss.Atk.Spin, -1.8f, new[] { 0.5f, 0.64f }, "K15_DemiTour");
        yield return Attack(KnightBoss.Atk.Backhand, 1.4f, new[] { 0.5f, 0.72f, 0.95f }, "K15b_Revers", true);
        yield return Attack(KnightBoss.Atk.Bound, 7f, new[] { 0.9f, 1.45f, 2.08f, 2.6f }, "K16_GrandBond", true);
        yield return Attack(KnightBoss.Atk.Orbs, 5f, new[] { 1.1f, 1.7f, 2.1f }, "K17_Orbes", true);
        yield return Attack(KnightBoss.Atk.Laser, 5f, new[] { 1.0f, 1.6f, 2.2f }, "K18_Rayon", true);

        // ---------------------------------------------------------- articulations (gros plans pendant des poses extrêmes)
        boss.ForceIdle(); yield return W(0.8f); Frame();
        gm.player.Teleport(B(0f, 0f, 3f), boss.transform.eulerAngles.y + 180f);
        boss.StartAttack(KnightBoss.Atk.Combo);
        yield return W(1.75f / boss.tempo[0]);
        Place(B(1.6f, 2.0f, 1.0f), upperPos(true)); yield return Shot("K19a_coude_bras_leve");
        while (boss.mode == KnightBoss.Mode.Attack) yield return null;
        boss.ForceIdle(); yield return W(0.6f); Frame();
        boss.StartAttack(KnightBoss.Atk.Kick);
        yield return W(0.6f / boss.tempo[0]);
        Place(B(1.4f, 0.6f, 1.2f), boss.kneeR.position); yield return Shot("K19b_genou_leve");
        while (boss.mode == KnightBoss.Mode.Attack) yield return null;

        // ---------------------------------------------------------- parade
        boss.ForceIdle(); yield return W(0.6f); Frame();
        gm.player.Teleport(B(0f, 0f, 1.9f), boss.transform.eulerAngles.y + 180f);
        LookAt(B(0f, 1.0f, 0.5f));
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

        // ---------------------------------------------------------- IA libre (le bot bloque, attaque, et s'écarte quand il est loin)
        boss.ForceIdle();
        boss.ResumeAI();
        float aiStart = Time.realtimeSinceStartup; int frames = 0; string seen = ""; KnightBoss.Atk last = KnightBoss.Atk.None;
        int b0 = gm.blocks, p0 = gm.parries, h0 = gm.hitsTaken;
        int shotN = 0; float nextShot = 4f;
        while (Time.realtimeSinceStartup - aiStart < 26f)
        {
            frames++;
            Vector3 to = boss.transform.position - gm.player.transform.position; to.y = 0f;
            LookAt(boss.hips.position + Vector3.up * 0.2f * K);
            float el = Time.realtimeSinceStartup - aiStart;
            // le bot alterne : collé au géant, puis loin (pour déclencher bonds, orbes et rayons)
            bool far = (int)(el / 6.5f) % 2 == 1;
            botMove = far ? (to.magnitude < 7f * K ? new Vector2(0f, -1f) : Vector2.zero) : (to.magnitude > 1.7f * K ? new Vector2(0f, 1f) : Vector2.zero);
            blockHeld = true;
            if (!far && !boss.Staggered && !boss.CoreOpen && Random.value < 0.03f) { blockHeld = false; pAttack = true; }
            if (boss.atk != KnightBoss.Atk.None && boss.atk != last) seen += boss.atk + " ";
            last = boss.atk;
            if (el > nextShot && shotN < 4) { nextShot += 5.5f; shotN++; yield return Shot("K2" + shotN + "_ia_libre_vue_joueur"); }
            yield return null;
        }
        float fps = frames / (Time.realtimeSinceStartup - aiStart);
        boss.aiEnabled = false; blockHeld = false; botMove = Vector2.zero;
        Log("IA 26 s : attaques [" + seen + "] blocages +" + (gm.blocks - b0) + " parades +" + (gm.parries - p0) + " coups +" + (gm.hitsTaken - h0) + " | " + fps.ToString("0") + " i/s");
        float wt = Time.time;
        while ((boss.mode == KnightBoss.Mode.Attack || boss.mode == KnightBoss.Mode.Stagger || boss.mode == KnightBoss.Mode.Recoil) && Time.time - wt < 12f) yield return null;
        boss.ForceIdle();
        if (boss.phase != 1) { Log("(l'IA libre a fait avancer la phase : " + boss.phase + ", remise en phase 1)"); boss.ForcePhase(1); }

        // ---------------------------------------------------------- phases 1 -> 2 -> 3 (posture brisée puis point faible devant le cœur)
        for (int ph = 1; ph <= 2; ph++)
        {
            boss.ForceIdle();
            boss.posture = 0f;
            yield return W(0.8f);
            Frame();
            Place(ph == 1 ? B(1.3f, 2.1f, 0.8f) : B(-1.3f, 2.1f, 0.8f), boss.core.transform.position);
            yield return Shot("K3" + ph + "_point_faible_phase" + ph);
            boss.ForceStagger();
            yield return W(1.0f);
            Place(B(2.0f, 0.8f, 2.6f), B(0f, 0.6f, 0f));
            yield return Shot("K3" + ph + "b_posture_brisee");
            Vector3 cp = boss.core.transform.position;
            Log("Phase " + ph + " : point faible (genoux) à " + cp.y.ToString("0.0") + " m du sol");
            gm.player.Teleport(new Vector3(cp.x, 0f, cp.z) + f * 2.0f, boss.transform.eulerAngles.y + 180f);
            yield return W(0.2f);
            LookAt(boss.core.transform.position);
            yield return null;
            Log("Phase " + ph + " : point faible visable=" + gm.playerCombat.CoreTargetable);
            Diag();
            debugCam.enabled = false;
            yield return Shot("K3" + ph + "c_vue_joueur_coeur");
            pAttack = true;
            yield return W(0.9f);
            debugCam.enabled = true;
            Place(B(2.4f, 1.0f, 3.6f), B(0f, 1.3f, 0f));
            yield return Shot("K3" + ph + "d_changement_phase");
            yield return W(2.6f);
            Log("Après le coup : phase=" + boss.phase + " mode=" + boss.mode);
        }

        // ---------------------------------------------------------- phase 3 : tête, effondrement, coup de grâce
        boss.ForceIdle();
        yield return W(1f);
        Frame();
        Place(B(0.9f, 2.6f, 1.3f), boss.core.transform.position);
        yield return Shot("K40_point_faible_tete");
        Place(B(0.3f, 1.8f, 0.95f), boss.heartBone.position);
        yield return Shot("K41_coeur_a_nu");
        yield return Attack(KnightBoss.Atk.Nova, 2.0f, new[] { 1.37f }, "K42_Nova");
        yield return Attack(KnightBoss.Atk.Grab, 1.0f, new[] { 0.87f, 1.4f }, "K43_Empoignade");
        yield return Attack(KnightBoss.Atk.Wave, 4.0f, new[] { 1.2f }, "K44_Vague");

        // la tête est frappée (même chemin que l'épée du joueur) : il s'effondre et le cœur se découvre
        boss.ForceIdle();
        boss.posture = 0f;
        yield return W(0.8f);
        boss.OnExecutionStart();
        boss.OnCoreDestroyed();
        yield return W(1.6f);
        Frame();
        Place(B(1.8f, 0.7f, 2.4f), B(0f, 0.6f, 0f));
        yield return Shot("K45_effondre");
        Vector3 hc = boss.core.transform.position;
        Log("Phase 3 : effondré=" + boss.Staggered + " cœur exposé=" + boss.HeartExposed + " à " + hc.y.ToString("0.0") + " m");
        gm.player.Teleport(new Vector3(hc.x, 0f, hc.z) + f * 2.0f, boss.transform.eulerAngles.y + 180f);
        yield return W(0.3f);
        LookAt(boss.core.transform.position);
        yield return null;
        Diag();
        Log("Phase 3 : cœur visable=" + gm.playerCombat.CoreTargetable + " coup de grâce à mains nues=" + boss.HandFinisherNow);
        debugCam.enabled = false;
        pAttack = true;
        float fs = Time.realtimeSinceStartup;
        float[] at = { 0.25f, 0.5f, 0.8f, 1.1f, 1.4f, 1.8f, 2.15f, 2.35f, 2.6f, 3.1f, 3.9f };
        for (int i = 0; i < at.Length; i++)
        {
            while (Time.realtimeSinceStartup - fs < at[i]) yield return null;
            yield return Shot("K5" + i.ToString("00") + "_coup_de_grace");
        }
        debugCam.enabled = true;
        Frame();
        Place(B(1.8f, 0.9f, 2.6f), B(0f, 0.8f, 0f));
        yield return Shot("K60_petales_exterieur");
        Log("Fin du coup de grâce : boss mode=" + boss.mode + " joueur=" + gm.playerCombat.cstate);
        yield return WR(3f);
        yield return Shot("K61_chevalier_mort");
        debugCam.enabled = false;
        DebugShots.HideHud = false;
        while (gm.state != GameState.Victory && Time.realtimeSinceStartup - fs < 15f) yield return null;
        yield return WR(1.2f);
        yield return Shot("K62_victoire");
        Log("État final : " + gm.state);
        log.Close();
        Application.Quit();
    }

    /// <summary>Fiole d'énergie, vue du joueur : levée, serrée, craquée, lucioles vers le bras ; vérifie aussi le soin rendu.</summary>
    IEnumerator Flask()
    {
        var pc = gm.playerCombat;
        float max0 = pc.maxHealth, hp0 = pc.health;
        pc.maxHealth = 100f; pc.health = 40f;
        int n0 = pc.flasks;
        DebugShots.HideHud = false;
        float[] at = { 0.3f, 0.45f, 0.57f, 0.63f, 0.72f, 0.88f, 1.05f, 1.25f, 1.5f };
        pc.StartHeal();
        float start = Time.time;
        for (int i = 0; i < at.Length; i++)
        {
            while (Time.time - start < at[i]) yield return null;
            yield return Shot("K70_fiole_" + (char)('a' + i));
        }
        yield return W(1f);
        Log("Fiole d'énergie : vie 40 -> " + pc.health.ToString("0.0") + " (attendu 80), fioles " + n0 + " -> " + pc.flasks + ", état=" + pc.cstate + ", bras rendu=" + !(pc.flaskCrush && pc.flaskCrush.arm.driven));

        // touché avant qu'elle ne craque : le geste s'arrête, la fiole est gardée
        pc.health = 60f; int n1 = pc.flasks;
        pc.StartHeal();
        yield return W(0.3f);
        pc.ReceiveAttack(new AttackHit { damage = 5f, perilous = true, source = boss.transform.position });
        yield return W(1.5f);
        Log("Fiole interrompue : vie 60 -> " + pc.health.ToString("0.0") + " (attendu 55), fioles " + n1 + " -> " + pc.flasks + ", état=" + pc.cstate);
        DebugShots.HideHud = true;
        pc.flasks = pc.maxFlasks;
        pc.maxHealth = max0; pc.health = hp0;
    }

    Vector3 upperPos(bool right) => right ? boss.elbowR.position : boss.elbowL.position;

    /// <summary>Lance une attaque, joueur à dist (unités du modèle ; négatif = dans son dos), captures aux instants donnés.</summary>
    IEnumerator Attack(KnightBoss.Atk a, float dist, float[] times, string shot, bool wide = false)
    {
        boss.ForceIdle();
        boss.Warp(home, homeYaw);   // le Grand bond l'envoie parfois contre le mur : on le remet au centre, le joueur reste dans l'arène
        yield return W(0.6f);
        Frame();
        gm.player.Teleport(B(0f, 0f, dist), boss.transform.eulerAngles.y + (dist >= 0f ? 180f : 0f));
        LookAt(boss.hips.position);
        yield return W(0.25f);
        if (wide) Place(B(4.5f, 2.2f, Mathf.Max(dist, 2f) * 0.5f - 2.5f), B(0f, 0.6f, Mathf.Max(dist, 2f) * 0.5f));
        else Place(B(3.0f, 1.3f, 1.4f), B(0f, 0.8f, 1.2f));
        float h0 = gm.playerCombat.health;
        boss.StartAttack(a);
        float tp = boss.tempo[boss.phase - 1];
        float start = Time.time;
        for (int i = 0; i < times.Length; i++)
        {
            while ((Time.time - start) * tp < times[i]) yield return null;
            yield return Shot(shot + (times.Length > 1 ? "_" + (char)('a' + i) : ""));
        }
        float wt = Time.time;
        while (boss.mode == KnightBoss.Mode.Attack && Time.time - wt < 8f) yield return null;
        Log("Attaque " + a + " : dégâts au joueur " + (h0 - gm.playerCombat.health).ToString("0") + ", mode=" + boss.mode
            + ", déplacement du boss " + Vector3.Distance(c, boss.transform.position).ToString("0.0") + " m");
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
