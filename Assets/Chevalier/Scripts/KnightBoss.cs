using UnityEngine;

/// <summary>Pose procédurale du chevalier (repère de la racine, sol à y = 0).</summary>
[System.Serializable]
public struct KPose
{
    public bool idle;                       // clé spéciale : remplacée par la pose de repos courante
    public float hipsY, hipsZ, torsoPitch, torsoYaw, torsoRoll, headPitch;
    public Vector3 handR, handL, weaponDir;
    public float twoHand;                   // 1 = main gauche sur la fusée
    public Vector3 footR, footL;
    public float footW;                     // 1 = pieds imposés par la pose (saut, coup de pied, genou à terre)

    public static KPose Lerp(KPose a, KPose b, float t)
    {
        return new KPose
        {
            hipsY = Mathf.LerpUnclamped(a.hipsY, b.hipsY, t),
            hipsZ = Mathf.LerpUnclamped(a.hipsZ, b.hipsZ, t),
            torsoPitch = Mathf.LerpUnclamped(a.torsoPitch, b.torsoPitch, t),
            torsoYaw = Mathf.LerpUnclamped(a.torsoYaw, b.torsoYaw, t),
            torsoRoll = Mathf.LerpUnclamped(a.torsoRoll, b.torsoRoll, t),
            headPitch = Mathf.LerpUnclamped(a.headPitch, b.headPitch, t),
            handR = Vector3.LerpUnclamped(a.handR, b.handR, t),
            handL = Vector3.LerpUnclamped(a.handL, b.handL, t),
            weaponDir = Vector3.Slerp(Safe(a.weaponDir), Safe(b.weaponDir), Mathf.Clamp01(t)),
            twoHand = Mathf.LerpUnclamped(a.twoHand, b.twoHand, t),
            footR = Vector3.LerpUnclamped(a.footR, b.footR, t),
            footL = Vector3.LerpUnclamped(a.footL, b.footL, t),
            footW = Mathf.LerpUnclamped(a.footW, b.footW, t),
        };
    }

    static Vector3 Safe(Vector3 v) => v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
}

/// <summary>
/// « Sire Aubran, le Cœur-Horloge » : chevalier mort-vivant en armure de plates, animé entièrement par code
/// (poses clés + IK à deux os + pas procéduraux), comme le Colosse.
/// Un cœur mécanique noir bat dans sa poitrine ; ses pulsations bleues courent dans les veines de l'armure.
/// Phase 1 : le point faible est la valve du dos. Phase 2 : le port de la gorge. Phase 3 : le cœur lui-même,
/// que le joueur arrache avec son bras mécanique (voir HeartFinisher).
/// Briser la posture le met à genoux et expose le cœur, quelle que soit la phase.
/// </summary>
public class KnightBoss : BossBase
{
    [Header("Squelette")]
    public Transform hips;
    public Transform torso, head, heartBone, heartMesh, cage;
    public Transform upperR, lowerR, weapon, weaponTip;
    public Transform upperL, lowerL;
    public Transform thighR, shinR, footR, thighL, shinL, footL;
    public Transform tassetR, tassetL, tabardF, tabardB;
    public float upperLen = 0.40f, lowerLen = 0.45f, thighLen = 0.58f, shinLen = 0.56f;
    public float hipsHeight = 1.30f, ankleHeight = 0.08f;
    public Vector3 footHomeR = new Vector3(0.17f, 0f, -0.12f), footHomeL = new Vector3(-0.17f, 0f, 0.16f);

    [Header("Point faible")]
    public Transform socketValve, socketThroat, socketHeart;
    public Transform[] cageBars;
    public Light heartLight;
    public HeartPulse pulse;

    [Header("Effets")]
    public Material fxAdditive;
    public Material petalMat, flakeMat, haloMat;

    [Header("Réglages")]
    public float postureDecay = 6f;
    public float postureDecayDelay = 2.5f;
    public float staggerDuration = 5f;
    public float[] tempo = { 1f, 1.1f, 1.22f };
    public float[] turnSpeed = { 160f, 200f, 240f };
    public float[] walkSpeed = { 2.3f, 2.7f, 3.2f };
    public Vector2[] cooldown = { new Vector2(1.1f, 1.8f), new Vector2(0.8f, 1.4f), new Vector2(0.5f, 1.1f) };
    public float arenaHalf = 34f;
    public float wakeDistance = 26f;

    public enum Mode { Dormant, Intro, Idle, Attack, Stagger, Recoil, Finisher, Dead }
    public enum Atk { None, Slash, Combo, Thrust, Leap, Kick, Nova, Grab, Wave, Backstep }

    [Header("Debug")]
    public Mode mode = Mode.Dormant;
    public Atk atk = Atk.None;

    public override bool Staggered => mode == Mode.Stagger;
    public override bool CoreOpen => core && core.Targetable && core.gameObject.activeInHierarchy
                                     && (mode == Mode.Idle || mode == Mode.Attack || mode == Mode.Stagger);
    public override bool HandFinisherNow => phase >= 3;
    public override Color CoreColor => new Color(0.35f, 0.7f, 1f);
    public override string CoreActionText => phase >= 3 ? "[Clic]  ARRACHEZ-LUI LE CŒUR" : "[Clic]  FRAPPEZ LE POINT FAIBLE";
    public override string TitleLine => "Prototype  —  Le Chevalier au cœur d'engrenages";
    public override string DeathLine => "Son cœur bat toujours. Le vôtre, plus pour longtemps.";
    public override string VictoryTitle => "CŒUR BRISÉ";

    const int EnvMask = ~((1 << 2) | (1 << 8) | (1 << 9));

    GameManager gm;
    KPose cur, target, snap;
    float modeT, atkT, atkPrevT, cooldownLeft = 1.5f, lastPostureGain, flinch, behindTime;
    float yaw, rootY, strafeSign = 1f, strafeT;
    bool roared, hitDone, caught, threw;
    Vector3 moveVel, leapFrom, leapTo, lungeDir;
    float lungeDist;
    Atk lastAtk, lastAtk2;
    float headYaw, headPitchLook, tabardFA, tabardFV, tabardBA, tabardBV;
    KnightWave wave;

    class Foot
    {
        public Transform t;
        public Vector3 home, planted, from, to;
        public float stepT = 1f;
        public bool stepping;
    }
    Foot fR, fL;

    // ================================================================== cycle de vie

    void Start()
    {
        gm = GameManager.I;
        if (string.IsNullOrEmpty(bossName) || bossName == "BOSS") bossName = "SIRE AUBRAN, LE CŒUR-HORLOGE";
        yaw = transform.eulerAngles.y;
        cur = target = KneelPose(true);
        fR = new Foot { t = footR, home = footHomeR };
        fL = new Foot { t = footL, home = footHomeL };
        fR.planted = GroundAt(transform.TransformPoint(fR.home));
        fL.planted = GroundAt(transform.TransformPoint(fL.home));
        core.gameObject.SetActive(true);
        core.MoveTo(socketValve, Vector3.zero, 0.01f, false);
        if (pulse) { pulse.bpm = 38f; pulse.glow = 0.35f; }
        ApplyPose(1f);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        Vector3 prevPos = transform.position;

        Vector3 pp = gm.player.transform.position;
        Vector3 toP = Flat(pp - transform.position);
        float dist = toP.magnitude;
        float angle = Vector3.SignedAngle(transform.forward, toP, Vector3.up);
        behindTime = (Mathf.Abs(angle) > 110f && dist < 3.5f) ? behindTime + dt : Mathf.Max(0f, behindTime - dt * 2f);
        flinch = Mathf.Max(0f, flinch - dt * 5f);
        modeT += dt;

        if (mode != Mode.Stagger && mode != Mode.Dead && mode != Mode.Finisher && Time.time - lastPostureGain > postureDecayDelay)
            posture = Mathf.Max(0f, posture - postureDecay * dt);

        target = IdlePose();
        switch (mode)
        {
            case Mode.Dormant:
                target = KneelPose(true);
                if (gm.Playing && aiEnabled && (dist < wakeDistance || gm.runTime > 12f)) SetMode(Mode.Intro);
                break;
            case Mode.Intro: UpdateIntro(toP, dt); break;
            case Mode.Idle: UpdateIdle(toP, dist, angle, dt); break;
            case Mode.Attack: UpdateAttack(toP, dt); break;
            case Mode.Stagger: UpdateStagger(); break;
            case Mode.Recoil: UpdateRecoil(dt); break;
            case Mode.Finisher: target = finisherPose; break;
            case Mode.Dead: UpdateDead(); break;
        }

        Vector3 p = transform.position;
        p.x = Mathf.Clamp(p.x, -arenaHalf, arenaHalf);
        p.z = Mathf.Clamp(p.z, -arenaHalf, arenaHalf);
        p.y = rootY;
        transform.position = p;
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        moveVel = (transform.position - prevPos) / dt;

        UpdateHeadLook(toP, dt);
        ApplyPose(dt);
        UpdateFeet(dt);
        UpdateCloth(dt);
        UpdatePulse(dt);
    }

    void SetMode(Mode m)
    {
        mode = m;
        modeT = 0f;
        snap = cur;
    }

    // ================================================================== modes

    void UpdateIntro(Vector3 toP, float dt)
    {
        // Il se relève lentement, arrache son épée du sol, puis son cœur s'emballe.
        float rise = Mathf.SmoothStep(0f, 1f, (modeT - 0.2f) / 1.6f);
        float roar = Mathf.SmoothStep(0f, 1f, (modeT - 1.8f) / 0.35f) * (1f - Mathf.SmoothStep(0f, 1f, (modeT - 3.3f) / 0.6f));
        if (modeT > 1.2f) TurnToward(toP, 90f * dt);
        target = KPose.Lerp(KPose.Lerp(KneelPose(true), IdlePose(), rise), RoarPose(), roar);
        if (!roared && modeT > 2.0f)
        {
            roared = true;
            SoundBank.PlayAt("roar", head.position, 0.9f, 1.45f, 0.6f);
            ShakeByDistance(head.position, 0.3f);
            if (pulse) pulse.Surge(1.5f);
            Burst(heartBone.position, false);
            gm.hud.ShowBoss();
            gm.hud.PhaseMessage(bossName, "Une valve bat dans son dos, au rythme de son cœur. Parez pour briser sa posture, ou passez derrière lui.");
        }
        if (pulse) pulse.glow = Mathf.Lerp(0.35f, 1f, rise);
        if (modeT > 4f) { SetMode(Mode.Idle); cooldownLeft = 0.6f; }
    }

    void UpdateIdle(Vector3 toP, float dist, float angle, float dt)
    {
        if (!aiEnabled) return;
        bool playerAlive = gm.playerCombat.cstate != PlayerCombat.CState.Dead;
        int pi = phase - 1;
        TurnToward(toP, turnSpeed[pi] * dt);

        if (playerAlive)
        {
            Vector3 dir = Vector3.zero;
            float speed = walkSpeed[pi];
            if (dist > 3.2f) dir = toP.normalized;
            if (dist > 2.6f && dist < 6f)
            {
                // tourne autour du joueur, comme un escrimeur qui cherche l'ouverture
                strafeT -= dt;
                if (strafeT <= 0f) { strafeT = Random.Range(1.2f, 2.6f); strafeSign = Random.value < 0.5f ? -1f : 1f; }
                Vector3 side = Vector3.Cross(Vector3.up, toP.normalized) * strafeSign;
                dir = (dir * 0.5f + side).normalized;
                speed *= 0.55f;
            }
            if (dist > 14f) speed *= 1.35f;
            if (dir.sqrMagnitude > 0.01f) transform.position += Steer(dir, 1.5f) * speed * dt;
        }

        cooldownLeft -= dt;
        if (cooldownLeft <= 0f && playerAlive && gm.Playing) ChooseAttack(dist, angle);
    }

    void ChooseAttack(float dist, float angle)
    {
        float feetY = gm.player.transform.position.y;
        Atk a = Atk.None;
        float r = Random.value;
        if (behindTime > 0.8f) a = phase >= 2 ? Atk.Nova : Atk.Backstep;
        else if (dist < 1.9f) a = r < 0.45f ? Atk.Kick : (r < 0.7f && phase >= 2 ? Atk.Nova : Atk.Backstep);
        else if (dist < 3.4f && Mathf.Abs(angle) < 70f)
        {
            float wS = 4f, wC = 3f, wN = phase >= 2 ? 1.2f : 0f, wG = phase >= 3 ? 2f : 0f;
            if (lastAtk == Atk.Slash && lastAtk2 == Atk.Slash) wS = 0f;
            if (lastAtk == Atk.Combo) wC *= 0.4f;
            if (feetY > 1.5f) { wS += 2f; wG = 0f; }
            float k = Random.value * (wS + wC + wN + wG);
            a = k < wS ? Atk.Slash : k < wS + wC ? Atk.Combo : k < wS + wC + wN ? Atk.Nova : Atk.Grab;
        }
        else if (dist < 9f && Mathf.Abs(angle) < 45f)
        {
            if (phase >= 3 && r < 0.3f) a = Atk.Wave;
            else if (r < 0.55f) a = Atk.Thrust;
            else if (dist > 5.5f) a = Atk.Leap;
        }
        else if (dist < 14f && Mathf.Abs(angle) < 45f)
        {
            if (phase >= 3 && r < 0.4f) a = Atk.Wave;
            else if (r < 0.65f) a = Atk.Leap;
        }

        if (a == Atk.None) { cooldownLeft = 0.25f; return; }
        StartAttack(a);
    }

    public void StartAttack(Atk a)
    {
        SetMode(Mode.Attack);
        atk = a;
        atkT = atkPrevT = 0f;
        hitDone = caught = threw = false;
        lastAtk2 = lastAtk;
        lastAtk = a;
        lungeDist = 0f;
    }

    void UpdateAttack(Vector3 toP, float dt)
    {
        float tp = tempo[phase - 1];
        atkPrevT = atkT;
        atkT += dt * tp;
        if (Tracking()) TurnToward(toP, turnSpeed[phase - 1] * 0.6f * dt);
        target = AttackPose(atkT);
        AttackMotion(dt, tp);
        AttackEvents(tp);
        if (mode == Mode.Attack && atkT >= Duration(atk))
        {
            rootY = 0f;
            SetMode(Mode.Idle);
            Vector2 cd = cooldown[phase - 1];
            cooldownLeft = Random.Range(cd.x, cd.y);
            if (atk == Atk.Backstep) cooldownLeft = 0.15f;
            if (caught) ReleasePlayer(false);
            atk = Atk.None;
        }
    }

    void UpdateStagger()
    {
        float k = Mathf.SmoothStep(0f, 1f, modeT / 0.45f);
        float rise = Mathf.SmoothStep(0f, 1f, (modeT - (staggerDuration - 1f)) / 1f);
        target = KPose.Lerp(KPose.Lerp(snap, StaggerPose(), k), IdlePose(), rise);
        if (modeT >= staggerDuration)
        {
            posture = 0f;
            core.MoveTo(CurrentSocket(), Vector3.zero, 0.6f, false);
            SetMode(Mode.Idle);
            cooldownLeft = 0.5f;
        }
    }

    void UpdateRecoil(float dt)
    {
        float k = Mathf.SmoothStep(0f, 1f, modeT / 0.35f);
        float back = Mathf.SmoothStep(0f, 1f, (modeT - 2.0f) / 0.9f);
        target = KPose.Lerp(KPose.Lerp(snap, RoarPose(), k), IdlePose(), back);
        if (modeT > 0.4f && modeT < 2.0f) target.torsoRoll += Mathf.Sin(modeT * 47f) * 2f;
        if (modeT < 0.5f) transform.position -= transform.forward * 3f * dt;

        if (!roared && modeT > 0.4f)
        {
            roared = true;
            SoundBank.PlayAt("roar", head.position, 1f, phase == 3 ? 1.25f : 1.35f, 0.6f);
            SoundBank.PlayAt("break", heartBone.position, 0.9f, 1.2f, 0.5f);
            ShakeByDistance(transform.position, 0.5f);
            BreakCage(phase == 2 ? 2 : cageBars.Length);
            Burst(heartBone.position, false);
            Nova(4.5f, false);
            if (pulse) { pulse.Surge(2f); pulse.bpm = phase == 2 ? 62f : 92f; pulse.rune = phase >= 2 ? 1f : 0f; }
            string hint = phase == 2
                ? "L'énergie remonte vers sa gorge. Frappez-la en sautant, ou brisez sa posture."
                : "Son cœur est à nu. Approchez-vous et arrachez-le avec votre main.";
            gm.hud.PhaseMessage("PHASE " + phase, hint);
        }
        if (modeT > 0.8f && core && !core.gameObject.activeSelf)
        {
            core.gameObject.SetActive(true);
            core.transform.position = heartBone.position;
            core.MoveTo(CurrentSocket(), Vector3.zero, 0.9f, false);
        }
        if (modeT > 3.0f) { SetMode(Mode.Idle); cooldownLeft = 0.4f; }
    }

    void UpdateDead()
    {
        float k = Mathf.SmoothStep(0f, 1f, modeT / 1.6f);
        KPose dead = KneelPose(true);
        dead.torsoPitch = 42f; dead.headPitch = 38f; dead.hipsY = -0.62f;
        target = KPose.Lerp(snap, dead, k);
        if (pulse) { pulse.glow = Mathf.Max(0f, pulse.glow - Time.deltaTime * 0.6f); pulse.rune = pulse.glow; }
        if (modeT > 5.5f && gm.state == GameState.Playing) gm.OnBossDefeated();
    }

    // ================================================================== événements externes

    public override void OnParried(float amount)
    {
        flinch = 1f;
        Vector3 p = ClosestOnWeapon(gm.player.cameraHolder.position);
        gm.fx.Sparks(p, Vector3.up, 30, 10f, false, 0.06f);
        AddPosture(amount);
    }

    public override void OnBlocked() { AddPosture(4f); }

    public override void OnSwordHit(float amount)
    {
        if (mode == Mode.Stagger || mode == Mode.Recoil || mode == Mode.Dead || mode == Mode.Finisher) return;
        flinch = Mathf.Max(flinch, 0.35f);
        AddPosture(amount);
    }

    void AddPosture(float a)
    {
        if (mode == Mode.Stagger || mode == Mode.Recoil || mode == Mode.Dead || mode == Mode.Dormant || mode == Mode.Finisher) return;
        posture += a;
        lastPostureGain = Time.time;
        if (posture >= maxPosture) StartStagger();
    }

    void StartStagger()
    {
        posture = maxPosture;
        if (caught) ReleasePlayer(false);
        atk = Atk.None;
        rootY = 0f;
        SetMode(Mode.Stagger);
        gm.hud.ClearWarnings();
        gm.hud.BreakText();
        SoundBank.Play2D("break", 1f);
        gm.SlowMo(0.35f, 0.45f);
        gm.fx.Sparks(torso.position + transform.forward * 0.4f, transform.forward, 40, 10f, true, 0.06f);
        ShakeByDistance(transform.position, 0.4f);
        core.MoveTo(socketHeart, Vector3.zero, 0.5f, false);
    }

    public override void OnExecutionStart()
    {
        gm.hud.ClearWarnings();
        if (caught) ReleasePlayer(false);
        atk = Atk.None;
        rootY = 0f;
        SetMode(Mode.Finisher); // figé dans sa pose jusqu'à OnCoreDestroyed
        finisherPose = cur;
        flinch = 1f;
    }

    public override void OnCoreDestroyed()
    {
        atk = Atk.None;
        core.gameObject.SetActive(false);
        roared = false;
        if (phase >= 3)
        {
            SetMode(Mode.Dead);
            gm.hud.HideBoss();
            return;
        }
        phase++;
        posture = 0f;
        SetMode(Mode.Recoil);
    }

    // ---- coup de grâce à mains nues (appelé par HeartFinisher)

    KPose finisherPose;

    public void FinisherBegin()
    {
        gm.hud.ClearWarnings();
        if (caught) ReleasePlayer(false);
        atk = Atk.None;
        rootY = 0f;
        core.gameObject.SetActive(false);
        SetMode(Mode.Finisher);
        finisherPose = cur;
        finisherPose.footW = 0f;
    }

    /// <summary>0 = la main entre dans la poitrine, 1 = le cœur est arraché, 2 = il tend la main vers son cœur.</summary>
    public void FinisherStage(int stage)
    {
        KPose p = cur;
        if (stage == 0)
        {
            p.torsoPitch = -16f; p.headPitch = -32f; p.hipsY = cur.hipsY - 0.04f;
            p.handR = new Vector3(0.6f, 1.05f, 0.25f); p.weaponDir = new Vector3(0.5f, -0.8f, 0.3f); p.twoHand = 0f;
            p.handL = new Vector3(-0.25f, 1.55f, 0.55f);
            if (pulse) { pulse.bpm = 150f; pulse.Surge(3f); }
        }
        else if (stage == 1)
        {
            p.torsoPitch = 26f; p.headPitch = 10f; p.hipsY = -0.25f; p.hipsZ = 0.12f;
            p.handL = new Vector3(-0.15f, 1.5f, 0.85f);
            p.handR = new Vector3(0.55f, 0.8f, 0.35f); p.weaponDir = new Vector3(0.4f, -0.9f, 0.2f);
            if (pulse) { pulse.glow = 0.25f; pulse.rune = 0f; pulse.bpm = 30f; }
        }
        else
        {
            p.torsoPitch = 18f; p.headPitch = -8f;
            p.handL = new Vector3(-0.05f, 1.62f, 0.95f);
        }
        finisherPose = p;
        flinch = 1f;
    }

    /// <summary>Le cœur quitte la poitrine : il n'appartient plus au chevalier.</summary>
    public Transform DetachHeart()
    {
        heartMesh.SetParent(null, true);
        return heartMesh;
    }

    // ---- aides de debug
    public override void ForceStagger() { posture = maxPosture; StartStagger(); }
    public override void ForcePhase(int p)
    {
        phase = Mathf.Clamp(p, 1, 3);
        BreakCage(phase == 1 ? 0 : phase == 2 ? 2 : cageBars.Length);
        if (pulse) { pulse.rune = phase >= 2 ? 1f : 0f; pulse.bpm = phase == 1 ? 46f : phase == 2 ? 62f : 92f; pulse.glow = 1f; }
        core.gameObject.SetActive(true);
        core.MoveTo(CurrentSocket(), Vector3.zero, 0.01f, false);
    }
    public void ForceIdle() { rootY = 0f; atk = Atk.None; SetMode(Mode.Idle); cooldownLeft = 999f; }
    /// <summary>Rend la main à l'IA après un ForceIdle (premier coup après un court délai).</summary>
    public void ResumeAI(float delay = 0.8f) { aiEnabled = true; cooldownLeft = delay; }

    // ================================================================== attaques

    float Duration(Atk a)
    {
        switch (a)
        {
            case Atk.Slash: return 2.0f;
            case Atk.Combo: return 3.2f;
            case Atk.Thrust: return 2.2f;
            case Atk.Leap: return 2.7f;
            case Atk.Kick: return 1.25f;
            case Atk.Nova: return 2.5f;
            case Atk.Grab: return caught ? 2.9f : 2.3f;
            case Atk.Wave: return 2.1f;
            case Atk.Backstep: return 0.85f;
        }
        return 1f;
    }

    bool Tracking()
    {
        float t = atkT;
        switch (atk)
        {
            case Atk.Slash: return t < 0.7f;
            case Atk.Combo: return t < 0.6f || (t > 0.95f && t < 1.15f) || (t > 1.5f && t < 2.0f);
            case Atk.Thrust: return t < 0.8f;
            case Atk.Leap: return t < 0.5f;
            case Atk.Kick: return t < 0.35f;
            case Atk.Nova: return t < 0.5f;
            case Atk.Grab: return t < 0.6f;
            case Atk.Wave: return t < 0.75f;
            case Atk.Backstep: return true;
        }
        return false;
    }

    bool Cross(float time) => atkPrevT < time && atkT >= time;

    void AttackEvents(float tp)
    {
        float g = 0.3f * tp; // éclat 0,3 s (temps réel) avant l'impact, comme le Colosse
        switch (atk)
        {
            case Atk.Slash:
                if (Cross(0.05f)) Warn(weaponTip, 0.92f, false, tp);
                if (Cross(0.92f - g)) Glint(false);
                if (Cross(0.8f)) Whoosh();
                if (Cross(0.92f)) HitSector(0f, 75f, 0.2f, 3.4f, 0f, 2.4f, 22f, 20f, false, 4f);
                break;
            case Atk.Combo:
                if (Cross(0.05f)) Warn(weaponTip, 0.78f, false, tp);
                if (Cross(0.78f - g)) Glint(false);
                if (Cross(0.66f)) Whoosh();
                if (Cross(0.78f)) HitSector(0f, 85f, 0.2f, 3.2f, 0.3f, 2.2f, 17f, 14f, false, 3f);
                if (Cross(0.92f)) Warn(weaponTip, 1.30f, false, tp);
                if (Cross(1.30f - g)) Glint(false);
                if (Cross(1.18f)) Whoosh();
                if (Cross(1.30f)) HitSector(0f, 85f, 0.2f, 3.2f, 0.3f, 2.2f, 17f, 14f, false, 3f);
                if (Cross(1.5f)) Warn(weaponTip, 2.30f, false, tp);
                if (Cross(2.30f - g)) Glint(false);
                if (Cross(2.17f)) Whoosh();
                if (Cross(2.30f)) { HitBox(new Vector3(-0.7f, 0f, 0.2f), new Vector3(0.7f, 2.3f, 3.4f), 30f, 24f, false, 6f); GroundFX(weaponTip.position, 1.2f, false); }
                break;
            case Atk.Thrust:
                if (Cross(0.05f)) Warn(weaponTip, 1.05f, true, tp);
                if (Cross(1.05f - g)) Glint(true);
                if (Cross(0.85f))
                {
                    lungeDir = transform.forward;
                    float d = Flat(gm.player.transform.position - transform.position).magnitude;
                    lungeDist = Mathf.Clamp(d - 1.4f, 1.2f, 5.5f);
                    Whoosh();
                }
                if (!hitDone && atkT > 0.95f && atkT < 1.2f)
                {
                    Vector3 lp = transform.InverseTransformPoint(gm.player.transform.position);
                    if (Mathf.Abs(lp.x) < 0.75f && lp.z > -0.2f && lp.z < 3.0f && lp.y < 2.0f && lp.y + gm.player.Height > 0.4f)
                    {
                        hitDone = true;
                        DeliverHit(34f, 0f, true, transform.forward * 11f + Vector3.up * 3f);
                    }
                }
                break;
            case Atk.Leap:
                if (Cross(0.05f)) { Warn(head, 1.3f, true, tp); SoundBank.PlayAt("roar", head.position, 0.6f, 1.6f, 0.6f); }
                if (Cross(0.55f))
                {
                    leapFrom = transform.position;
                    Vector3 to = gm.player.transform.position;
                    Vector3 d = Flat(to - leapFrom);
                    float len = Mathf.Clamp(d.magnitude - 1.1f, 0f, 11f);
                    Vector3 dir = d.sqrMagnitude > 0.01f ? d.normalized : transform.forward;
                    while (len > 0.5f && Physics.CheckSphere(leapFrom + dir * len + Vector3.up * 1.2f, 0.5f, EnvMask, QueryTriggerInteraction.Ignore)) len -= 0.5f;
                    leapTo = leapFrom + dir * len;
                    leapTo.y = 0f;
                    yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                    SoundBank.PlayAt("dodge", transform.position, 1f, 0.5f, 0.7f);
                    gm.fx.Dust(transform.position, 10, 1.2f, 0.5f);
                }
                if (Cross(1.3f - g)) Glint(true);
                if (Cross(1.3f))
                {
                    Vector3 c = transform.TransformPoint(0f, 0f, 1.0f);
                    HitCircleAt(c, 2.9f, 32f, 9f);
                    GroundFX(c, 2.9f, true);
                }
                break;
            case Atk.Kick:
                if (Cross(0.05f)) Warn(footR, 0.55f, false, tp);
                if (Cross(0.55f - g)) Glint(false, footR);
                if (Cross(0.55f)) HitBox(new Vector3(-0.55f, 0f, 0.2f), new Vector3(0.55f, 2.0f, 1.7f), 10f, 12f, false, 10f);
                break;
            case Atk.Nova:
                if (Cross(0.05f)) { Warn(heartBone, 1.35f, true, tp); SoundBank.PlayAt("roar", head.position, 0.7f, 1.6f, 0.6f); }
                if (Cross(0.3f) && pulse) pulse.Surge(1.4f);
                if (Cross(1.35f - g)) Glint(true, heartBone);
                if (Cross(1.35f)) Nova(5.2f, true);
                break;
            case Atk.Grab:
                if (Cross(0.05f)) Warn(lowerL, 0.85f, true, tp);
                if (Cross(0.85f - g)) Glint(true, lowerL);
                if (Cross(0.85f)) TryGrab();
                if (caught)
                {
                    HoldPlayer();
                    if (Cross(1.35f)) { if (pulse) pulse.Surge(2f); SoundBank.PlayAt("hum", heartBone.position, 1f, 1.6f, 0.5f); gm.player.camFX.Shake(0.3f); gm.hud.Hurt(0.6f); }
                    if (Cross(1.9f)) ReleasePlayer(true);
                }
                break;
            case Atk.Wave:
                if (Cross(0.05f)) Warn(weaponTip, 0.95f, true, tp);
                if (Cross(0.95f - g)) Glint(true);
                if (Cross(0.85f)) Whoosh();
                if (Cross(0.95f)) LaunchWave();
                break;
        }
    }

    void AttackMotion(float dt, float tp)
    {
        float t = atkT;
        Vector3 f = transform.forward;
        switch (atk)
        {
            case Atk.Slash: Lunge(f, t, 0.78f, 1.0f, 0.8f, dt, tp); break;
            case Atk.Combo:
                Lunge(f, t, 0.66f, 0.82f, 0.45f, dt, tp);
                Lunge(f, t, 1.18f, 1.34f, 0.4f, dt, tp);
                Lunge(f, t, 2.18f, 2.34f, 0.9f, dt, tp);
                break;
            case Atk.Thrust:
                if (lungeDist > 0f) Lunge(lungeDir, t, 0.88f, 1.12f, lungeDist, dt, tp);
                break;
            case Atk.Leap:
                if (t >= 0.6f && t <= 1.3f)
                {
                    float k = Mathf.Clamp01((t - 0.6f) / 0.7f);
                    Vector3 p = Vector3.Lerp(leapFrom, leapTo, Mathf.SmoothStep(0f, 1f, k));
                    transform.position = new Vector3(p.x, transform.position.y, p.z);
                    rootY = 4f * 2.1f * k * (1f - k);
                }
                else rootY = 0f;
                break;
            case Atk.Grab: Lunge(f, t, 0.7f, 0.88f, 1.2f, dt, tp); break;
            case Atk.Wave: Lunge(f, t, 0.85f, 1.0f, 0.5f, dt, tp); break;
            case Atk.Backstep:
            {
                float v = Mathf.Sin(Mathf.Clamp01((t - 0.1f) / 0.5f) * Mathf.PI) * 6.5f;
                Vector3 back = -f;
                if (!Physics.SphereCast(transform.position + Vector3.up * 1.2f, 0.45f, back, out _, 1.2f, EnvMask, QueryTriggerInteraction.Ignore))
                    transform.position += back * v * dt * tp;
                break;
            }
        }
    }

    void Lunge(Vector3 dir, float t, float a, float b, float distance, float dt, float tp)
    {
        if (t < a || t > b) return;
        float speed = distance / (b - a) * Mathf.PI * 0.5f * Mathf.Sin((t - a) / (b - a) * Mathf.PI);
        if (Physics.SphereCast(transform.position + Vector3.up * 1.2f, 0.45f, dir, out _, 0.9f, EnvMask, QueryTriggerInteraction.Ignore)) return;
        // pas de recouvrement avec le joueur : il s'arrête au contact
        Vector3 toP = Flat(gm.player.transform.position - transform.position);
        if (toP.magnitude < 1.0f && Vector3.Dot(toP, dir) > 0f) return;
        transform.position += dir * speed * dt * tp;
    }

    // ---- empoignade (phase 3)

    void TryGrab()
    {
        if (motorDodging()) return;
        Vector3 lp = transform.InverseTransformPoint(gm.player.transform.position);
        var pc = gm.playerCombat;
        if (pc.cstate == PlayerCombat.CState.Dead || pc.cstate == PlayerCombat.CState.Execute) return;
        if (Mathf.Abs(lp.x) < 0.7f && lp.z > 0.2f && lp.z < 2.0f && lp.y < 1.2f && lp.y > -0.5f)
        {
            caught = true;
            gm.player.BeginLock();
            gm.hud.ClearWarnings();
            SoundBank.Play2D("block", 1f, 0.6f);
            gm.Hitstop(0.08f);
            gm.player.camFX.Shake(0.4f);
        }
    }

    bool motorDodging()
    {
        if (gm.player.Invulnerable) { SoundBank.Play2D("dodge", 0.9f); gm.hud.DodgeFlash(); return true; }
        return false;
    }

    void HoldPlayer()
    {
        // le joueur est soulevé à bout de bras, face au cœur
        Vector3 hand = lowerL.position + lowerL.forward * lowerLen;
        Vector3 want = hand - Vector3.up * 1.5f + transform.forward * 0.15f;
        Vector3 p = Vector3.Lerp(gm.player.transform.position, want, 1f - Mathf.Exp(-12f * Time.deltaTime));
        gm.player.transform.position = p;
        gm.player.LookToward(heartBone.position, 6f, Time.deltaTime);
    }

    void ReleasePlayer(bool hurt)
    {
        if (!caught) return;
        caught = false;
        if (threw) return;
        threw = true;
        gm.player.EndLock(Vector3.zero);
        if (hurt)
        {
            var hit = new AttackHit
            {
                damage = 34f, posture = 0f, perilous = true,
                source = hips.position,
                knockback = transform.forward * 13f + Vector3.up * 6f,
            };
            gm.playerCombat.ReceiveAttack(hit);
            Burst(heartBone.position + transform.forward * 0.5f, false);
        }
    }

    // ---- onde et vague d'énergie

    void Nova(float radius, bool damage)
    {
        Vector3 c = transform.position + Vector3.up * 0.1f;
        BlueRing(c, radius, 0.45f);
        gm.fx.Flash(heartBone.position, new Color(0.35f, 0.65f, 1f), 8f, 14f, 0.5f);
        SoundBank.PlayAt("impact", c, 1f, 1.25f, 0.6f);
        ShakeByDistance(c, 0.45f);
        Vector3 pp = gm.player.transform.position;
        Vector3 d = Flat(pp - transform.position);
        if (damage && d.magnitude < radius && pp.y < 3.2f)
            DeliverHit(28f, 0f, true, d.normalized * 12f + Vector3.up * 5f);
        else if (!damage && d.magnitude < radius)
            gm.player.AddImpulse(d.normalized * 10f + Vector3.up * 4f);
    }

    void LaunchWave()
    {
        if (!wave) wave = KnightWave.Create(fxAdditive);
        wave.Launch(this, transform.position + transform.forward * 1.2f, transform.forward, 15f, 1.5f);
        SoundBank.PlayAt("impact", weaponTip.position, 0.9f, 1.4f, 0.6f);
        gm.fx.Flash(weaponTip.position, new Color(0.35f, 0.65f, 1f), 5f, 8f, 0.3f);
    }

    /// <summary>Appelé par la vague quand elle traverse le joueur.</summary>
    public void WaveHit(Vector3 dir)
    {
        DeliverHit(24f, 0f, true, dir * 9f + Vector3.up * 4f);
    }

    void BlueRing(Vector3 c, float radius, float duration)
    {
        KnightWave.Ring(fxAdditive, c, radius, duration);
    }

    void BreakCage(int count)
    {
        if (cageBars == null) return;
        int broken = 0;
        foreach (var b in cageBars)
        {
            if (!b) continue;
            if (broken >= count) { b.gameObject.SetActive(true); continue; }
            broken++;
            if (!b.gameObject.activeSelf) continue;
            if (Application.isPlaying && gm != null && mode != Mode.Dormant)
                gm.fx.Debris(b.position, 4, 5f, 0.05f);
            b.gameObject.SetActive(false);
        }
    }

    void Burst(Vector3 pos, bool big)
    {
        PetalBurst.Spawn(pos, petalMat, flakeMat, haloMat, big ? 1f : 0.25f);
    }

    // ================================================================== poses (repère racine)

    static float S(float t, float a, float b) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - a) / (b - a)));
    static float L(float t, float a, float b) => Mathf.Clamp01((t - a) / (b - a));

    KPose IdlePose()
    {
        float tt = Time.time;
        float b = Mathf.Sin(tt * 1.6f);
        float walk = Mathf.Clamp01(Flat(moveVel).magnitude / 2.5f);
        float sway = Mathf.Sin(tt * 4.2f) * walk;
        var p = new KPose
        {
            hipsY = -0.07f + b * 0.008f - walk * 0.03f,
            torsoPitch = 9f + b * 1.0f + walk * 5f,
            torsoYaw = -12f + sway * 4f,
            torsoRoll = sway * 2f,
            headPitch = 4f,
            handR = new Vector3(0.33f, 1.06f + b * 0.01f, 0.30f),
            weaponDir = new Vector3(-0.3f, -0.42f, 1f),
            handL = new Vector3(-0.33f, 1.12f, 0.12f - sway * 0.08f),
        };
        if (phase >= 3)
        {
            // phase 3 : plus voûté, plus nerveux, l'épée traîne
            p.torsoPitch += 6f;
            p.torsoRoll += Mathf.Sin(tt * 11f) * 0.8f;
            p.handR = new Vector3(0.4f, 0.98f, 0.12f);
            p.weaponDir = new Vector3(0.15f, -0.55f, 1f);
            p.handL = new Vector3(-0.38f, 1.25f, 0.35f);
        }
        return p;
    }

    KPose RoarPose()
    {
        return new KPose
        {
            hipsY = -0.14f, torsoPitch = -20f, headPitch = -28f,
            handR = new Vector3(0.66f, 1.5f, 0.1f), weaponDir = new Vector3(0.5f, -0.7f, 0.3f),
            handL = new Vector3(-0.66f, 1.58f, 0.15f),
        };
    }

    KPose KneelPose(bool planted)
    {
        var p = new KPose
        {
            hipsY = -0.55f, hipsZ = -0.05f, torsoPitch = 24f, headPitch = 22f,
            footR = new Vector3(0.18f, ankleHeight, 0.34f), footL = new Vector3(-0.17f, ankleHeight, -0.46f), footW = 1f,
        };
        if (planted)
        {
            p.handR = new Vector3(0.04f, 1.18f, 0.55f); p.weaponDir = new Vector3(0f, -1f, 0.08f);
            p.handL = new Vector3(-0.06f, 1.24f, 0.52f);
        }
        else
        {
            p.handR = new Vector3(0.5f, 0.62f, 0.32f); p.weaponDir = new Vector3(0.6f, -0.55f, 0.55f);
            p.handL = new Vector3(-0.34f, 0.28f, 0.42f);
        }
        return p;
    }

    KPose StaggerPose()
    {
        var p = KneelPose(false);
        p.torsoPitch = 30f;
        p.headPitch = 28f;
        return p;
    }

    // clés : (temps, pose, accélère vers la clé ?)
    struct Key { public float t; public KPose p; public bool snap; public Key(float t, KPose p, bool snap = false) { this.t = t; this.p = p; this.snap = snap; } }

    static readonly KPose IDLE = new KPose { idle = true };

    KPose Track(float t, Key[] keys)
    {
        KPose idle = IdlePose();
        if (t <= keys[0].t) return keys[0].p.idle ? idle : keys[0].p;
        for (int i = 0; i < keys.Length - 1; i++)
        {
            var a = keys[i]; var b = keys[i + 1];
            if (t > b.t) continue;
            KPose pa = a.p.idle ? idle : a.p, pb = b.p.idle ? idle : b.p;
            float k = L(t, a.t, b.t);
            k = b.snap ? k * k * (1.6f - 0.6f * k) : k * k * (3f - 2f * k);
            return KPose.Lerp(pa, pb, k);
        }
        var last = keys[keys.Length - 1].p;
        return last.idle ? idle : last;
    }

    static KPose P(float hipsY, float hipsZ, float pitch, float yaw, float headPitch, Vector3 handR, Vector3 wd, float twoHand, Vector3 handL = default)
    {
        return new KPose
        {
            hipsY = hipsY, hipsZ = hipsZ, torsoPitch = pitch, torsoYaw = yaw, headPitch = headPitch,
            handR = handR, weaponDir = wd, twoHand = twoHand,
            handL = handL == default ? new Vector3(-0.34f, 1.15f, 0.1f) : handL,
        };
    }

    static KPose Feet(KPose p, Vector3 r, Vector3 l, float w) { p.footR = r; p.footL = l; p.footW = w; return p; }

    Key[] kSlash, kCombo, kThrust, kLeap, kKick, kNova, kGrab, kGrabHold, kWave, kBack;

    void BuildKeys()
    {
        var slashWind = P(-0.06f, 0f, -4f, -38f, 0f, new Vector3(0.42f, 2.05f, -0.12f), new Vector3(0.25f, 0.55f, -0.8f), 1f);
        var slashWind2 = slashWind; slashWind2.handR.y += 0.05f; slashWind2.torsoYaw -= 4f;
        var slashMid = P(-0.15f, 0.08f, 12f, -5f, 6f, new Vector3(0.18f, 1.55f, 0.72f), new Vector3(-0.3f, 0.1f, 1f), 1f);
        var slashEnd = P(-0.22f, 0.12f, 24f, 28f, 12f, new Vector3(-0.3f, 0.92f, 0.58f), new Vector3(-0.55f, -0.6f, 0.6f), 1f);
        kSlash = new[] { new Key(0f, IDLE), new Key(0.7f, slashWind), new Key(0.8f, slashWind2), new Key(0.92f, slashMid, true), new Key(1.02f, slashEnd), new Key(1.35f, slashEnd), new Key(2.0f, IDLE) };

        var hWindR = P(-0.1f, 0f, 6f, -45f, 2f, new Vector3(0.55f, 1.45f, -0.15f), new Vector3(0.85f, 0.1f, -0.5f), 1f);
        var hMid = P(-0.14f, 0.05f, 10f, 0f, 6f, new Vector3(0.0f, 1.35f, 0.65f), new Vector3(0f, -0.05f, 1f), 1f);
        var hEndL = P(-0.14f, 0.05f, 10f, 45f, 6f, new Vector3(-0.55f, 1.3f, 0.2f), new Vector3(-0.9f, -0.1f, -0.3f), 1f);
        var hWindL = P(-0.1f, 0f, 6f, 40f, 4f, new Vector3(-0.45f, 1.55f, 0.0f), new Vector3(-0.85f, 0.15f, -0.4f), 0f, new Vector3(-0.35f, 1.1f, -0.1f));
        var hMid2 = P(-0.14f, 0.05f, 10f, 0f, 6f, new Vector3(0.1f, 1.4f, 0.7f), new Vector3(0.05f, 0f, 1f), 0f, new Vector3(-0.45f, 1.2f, -0.05f));
        var hEndR = P(-0.12f, 0.05f, 8f, -40f, 6f, new Vector3(0.6f, 1.35f, 0.15f), new Vector3(0.9f, -0.05f, -0.35f), 0f, new Vector3(-0.45f, 1.25f, 0.1f));
        var over = P(0f, -0.05f, -10f, -6f, -5f, new Vector3(0.12f, 2.25f, -0.05f), new Vector3(0.05f, 0.45f, -0.9f), 1f);
        var over2 = over; over2.handR.y += 0.04f; over2.torsoPitch -= 3f;
        var overHit = P(-0.25f, 0.15f, 30f, 0f, 16f, new Vector3(0.05f, 0.8f, 0.8f), new Vector3(0f, -0.62f, 0.8f), 1f);
        kCombo = new[] { new Key(0f, IDLE), new Key(0.62f, hWindR), new Key(0.78f, hMid, true), new Key(0.9f, hEndL), new Key(1.15f, hWindL), new Key(1.30f, hMid2, true),
                         new Key(1.42f, hEndR), new Key(1.75f, over), new Key(2.15f, over2), new Key(2.30f, overHit, true), new Key(2.6f, overHit), new Key(3.2f, IDLE) };

        var thWind = P(-0.25f, -0.1f, 10f, -42f, 5f, new Vector3(0.36f, 1.22f, -0.35f), new Vector3(-0.05f, 0.05f, 1f), 1f);
        var thHit = P(-0.3f, 0.2f, 18f, 12f, 8f, new Vector3(0.08f, 1.42f, 1.0f), new Vector3(0f, 0f, 1f), 1f);
        kThrust = new[] { new Key(0f, IDLE), new Key(0.85f, thWind), new Key(1.08f, thHit, true), new Key(1.45f, thHit), new Key(2.2f, IDLE) };

        var crouch = Feet(P(-0.38f, 0f, 25f, 0f, -10f, new Vector3(0.15f, 2.1f, -0.2f), new Vector3(0f, 0.3f, -0.95f), 1f), new Vector3(0.18f, ankleHeight, 0.05f), new Vector3(-0.18f, ankleHeight, -0.05f), 0.6f);
        var air = Feet(P(0f, 0f, -15f, 0f, -5f, new Vector3(0.1f, 2.35f, 0.0f), new Vector3(0f, 0.6f, -0.8f), 1f), new Vector3(0.17f, 0.45f, 0.15f), new Vector3(-0.17f, 0.35f, -0.2f), 1f);
        var land = Feet(P(-0.45f, 0.05f, 35f, 0f, 20f, new Vector3(0.05f, 0.85f, 0.75f), new Vector3(0f, -0.85f, 0.5f), 1f), new Vector3(0.18f, ankleHeight, 0.25f), new Vector3(-0.18f, ankleHeight, -0.2f), 1f);
        kLeap = new[] { new Key(0f, IDLE), new Key(0.5f, crouch), new Key(0.75f, air), new Key(1.12f, air), new Key(1.3f, land, true), new Key(1.8f, land), new Key(2.7f, IDLE) };

        var kickWind = Feet(P(-0.02f, -0.05f, -8f, -10f, 4f, new Vector3(0.45f, 1.25f, -0.1f), new Vector3(0.3f, -0.5f, 0.8f), 0f, new Vector3(-0.4f, 1.35f, 0.0f)),
                            new Vector3(0.17f, 0.55f, 0.05f), new Vector3(-0.17f, ankleHeight, 0.05f), 1f);
        var kickHit = Feet(P(-0.04f, -0.1f, -15f, -5f, 6f, new Vector3(0.45f, 1.2f, -0.15f), new Vector3(0.3f, -0.5f, 0.8f), 0f, new Vector3(-0.45f, 1.4f, -0.05f)),
                           new Vector3(0.12f, 0.65f, 0.85f), new Vector3(-0.17f, ankleHeight, 0.05f), 1f);
        kKick = new[] { new Key(0f, IDLE), new Key(0.42f, kickWind), new Key(0.55f, kickHit, true), new Key(0.75f, kickHit), new Key(1.25f, IDLE) };

        var novaCharge = P(-0.3f, 0f, -28f, 0f, -30f, new Vector3(0.7f, 1.4f, -0.2f), new Vector3(0.6f, -0.6f, -0.3f), 0f, new Vector3(-0.7f, 1.45f, -0.2f));
        var novaHit = P(-0.35f, 0.05f, 20f, 0f, 15f, new Vector3(0.6f, 1.0f, 0.4f), new Vector3(0.5f, -0.8f, 0.3f), 0f, new Vector3(-0.6f, 0.9f, 0.4f));
        kNova = new[] { new Key(0f, IDLE), new Key(1.1f, novaCharge), new Key(1.35f, novaHit, true), new Key(1.8f, novaHit), new Key(2.5f, IDLE) };

        var grabWind = P(-0.15f, -0.05f, 10f, -30f, 4f, new Vector3(0.4f, 1.1f, 0.1f), new Vector3(0.4f, -0.5f, 0.7f), 0f, new Vector3(-0.55f, 1.5f, -0.3f));
        var grabReach = P(-0.18f, 0.2f, 18f, 25f, 8f, new Vector3(0.45f, 1.05f, 0.1f), new Vector3(0.4f, -0.5f, 0.7f), 0f, new Vector3(-0.05f, 1.55f, 0.95f));
        var grabLift = P(-0.1f, 0.1f, -5f, 20f, -10f, new Vector3(0.5f, 1.05f, 0.05f), new Vector3(0.4f, -0.6f, 0.6f), 0f, new Vector3(-0.05f, 1.85f, 0.7f));
        kGrab = new[] { new Key(0f, IDLE), new Key(0.65f, grabWind), new Key(0.85f, grabReach, true), new Key(1.3f, grabReach), new Key(2.3f, IDLE) };
        kGrabHold = new[] { new Key(0f, IDLE), new Key(0.65f, grabWind), new Key(0.85f, grabReach, true), new Key(1.2f, grabLift), new Key(1.85f, grabLift), new Key(1.95f, grabReach, true), new Key(2.9f, IDLE) };

        var wWind = P(-0.2f, 0f, 8f, -50f, 4f, new Vector3(0.55f, 1.0f, -0.2f), new Vector3(0.8f, -0.3f, -0.5f), 1f);
        var wMid = P(-0.28f, 0.1f, 18f, 0f, 10f, new Vector3(0.0f, 0.9f, 0.7f), new Vector3(0f, -0.25f, 1f), 1f);
        var wEnd = P(-0.28f, 0.1f, 18f, 45f, 10f, new Vector3(-0.55f, 0.95f, 0.2f), new Vector3(-0.9f, -0.2f, -0.3f), 1f);
        kWave = new[] { new Key(0f, IDLE), new Key(0.7f, wWind), new Key(0.95f, wMid, true), new Key(1.05f, wEnd), new Key(1.5f, wEnd), new Key(2.1f, IDLE) };

        var hop = P(-0.12f, -0.1f, 2f, -12f, 4f, new Vector3(0.38f, 1.2f, 0.15f), new Vector3(-0.2f, -0.3f, 1f), 0f);
        kBack = new[] { new Key(0f, IDLE), new Key(0.25f, hop), new Key(0.85f, IDLE) };
    }

    KPose AttackPose(float t)
    {
        if (kSlash == null) BuildKeys();
        switch (atk)
        {
            case Atk.Slash: return Track(t, kSlash);
            case Atk.Combo: return Track(t, kCombo);
            case Atk.Thrust: return Track(t, kThrust);
            case Atk.Leap: return Track(t, kLeap);
            case Atk.Kick: return Track(t, kKick);
            case Atk.Nova: return Track(t, kNova);
            case Atk.Grab: return Track(t, caught ? kGrabHold : kGrab);
            case Atk.Wave: return Track(t, kWave);
            case Atk.Backstep: return Track(t, kBack);
        }
        return IdlePose();
    }

    // ================================================================== zones de coup (repère racine, sol à y = 0)

    void HitSector(float centerDeg, float halfDeg, float rMin, float rMax, float yMin, float yMax, float dmg, float post, bool perilous, float knock)
    {
        Vector3 pp = gm.player.transform.position;
        Vector3 lp = transform.InverseTransformPoint(pp);
        float r = new Vector2(lp.x, lp.z).magnitude;
        float a = Mathf.Atan2(lp.x, lp.z) * Mathf.Rad2Deg;
        bool inside = r > rMin - 0.3f && r < rMax + 0.3f
                      && Mathf.Abs(Mathf.DeltaAngle(a, centerDeg)) <= halfDeg
                      && lp.y + gm.player.Height > yMin && lp.y < yMax;
        if (!inside) return;
        Vector3 away = Flat(pp - transform.position).normalized;
        DeliverHit(dmg, post, perilous, away * knock + Vector3.up * 2.5f);
    }

    void HitBox(Vector3 min, Vector3 max, float dmg, float post, bool perilous, float knock)
    {
        Vector3 lp = transform.InverseTransformPoint(gm.player.transform.position);
        bool inside = lp.x > min.x - 0.3f && lp.x < max.x + 0.3f && lp.z > min.z - 0.3f && lp.z < max.z + 0.3f
                      && lp.y + gm.player.Height > min.y && lp.y < max.y;
        if (!inside) return;
        DeliverHit(dmg, post, perilous, transform.forward * knock + Vector3.up * 3.5f);
    }

    void HitCircleAt(Vector3 c, float radius, float dmg, float knock)
    {
        Vector3 pp = gm.player.transform.position;
        Vector3 d = Flat(pp - c);
        if (d.magnitude > radius + 0.3f || pp.y > 2.2f) return;
        DeliverHit(dmg, 0f, true, d.normalized * knock + Vector3.up * 4.5f);
    }

    void DeliverHit(float dmg, float post, bool perilous, Vector3 knockback)
    {
        var hit = new AttackHit { damage = dmg, posture = post, perilous = perilous, source = hips.position, knockback = knockback };
        gm.playerCombat.ReceiveAttack(hit);
    }

    void Warn(Transform src, float impactAtkTime, bool perilous, float tp)
    {
        float seconds = (impactAtkTime - atkT) / tp;
        gm.hud.Warn(() => src ? src.position : transform.position, seconds, perilous);
        SoundBank.PlayAt(perilous ? "warn_peril" : "warn", src.position, perilous ? 1f : 0.85f, 1.1f, 0.7f);
    }

    void Glint(bool perilous, Transform at = null)
    {
        Transform t = at ? at : weaponTip;
        gm.fx.Glint(t, Vector3.zero, perilous);
        SoundBank.PlayAt("glint", t.position, 0.9f, perilous ? 0.8f : 1f, 0.4f);
    }

    void Whoosh() { SoundBank.PlayAt("swing", weaponTip.position, 1f, 0.55f, 0.7f); }

    void GroundFX(Vector3 pos, float radius, bool big)
    {
        pos.y = 0.05f;
        gm.fx.Debris(pos, big ? 18 : 8, big ? 8f : 5f, 0.18f);
        gm.fx.Dust(pos, big ? 16 : 6, radius * 0.5f, 0.5f);
        BlueRing(pos, radius, 0.35f);
        gm.fx.Flash(pos + Vector3.up * 0.5f, new Color(0.45f, 0.7f, 1f), big ? 5f : 2.5f, 9f, 0.25f);
        SoundBank.PlayAt("impact", pos, big ? 1f : 0.7f, Random.Range(1.15f, 1.3f), 0.7f);
        ShakeByDistance(pos, big ? 0.45f : 0.2f);
    }

    void ShakeByDistance(Vector3 pos, float amount)
    {
        float d = Vector3.Distance(pos, gm.player.transform.position);
        gm.player.camFX.Shake(amount * Mathf.Clamp01(1f - d / 20f));
    }

    Vector3 ClosestOnWeapon(Vector3 p)
    {
        Vector3 a = weapon.position, b = weaponTip.position;
        Vector3 ab = b - a;
        float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(0.001f, ab.sqrMagnitude));
        return a + ab * t;
    }

    // ================================================================== squelette

    void ApplyPose(float dt)
    {
        float rate = (mode == Mode.Attack || mode == Mode.Recoil) ? 26f : (mode == Mode.Stagger || mode == Mode.Dead || mode == Mode.Finisher ? 10f : 8f);
        cur = KPose.Lerp(cur, target, 1f - Mathf.Exp(-rate * dt));
        KPose p = cur;
        p.torsoPitch -= 8f * flinch;
        p.hipsY += 0.03f * flinch;
        if (mode == Mode.Finisher) p.torsoRoll += Mathf.Sin(Time.unscaledTime * 41f) * 2.5f * flinch;

        hips.localPosition = new Vector3(0f, hipsHeight + p.hipsY, p.hipsZ);
        hips.localRotation = Quaternion.Euler(0f, p.torsoYaw * 0.3f, 0f);
        torso.localRotation = Quaternion.Euler(p.torsoPitch, p.torsoYaw * 0.7f, p.torsoRoll);
        head.localRotation = Quaternion.Euler(p.headPitch + headPitchLook, headYaw, 0f);

        Vector3 wdL = p.weaponDir.sqrMagnitude > 1e-4f ? p.weaponDir.normalized : Vector3.forward;
        Vector3 handLp = Vector3.Lerp(p.handL, p.handR - wdL * 0.17f + new Vector3(-0.02f, 0f, 0f), Mathf.Clamp01(p.twoHand));
        Vector3 hR = transform.TransformPoint(p.handR), hL = transform.TransformPoint(handLp);
        Vector3 right = transform.right;
        SolveLimb(upperR, lowerR, upperLen, lowerLen, hR, upperR.position + transform.TransformDirection(new Vector3(0.5f, -0.4f, -0.6f)), right);
        SolveLimb(upperL, lowerL, upperLen, lowerLen, hL, upperL.position + transform.TransformDirection(new Vector3(-0.5f, -0.4f, -0.6f)), right);

        Vector3 wd = transform.TransformDirection(wdL);
        Vector3 fore = lowerR.forward;
        Vector3 up = fore - wd * Vector3.Dot(fore, wd);
        if (up.sqrMagnitude < 1e-3f) up = transform.up - wd * Vector3.Dot(transform.up, wd);
        weapon.position = lowerR.position + lowerR.forward * lowerLen;
        weapon.rotation = Quaternion.LookRotation(wd, up.normalized);

        SolveLimb(thighR, shinR, thighLen, shinLen, footR.position + Vector3.up * 0.0f, thighR.position + transform.forward * 1.5f + right * 0.15f, right);
        SolveLimb(thighL, shinL, thighLen, shinLen, footL.position, thighL.position + transform.forward * 1.5f - right * 0.15f, right);

        // tassettes : elles suivent la cuisse comme de vraies lames articulées
        if (tassetR) tassetR.localRotation = Quaternion.Euler(-Mathf.Max(0f, ThighSwing(thighR)) * 0.85f, 0f, 0f);
        if (tassetL) tassetL.localRotation = Quaternion.Euler(-Mathf.Max(0f, ThighSwing(thighL)) * 0.85f, 0f, 0f);
    }

    float ThighSwing(Transform thigh)
    {
        Vector3 d = hips.InverseTransformDirection(thigh.forward);
        return Mathf.Atan2(d.z, -d.y) * Mathf.Rad2Deg;
    }

    static void SolveLimb(Transform upper, Transform lower, float a, float b, Vector3 target, Vector3 pole, Vector3 side)
    {
        Vector3 root = upper.position;
        Vector3 d = target - root;
        float c = d.magnitude;
        if (c < 1e-4f) return;
        Vector3 dn = d / c;
        c = Mathf.Clamp(c, Mathf.Abs(a - b) + 0.01f, a + b - 0.001f);
        float cosA = Mathf.Clamp((a * a + c * c - b * b) / (2f * a * c), -1f, 1f);
        float A = Mathf.Acos(cosA) * Mathf.Rad2Deg;
        Vector3 axis = Vector3.Cross(dn, pole - root);
        if (axis.sqrMagnitude < 1e-6f) axis = side;
        axis.Normalize();
        Vector3 upperDir = Quaternion.AngleAxis(A, axis) * dn;
        Vector3 elbow = root + upperDir * a;
        Vector3 lowerDir = (root + dn * c - elbow).normalized;
        Vector3 s = Vector3.Dot(axis, side) < 0f ? -axis : axis;
        upper.rotation = Quaternion.LookRotation(upperDir, Vector3.Cross(upperDir, s));
        lower.rotation = Quaternion.LookRotation(lowerDir, Vector3.Cross(lowerDir, s));
    }

    void UpdateHeadLook(Vector3 toP, float dt)
    {
        float wantYaw = 0f, wantPitch = 0f;
        if (mode == Mode.Idle || mode == Mode.Intro && modeT > 1.2f || (mode == Mode.Attack && Tracking()))
        {
            float a = Vector3.SignedAngle(transform.forward, toP, Vector3.up) - cur.torsoYaw;
            wantYaw = Mathf.Clamp(a, -55f, 55f);
            Vector3 d = gm.player.cameraHolder.position - head.position;
            wantPitch = Mathf.Clamp(-Mathf.Atan2(d.y, Flat(d).magnitude) * Mathf.Rad2Deg - cur.torsoPitch, -30f, 40f) * 0.6f;
        }
        float k = 1f - Mathf.Exp(-5f * dt);
        headYaw = Mathf.Lerp(headYaw, wantYaw, k);
        headPitchLook = Mathf.Lerp(headPitchLook, wantPitch, k);
    }

    void UpdateFeet(float dt)
    {
        float speed = Flat(moveVel).magnitude;
        float stepDur = Mathf.Lerp(0.34f, 0.2f, Mathf.Clamp01(speed / 8f));
        float thresh = Mathf.Lerp(0.22f, 0.55f, Mathf.Clamp01(speed / 8f));
        bool airborne = rootY > 0.05f;
        UpdateFoot(fR, fL, stepDur, thresh, dt, cur.footR, airborne);
        UpdateFoot(fL, fR, stepDur, thresh, dt, cur.footL, airborne);
        Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
        footR.rotation = rot;
        footL.rotation = rot;
    }

    void UpdateFoot(Foot f, Foot other, float stepDur, float thresh, float dt, Vector3 poseLocal, bool airborne)
    {
        float w = Mathf.Clamp01(cur.footW);
        if (airborne) w = 1f;
        if (w > 0.99f)
        {
            f.t.position = transform.TransformPoint(poseLocal);
            f.planted = GroundAt(f.t.position);
            f.stepping = false;
            f.stepT = 1f;
            return;
        }
        Vector3 desired = GroundAt(transform.TransformPoint(f.home) + Flat(moveVel) * stepDur * 0.8f);
        if (!f.stepping)
        {
            float err = Flat(desired - f.planted).magnitude;
            bool otherBusy = other.stepping && other.stepT < 0.6f;
            if (err > thresh && !otherBusy && mode != Mode.Stagger && mode != Mode.Dead && mode != Mode.Finisher)
            {
                f.stepping = true;
                f.stepT = 0f;
                f.from = f.planted;
                f.to = desired;
            }
        }
        Vector3 pos;
        if (f.stepping)
        {
            f.stepT += dt / stepDur;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(f.stepT));
            pos = Vector3.Lerp(f.from, f.to, k) + Vector3.up * Mathf.Sin(Mathf.Clamp01(f.stepT) * Mathf.PI) * 0.12f;
            if (f.stepT >= 1f)
            {
                f.stepping = false;
                f.planted = f.to;
                SoundBank.PlayAt("step", f.planted, 0.45f, Random.Range(1.6f, 1.9f), 0.8f);
                SoundBank.PlayAt("block", f.planted, 0.06f, Random.Range(0.5f, 0.6f), 0.9f); // cliquetis de l'armure
            }
        }
        else pos = f.planted;
        f.t.position = w > 0.01f ? Vector3.Lerp(pos, transform.TransformPoint(poseLocal), w) : pos;
    }

    Vector3 GroundAt(Vector3 p)
    {
        float y = 0f;
        if (Physics.Raycast(new Vector3(p.x, p.y + 1.5f, p.z), Vector3.down, out RaycastHit hit, 4f, EnvMask, QueryTriggerInteraction.Ignore) && hit.point.y < p.y + 0.6f)
            y = hit.point.y;
        return new Vector3(p.x, y + ankleHeight, p.z);
    }

    Vector3 Steer(Vector3 desired, float lookAhead)
    {
        float[] angs = { 0f, 25f, -25f, 50f, -50f, 80f, -80f, 115f, -115f };
        foreach (var a in angs)
        {
            Vector3 d = Quaternion.Euler(0f, a, 0f) * desired;
            if (!Physics.SphereCast(transform.position + Vector3.up * 1.2f, 0.45f, d, out _, lookAhead, EnvMask, QueryTriggerInteraction.Ignore))
                return d;
        }
        return Vector3.zero;
    }

    void TurnToward(Vector3 dir, float maxDeg)
    {
        if (dir.sqrMagnitude < 0.01f) return;
        float want = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
        yaw = Mathf.MoveTowardsAngle(yaw, want, maxDeg);
    }

    Transform CurrentSocket() => phase == 1 ? socketValve : (phase == 2 ? socketThroat : socketHeart);

    // ================================================================== tabards et pulsations

    void UpdateCloth(float dt)
    {
        Vector3 lv = transform.InverseTransformDirection(moveVel);
        float swingR = ThighSwing(thighR), swingL = ThighSwing(thighL);
        float wantF = -Mathf.Max(0f, Mathf.Max(swingR, swingL)) * 0.9f + lv.z * 6f - cur.torsoPitch * 0.3f;
        float wantB = Mathf.Max(0f, -Mathf.Min(swingR, swingL)) * 0.9f + lv.z * 8f - cur.torsoPitch * 0.3f;
        wantF += Mathf.Sin(Time.time * 1.3f) * 2f;
        wantB += Mathf.Sin(Time.time * 1.1f + 1f) * 2f;
        Spring(ref tabardFA, ref tabardFV, Mathf.Clamp(wantF, -70f, 30f), dt);
        Spring(ref tabardBA, ref tabardBV, Mathf.Clamp(wantB, -30f, 70f), dt);
        if (tabardF) tabardF.localRotation = Quaternion.Euler(tabardFA, 0f, 0f);
        if (tabardB) tabardB.localRotation = Quaternion.Euler(tabardBA, 0f, 0f);
    }

    static void Spring(ref float a, ref float v, float target, float dt)
    {
        v += ((target - a) * 60f - v * 9f) * dt;
        a += v * dt;
    }

    void UpdatePulse(float dt)
    {
        if (!pulse) return;
        if (mode == Mode.Stagger) pulse.bpm = Mathf.MoveTowards(pulse.bpm, 120f, dt * 60f);
        else if (mode == Mode.Idle || mode == Mode.Attack)
            pulse.bpm = Mathf.MoveTowards(pulse.bpm, phase == 1 ? 46f : phase == 2 ? 62f : 92f, dt * 20f);
    }

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
}
