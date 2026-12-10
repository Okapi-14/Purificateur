using System.Collections.Generic;
using UnityEngine;

/// <summary>Procedural pose of the boss. Hand targets and weapon direction are in boss root space.</summary>
[System.Serializable]
public struct BPose
{
    public float hipsY, hipsZ, torsoPitch, torsoYaw, torsoRoll, headPitch;
    public Vector3 handR, handL, weaponDir;

    public static BPose Lerp(BPose a, BPose b, float t)
    {
        return new BPose
        {
            hipsY = Mathf.LerpUnclamped(a.hipsY, b.hipsY, t),
            hipsZ = Mathf.LerpUnclamped(a.hipsZ, b.hipsZ, t),
            torsoPitch = Mathf.LerpUnclamped(a.torsoPitch, b.torsoPitch, t),
            torsoYaw = Mathf.LerpUnclamped(a.torsoYaw, b.torsoYaw, t),
            torsoRoll = Mathf.LerpUnclamped(a.torsoRoll, b.torsoRoll, t),
            headPitch = Mathf.LerpUnclamped(a.headPitch, b.headPitch, t),
            handR = Vector3.LerpUnclamped(a.handR, b.handR, t),
            handL = Vector3.LerpUnclamped(a.handL, b.handL, t),
            weaponDir = Vector3.LerpUnclamped(a.weaponDir, b.weaponDir, t),
        };
    }
}

/// <summary>
/// "Le Colosse": an 11 m tall boss animated entirely by code (poses + two-bone IK + procedural steps).
/// Attacks are timelines with exact impact times so parries are frame-accurate.
/// Three phases: the weak point (core) moves from the back, to under the belly, to the top of the head.
/// Breaking posture (parries) makes it collapse and exposes the core in front of its chest.
/// </summary>
public class Boss : MonoBehaviour
{
    [Header("Rig")]
    public Transform hips, torso, head;
    public Transform upperR, lowerR, handR, weaponR, weaponTip;
    public Transform upperL, lowerL, handL;
    public Transform thighR, shinR, footR, thighL, shinL, footL;
    public float upperLen = 3.4f, lowerLen = 3.2f, thighLen = 2.4f, shinLen = 2.1f;
    public float hipsHeight = 5f;
    public float ankleHeight = 0.5f;

    [Header("Weak point")]
    public WeakPoint core;
    public Transform socketBack, socketBelly, socketHead;
    public Vector3 exposedLocal = new Vector3(0f, 2.2f, 4.3f);
    public GameObject[] phase2Objects, phase3Objects;
    public Light[] eyeLights;

    [Header("Tuning")]
    public string bossName = "LE COLOSSE";
    public float maxPosture = 100f;
    public float postureDecay = 7f;
    public float postureDecayDelay = 2.5f;
    public float staggerDuration = 5.5f;
    public float[] tempo = { 1f, 1.1f, 1.22f };
    public float[] turnSpeed = { 55f, 70f, 85f };
    public float[] walkSpeed = { 3.5f, 4.5f, 5.5f };
    public Vector2[] cooldown = { new Vector2(1.4f, 2.2f), new Vector2(1.0f, 1.7f), new Vector2(0.7f, 1.3f) };
    public float arenaHalf = 34f;

    public enum Mode { Dormant, Intro, Idle, Attack, Stagger, Recoil, Dead }
    public enum Atk { None, Sweep, Slam, Combo, Backhand, Stomp, HighSwipe, Charge, Backstep }

    [Header("Debug")]
    public bool aiEnabled = true;
    public Mode mode = Mode.Dormant;
    public Atk atk = Atk.None;
    public float posture;
    public int phase = 1;

    public bool Staggered => mode == Mode.Stagger;
    public float PostureRatio => posture / maxPosture;

    const int EnvMask = ~((1 << 2) | (1 << 8) | (1 << 9));

    GameManager gm;
    BPose cur, target, snap;
    float modeT, atkT, atkPrevT, cooldownLeft = 2f, behindTime, lastPostureGain, flinch;
    float yaw, startYaw, highH;
    bool frozen, chargeHit, shattered, roared, stompOverride;
    Vector3 chargeDir, moveVel, stompFootLocal, stompHome;
    Atk lastAtk, lastAtk2;
    float headYaw, headPitchLook;
    float hitShakeDist = 40f;

    class Foot
    {
        public Transform t;
        public Vector3 home, planted, from, to;
        public float stepT = 1f;
        public bool stepping;
    }
    Foot fR, fL;

    // ================================================================== lifecycle

    void Start()
    {
        gm = GameManager.I;
        yaw = transform.eulerAngles.y;
        cur = target = IdlePose();
        fR = new Foot { t = footR, home = new Vector3(1.25f, 0f, 0.2f) };
        fL = new Foot { t = footL, home = new Vector3(-1.25f, 0f, -0.2f) };
        fR.planted = GroundAt(transform.TransformPoint(fR.home));
        fL.planted = GroundAt(transform.TransformPoint(fL.home));
        SetPhaseObjects();
        ApplyPose(1f);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || frozen) return;
        Vector3 prevPos = transform.position;

        Vector3 pp = gm.player.transform.position;
        Vector3 toP = Flat(pp - transform.position);
        float dist = toP.magnitude;
        float angle = Vector3.SignedAngle(transform.forward, toP, Vector3.up);
        behindTime = (Mathf.Abs(angle) > 110f && dist < 10f) ? behindTime + dt : Mathf.Max(0f, behindTime - dt * 2f);
        flinch = Mathf.Max(0f, flinch - dt * 4f);
        modeT += dt;

        if (mode != Mode.Stagger && mode != Mode.Dead && Time.time - lastPostureGain > postureDecayDelay)
            posture = Mathf.Max(0f, posture - postureDecay * dt);

        target = IdlePose();
        switch (mode)
        {
            case Mode.Dormant:
                if (gm.Playing && aiEnabled && (dist < 40f || gm.runTime > 2f)) SetMode(Mode.Intro);
                break;
            case Mode.Intro: UpdateIntro(toP, dt); break;
            case Mode.Idle: UpdateIdle(toP, dist, angle, dt); break;
            case Mode.Attack: UpdateAttack(toP, dt); break;
            case Mode.Stagger: UpdateStagger(); break;
            case Mode.Recoil: UpdateRecoil(dt); break;
            case Mode.Dead: UpdateDead(); break;
        }

        Vector3 p = transform.position;
        p.x = Mathf.Clamp(p.x, -arenaHalf, arenaHalf);
        p.z = Mathf.Clamp(p.z, -arenaHalf, arenaHalf);
        p.y = 0f;
        transform.position = p;
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        moveVel = (transform.position - prevPos) / dt;

        UpdateHeadLook(toP, dt);
        ApplyPose(dt);
        UpdateFeet(dt);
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
        TurnToward(toP, 40f * dt);
        BPose roar = RoarPose();
        float k = Mathf.SmoothStep(0f, 1f, modeT / 0.5f) * (1f - Mathf.SmoothStep(0f, 1f, (modeT - 2.2f) / 0.8f));
        target = BPose.Lerp(IdlePose(), roar, k);
        if (!roared && modeT > 0.4f)
        {
            roared = true;
            SoundBank.PlayAt("roar", head.position, 1f, 1f, 0.6f);
            ShakeByDistance(head.position, 0.4f);
            gm.hud.ShowBoss();
            gm.hud.PhaseMessage(bossName, "Son cœur bat entre ses omoplates. Parez pour briser sa posture, ou glissez-vous dans son dos.");
        }
        if (modeT > 3f) { SetMode(Mode.Idle); cooldownLeft = 1f; }
    }

    void UpdateIdle(Vector3 toP, float dist, float angle, float dt)
    {
        if (!aiEnabled) return;
        bool playerAlive = gm.playerCombat.cstate != PlayerCombat.CState.Dead;
        int pi = phase - 1;
        TurnToward(toP, turnSpeed[pi] * dt);

        if (playerAlive && dist > 8.5f)
        {
            Vector3 dir = Steer(toP.normalized, 4f);
            transform.position += dir * walkSpeed[pi] * dt;
        }

        cooldownLeft -= dt;
        if (cooldownLeft <= 0f && playerAlive && gm.Playing) ChooseAttack(dist, angle);
    }

    void ChooseAttack(float dist, float angle)
    {
        float feetY = gm.player.transform.position.y;
        Atk a = Atk.None;
        if (behindTime > 1.1f && dist < 9f) a = Atk.Backhand;
        else if (feetY > 4.5f && dist < 13f) a = Atk.HighSwipe;
        else if (dist < 5.2f) a = (phase >= 2 || Random.value < 0.3f) ? Atk.Stomp : Atk.Backstep;
        else if (dist < 11.5f && Mathf.Abs(angle) < 55f)
        {
            float wSweep = 4f, wSlam = 3f, wCombo = phase >= 2 ? 4f : 0f;
            if (lastAtk == Atk.Sweep && lastAtk2 == Atk.Sweep) wSweep = 0f;
            if (lastAtk == Atk.Slam) wSlam *= 0.4f;
            float r = Random.value * (wSweep + wSlam + wCombo);
            a = r < wSweep ? Atk.Sweep : (r < wSweep + wSlam ? Atk.Slam : Atk.Combo);
        }
        else if (phase == 3 && dist > 14f && Random.value < 0.7f) a = Atk.Charge;

        if (a == Atk.None) { cooldownLeft = 0.25f; return; }
        StartAttack(a);
    }

    public void StartAttack(Atk a)
    {
        SetMode(Mode.Attack);
        atk = a;
        atkT = atkPrevT = 0f;
        startYaw = yaw;
        chargeHit = false;
        stompOverride = false;
        lastAtk2 = lastAtk;
        lastAtk = a;
        if (a == Atk.HighSwipe) highH = Mathf.Clamp(gm.player.transform.position.y + 1.1f, 4.5f, 12.5f);
        if (a == Atk.Stomp) stompHome = transform.InverseTransformPoint(fR.planted);
    }

    void UpdateAttack(Vector3 toP, float dt)
    {
        float tp = tempo[phase - 1];
        atkPrevT = atkT;
        atkT += dt * tp;
        if (Tracking()) TurnToward(toP, turnSpeed[phase - 1] * 0.5f * dt);
        target = AttackPose(atkT);
        AttackMotion(dt);
        AttackEvents(tp);
        if (mode == Mode.Attack && atkT >= Duration(atk))
        {
            stompOverride = false;
            SetMode(Mode.Idle);
            Vector2 cd = cooldown[phase - 1];
            cooldownLeft = Random.Range(cd.x, cd.y);
            if (atk == Atk.Backstep) cooldownLeft = 0.2f;
            atk = Atk.None;
        }
    }

    void UpdateStagger()
    {
        float k = Mathf.SmoothStep(0f, 1f, modeT / 0.6f);
        float rise = Mathf.SmoothStep(0f, 1f, (modeT - (staggerDuration - 1f)) / 1f);
        target = BPose.Lerp(BPose.Lerp(snap, StaggerPose(), k), IdlePose(), rise);
        if (modeT >= staggerDuration)
        {
            posture = 0f;
            core.MoveTo(CurrentSocket(), Vector3.zero, 0.8f, false);
            SetMode(Mode.Idle);
            cooldownLeft = 0.8f;
        }
    }

    void UpdateRecoil(float dt)
    {
        BPose roar = RoarPose();
        float k = Mathf.SmoothStep(0f, 1f, modeT / 0.4f);
        float back = Mathf.SmoothStep(0f, 1f, (modeT - 2.2f) / 1f);
        target = BPose.Lerp(BPose.Lerp(snap, roar, k), IdlePose(), back);
        if (modeT > 0.45f && modeT < 2.2f) target.torsoRoll += Mathf.Sin(modeT * 40f) * 1.5f;
        if (modeT < 0.6f) transform.position -= transform.forward * 5f * dt;

        if (!roared && modeT > 0.45f)
        {
            roared = true;
            SoundBank.PlayAt("roar", head.position, 1f, phase == 3 ? 0.85f : 0.95f, 0.6f);
            gm.fx.Shockwave(transform.position, 10f, 0.6f);
            ShakeByDistance(transform.position, 0.6f);
            Vector3 away = Flat(gm.player.transform.position - transform.position);
            if (away.magnitude < 10f) gm.player.AddImpulse(away.normalized * 12f + Vector3.up * 4f);
            string hint = phase == 2
                ? "Le cœur s'est réfugié sous son ventre. Glissez entre ses jambes."
                : "Le cœur brille au sommet de son crâne. Prenez de la hauteur.";
            gm.hud.PhaseMessage("PHASE " + phase, hint);
        }
        if (modeT > 0.8f && core && !core.gameObject.activeSelf)
        {
            core.gameObject.SetActive(true);
            core.transform.position = torso.position + Vector3.up * 2f;
            core.MoveTo(CurrentSocket(), Vector3.zero, 1.3f, false);
        }
        if (modeT > 3.2f) { SetMode(Mode.Idle); cooldownLeft = 0.6f; }
    }

    void UpdateDead()
    {
        float k = Mathf.SmoothStep(0f, 1f, modeT / 1.2f);
        BPose dead = StaggerPose();
        dead.hipsY = -3.2f; dead.torsoPitch = 60f; dead.headPitch = 40f;
        target = BPose.Lerp(snap, dead, k);
        if (!shattered && modeT > 1.3f) Shatter();
        if (modeT > 4.5f && gm.state == GameState.Playing) gm.OnBossDefeated();
    }

    // ================================================================== external events

    public void OnParried(float amount)
    {
        flinch = 1f;
        Vector3 p = ClosestOnWeapon(gm.player.cameraHolder.position);
        gm.fx.Sparks(p, Vector3.up, 30, 12f, false, 0.12f);
        AddPosture(amount);
    }

    public void OnBlocked() { AddPosture(4f); }

    public void OnSwordHit(float amount)
    {
        if (mode == Mode.Stagger || mode == Mode.Recoil || mode == Mode.Dead) return;
        flinch = Mathf.Max(flinch, 0.3f);
        AddPosture(amount);
    }

    void AddPosture(float a)
    {
        if (mode == Mode.Stagger || mode == Mode.Recoil || mode == Mode.Dead || mode == Mode.Dormant) return;
        posture += a;
        lastPostureGain = Time.time;
        if (posture >= maxPosture) StartStagger();
    }

    void StartStagger()
    {
        posture = maxPosture;
        stompOverride = false;
        atk = Atk.None;
        SetMode(Mode.Stagger);
        gm.hud.ClearWarnings();
        gm.hud.BreakText();
        SoundBank.Play2D("break", 1f);
        gm.SlowMo(0.35f, 0.45f);
        gm.fx.Sparks(torso.position + transform.forward * 1.5f, transform.forward, 50, 16f, true, 0.12f);
        ShakeByDistance(transform.position, 0.5f);
        core.MoveTo(transform, exposedLocal, 0.6f, false);
    }

    /// <summary>The weak point can be struck: it sits in place (not flying) and the boss is not mid phase change.</summary>
    public bool CoreOpen => core && core.Targetable && (mode == Mode.Idle || mode == Mode.Attack || mode == Mode.Stagger);

    public void OnExecutionStart()
    {
        frozen = true;
        gm.hud.ClearWarnings();
    }

    public void OnCoreDestroyed()
    {
        frozen = false;
        stompOverride = false;
        atk = Atk.None;
        core.gameObject.SetActive(false);
        roared = false;
        if (phase >= 3)
        {
            SetMode(Mode.Dead);
            SoundBank.PlayAt("roar", head.position, 1f, 0.7f, 0.5f);
            gm.hud.HideBoss();
            return;
        }
        phase++;
        posture = 0f;
        SetPhaseObjects();
        SetMode(Mode.Recoil);
    }

    // ---- debug helpers (used by the automatic screenshot tool)
    public void ForceStagger() { posture = maxPosture; StartStagger(); }
    public void ForcePhase(int p)
    {
        phase = Mathf.Clamp(p, 1, 3);
        SetPhaseObjects();
        core.gameObject.SetActive(true);
        core.MoveTo(CurrentSocket(), Vector3.zero, 0.01f, false);
    }

    // ================================================================== attacks

    float Duration(Atk a)
    {
        switch (a)
        {
            case Atk.Sweep: return 2.1f;
            case Atk.Slam: return 3.0f;
            case Atk.Combo: return 3.3f;
            case Atk.Backhand: return 1.9f;
            case Atk.Stomp: return 2.2f;
            case Atk.HighSwipe: return 2.0f;
            case Atk.Charge: return 2.8f;
            case Atk.Backstep: return 1.0f;
        }
        return 1f;
    }

    bool Tracking()
    {
        float t = atkT;
        switch (atk)
        {
            case Atk.Sweep: return t < 0.7f;
            case Atk.HighSwipe: return t < 0.6f;
            case Atk.Slam: return t < 0.95f;
            case Atk.Combo: return t < 0.55f || (t > 1.0f && t < 1.15f) || (t > 1.55f && t < 1.75f);
            case Atk.Stomp: return t < 0.5f;
            case Atk.Charge: return t < 0.85f;
            case Atk.Backstep: return true;
        }
        return false;
    }

    bool Cross(float time) => atkPrevT < time && atkT >= time;

    void AttackEvents(float tp)
    {
        float g = 0.3f * tp; // glint is 0.3 s (real time) before impact
        switch (atk)
        {
            case Atk.Sweep:
                if (Cross(0.05f)) Warn(handR, 1.0f, false, tp);
                if (Cross(1.0f - g)) Glint(false);
                if (Cross(1.0f)) HitSector(0f, 85f, 3.5f, 11.8f, 1.15f, 2.8f, 28f, 22f, false, 7f);
                break;
            case Atk.HighSwipe:
                if (Cross(0.05f)) Warn(handR, 0.95f, false, tp);
                if (Cross(0.95f - g)) Glint(false);
                if (Cross(0.95f)) HitSector(0f, 85f, 3.5f, 11.8f, highH - 0.9f, highH + 1.0f, 28f, 22f, false, 8f);
                break;
            case Atk.Slam:
                if (Cross(0.05f)) Warn(handL, 1.3f, true, tp);
                if (Cross(1.3f - g)) Glint(true);
                if (Cross(1.3f)) { HitBox(new Vector3(-2.6f, 0f, 2.8f), new Vector3(2.6f, 3.4f, 13.6f), 45f, 0f, true, 9f); SlamFX(transform.TransformPoint(0f, 0f, 6.5f), 6f); }
                break;
            case Atk.Combo:
                if (Cross(0.05f)) Warn(handR, 0.85f, false, tp);
                if (Cross(0.85f - g)) Glint(false);
                if (Cross(0.85f)) HitSector(0f, 85f, 3.5f, 11.8f, 1.15f, 2.8f, 18f, 14f, false, 5f);
                if (Cross(0.97f)) Warn(handR, 1.40f, false, tp);
                if (Cross(1.40f - g)) Glint(false);
                if (Cross(1.40f)) HitSector(0f, 85f, 3.5f, 11.8f, 1.15f, 2.8f, 18f, 14f, false, 5f);
                if (Cross(1.52f)) Warn(handR, 2.05f, false, tp);
                if (Cross(2.05f - g)) Glint(false);
                if (Cross(2.05f)) { HitBox(new Vector3(-2f, 0f, 2.8f), new Vector3(2f, 3.2f, 13f), 24f, 24f, false, 7f); SlamFX(transform.TransformPoint(0f, 0f, 8f), 2.5f); }
                break;
            case Atk.Backhand:
                if (Cross(0.05f)) Warn(handL, 0.74f, false, tp);
                if (Cross(0.74f - g)) Glint(false, handL);
                if (Cross(0.74f)) HitSector(-90f, 60f, 1.5f, 8.8f, 0.5f, 3.0f, 25f, 20f, false, 9f);
                break;
            case Atk.Stomp:
                if (Cross(0.05f)) Warn(footR, 1.0f, true, tp);
                if (Cross(1.0f - g)) Glint(true, footR);
                if (Cross(1.0f)) { HitCircle(new Vector3(0f, 0f, 0.8f), 7.5f, 35f, 10f); SlamFX(footR.position, 7.5f); }
                break;
            case Atk.Charge:
                if (Cross(0.05f)) { Warn(head, 0.9f, true, tp); SoundBank.PlayAt("roar", head.position, 0.8f, 1.2f, 0.6f); }
                if (Cross(0.9f - g)) Glint(true, head);
                if (Cross(0.9f))
                {
                    chargeDir = Flat(gm.player.transform.position - transform.position).normalized;
                    if (chargeDir.sqrMagnitude < 0.01f) chargeDir = transform.forward;
                }
                if (atkT > 0.95f && atkT < 1.8f && !chargeHit)
                {
                    Vector3 lp = transform.InverseTransformPoint(gm.player.transform.position);
                    if (new Vector2(lp.x, lp.z).magnitude < 3.8f && lp.y < 6f)
                    {
                        chargeHit = true;
                        DeliverHit(40f, 0f, true, chargeDir * 14f + Vector3.up * 7f);
                    }
                }
                break;
        }
    }

    void AttackMotion(float dt)
    {
        switch (atk)
        {
            case Atk.Backhand:
            {
                float s = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((atkT - 0.55f) / 0.4f));
                yaw = startYaw - 200f * s;
                break;
            }
            case Atk.Backstep:
            {
                float v = Mathf.Sin(Mathf.Clamp01((atkT - 0.15f) / 0.6f) * Mathf.PI) * 13f;
                transform.position -= transform.forward * v * dt * tempo[phase - 1];
                break;
            }
            case Atk.Charge:
                if (atkT > 0.9f && atkT < 1.8f)
                {
                    yaw = Mathf.MoveTowardsAngle(yaw, Mathf.Atan2(chargeDir.x, chargeDir.z) * Mathf.Rad2Deg, 600f * dt);
                    float k = Mathf.Clamp01((atkT - 0.9f) / 0.9f);
                    float speed = 26f * Mathf.Sin(Mathf.Min(1f, k * 1.4f) * Mathf.PI * 0.5f) * (1f - k * k * 0.6f);
                    if (!Physics.SphereCast(transform.position + Vector3.up * 6f, 2.4f, chargeDir, out _, 3f, EnvMask, QueryTriggerInteraction.Ignore))
                        transform.position += chargeDir * speed * dt * tempo[phase - 1];
                }
                break;
        }
    }

    // ---- poses

    static float S(float t, float a, float b) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - a) / (b - a)));
    static float L(float t, float a, float b) => Mathf.Clamp01((t - a) / (b - a));
    static Vector3 Polar(float deg, float r, float h) => new Vector3(Mathf.Sin(deg * Mathf.Deg2Rad) * r, h, Mathf.Cos(deg * Mathf.Deg2Rad) * r);
    static Vector3 Dir(float deg, float y) => new Vector3(Mathf.Sin(deg * Mathf.Deg2Rad), y, Mathf.Cos(deg * Mathf.Deg2Rad)).normalized;

    BPose IdlePose()
    {
        float b = Mathf.Sin(Time.time * 1.3f);
        float walk = Mathf.Clamp01(moveVel.magnitude / 4f);
        return new BPose
        {
            hipsY = b * 0.08f - walk * 0.2f,
            torsoPitch = 10f + b * 1.2f + walk * 4f,
            torsoRoll = Mathf.Sin(Time.time * 3.2f) * 2.5f * walk,
            headPitch = 5f,
            handR = new Vector3(3.7f, 3.8f, 2.3f),
            handL = new Vector3(-3.4f, 3.6f, 1.4f),
            weaponDir = new Vector3(0.15f, -0.55f, 1f),
        };
    }

    BPose RoarPose()
    {
        return new BPose
        {
            hipsY = -0.9f, torsoPitch = -24f, headPitch = -35f,
            handR = new Vector3(5.6f, 7.4f, -0.4f), weaponDir = new Vector3(0.6f, 0.5f, -0.3f),
            handL = new Vector3(-5.6f, 7.4f, -0.4f),
        };
    }

    BPose StaggerPose()
    {
        return new BPose
        {
            hipsY = -2.8f, torsoPitch = 48f, torsoRoll = 4f, headPitch = 25f,
            handR = new Vector3(2.9f, 0.9f, 4.2f), weaponDir = new Vector3(0.6f, -0.15f, 0.8f),
            handL = new Vector3(-2.8f, 0.8f, 4.0f),
        };
    }

    /// <summary>Wind-up of a horizontal sweep. side = +1 right hand (blade), -1 left fist.</summary>
    BPose SweepWind(float deg, float h, int side, bool tall)
    {
        var p = new BPose
        {
            hipsY = tall ? 0.4f : -0.6f,
            torsoPitch = tall ? -4f : 12f,
            torsoYaw = deg * 0.35f,
            headPitch = tall ? -10f : 10f,
        };
        if (side > 0)
        {
            p.handR = Polar(deg, 4.2f, h);
            p.weaponDir = Dir(deg + 35f, 0.35f);
            p.handL = new Vector3(-3.6f, 3.6f, 1.0f);
        }
        else
        {
            p.handL = Polar(deg, 4.2f, h);
            p.handR = new Vector3(4.2f, 5f, -0.5f);
            p.weaponDir = new Vector3(0.4f, -0.6f, -0.4f);
        }
        return p;
    }

    BPose SweepStrike(float sw, float fromDeg, float toDeg, float lowH, float highH, int side, bool tall)
    {
        float phi = Mathf.Lerp(fromDeg, toDeg, sw);
        float k = Mathf.Clamp01(sw / 0.3f);
        float h = sw < 0.45f ? Mathf.Lerp(highH, lowH, sw / 0.45f) : (sw < 0.55f ? lowH : Mathf.Lerp(lowH, lowH + 1.6f, (sw - 0.55f) / 0.45f));
        var p = new BPose
        {
            hipsY = tall ? 0.5f : Mathf.Lerp(-0.6f, -1.4f, k),
            torsoPitch = tall ? -4f : Mathf.Lerp(12f, 22f, k),
            torsoYaw = phi * 0.35f,
            headPitch = tall ? -10f : 10f,
        };
        float r = Mathf.Lerp(4.2f, 4.6f, k);
        if (side > 0)
        {
            p.handR = Polar(phi, r, h);
            p.weaponDir = Dir(phi + Mathf.Lerp(35f, 0f, k) * Mathf.Sign(fromDeg - toDeg), Mathf.Lerp(0.35f, -0.02f, k));
            p.handL = new Vector3(-3.6f, 3.4f, 0.6f);
        }
        else
        {
            p.handL = Polar(phi, r, h);
            p.handR = new Vector3(4.2f, 5f, -0.5f);
            p.weaponDir = new Vector3(0.4f, -0.6f, -0.4f);
        }
        return p;
    }

    BPose AttackPose(float t)
    {
        BPose idle = IdlePose();
        switch (atk)
        {
            case Atk.Sweep:
            case Atk.HighSwipe:
            {
                bool tall = atk == Atk.HighSwipe;
                float imp = tall ? 0.95f : 1.0f;
                float lowH = tall ? highH : 1.5f, highHh = tall ? highH + 2.2f : 4.8f;
                BPose w = SweepWind(115f, highHh, 1, tall);
                if (t < imp - 0.12f) return BPose.Lerp(idle, w, S(t, 0.05f, imp - 0.15f));
                if (t < imp + 0.4f) return SweepStrike(S(t, imp - 0.12f, imp + 0.12f), 115f, -115f, lowH, highHh, 1, tall);
                return BPose.Lerp(SweepStrike(1f, 115f, -115f, lowH, highHh, 1, tall), idle, S(t, imp + 0.4f, Duration(atk)));
            }
            case Atk.Slam:
            {
                var w = new BPose { hipsY = 0.4f, torsoPitch = -14f, headPitch = -15f, handR = new Vector3(1.4f, 12.6f, -0.2f), handL = new Vector3(-1.4f, 12.6f, -0.2f), weaponDir = new Vector3(0f, 0.8f, -0.6f) };
                var x = new BPose { hipsY = -1.8f, torsoPitch = 38f, headPitch = 20f, handR = new Vector3(0.9f, 1.0f, 5.6f), handL = new Vector3(-0.9f, 0.9f, 5.2f), weaponDir = new Vector3(0f, -0.08f, 1f) };
                if (t < 1.12f) return BPose.Lerp(idle, w, S(t, 0.05f, 1.05f));
                if (t < 1.3f) { float k = L(t, 1.12f, 1.3f); return BPose.Lerp(w, x, k * k); }
                if (t < 1.9f) return x;
                return BPose.Lerp(x, idle, S(t, 1.9f, 3.0f));
            }
            case Atk.Combo:
            {
                BPose w1 = SweepWind(115f, 4.6f, 1, false);
                BPose s1End = SweepStrike(1f, 115f, -115f, 1.5f, 4.6f, 1, false);
                BPose w2 = SweepWind(-115f, 4.2f, 1, false);
                BPose s2End = SweepStrike(1f, -115f, 115f, 1.5f, 4.2f, 1, false);
                var cw = new BPose { hipsY = 0.2f, torsoPitch = -8f, headPitch = -5f, handR = new Vector3(1.4f, 12f, 0.6f), weaponDir = new Vector3(0f, 0.9f, -0.3f), handL = new Vector3(-3.5f, 4f, 1f) };
                var cx = new BPose { hipsY = -1.5f, torsoPitch = 30f, headPitch = 15f, handR = new Vector3(0.6f, 1.2f, 5.4f), weaponDir = new Vector3(0f, -0.1f, 1f), handL = new Vector3(-3.5f, 3f, 2f) };
                if (t < 0.73f) return BPose.Lerp(idle, w1, S(t, 0.05f, 0.68f));
                if (t < 0.97f) return SweepStrike(S(t, 0.73f, 0.97f), 115f, -115f, 1.5f, 4.6f, 1, false);
                if (t < 1.28f) return BPose.Lerp(s1End, w2, S(t, 0.97f, 1.25f));
                if (t < 1.52f) return SweepStrike(S(t, 1.28f, 1.52f), -115f, 115f, 1.5f, 4.2f, 1, false);
                if (t < 1.9f) return BPose.Lerp(s2End, cw, S(t, 1.52f, 1.86f));
                if (t < 2.05f) { float k = L(t, 1.9f, 2.05f); return BPose.Lerp(cw, cx, k * k); }
                if (t < 2.5f) return cx;
                return BPose.Lerp(cx, idle, S(t, 2.5f, 3.3f));
            }
            case Atk.Backhand:
            {
                var w = new BPose { hipsY = -0.8f, torsoPitch = 12f, torsoYaw = 25f, headPitch = 5f, handL = Polar(-60f, 4.4f, 4.2f), handR = new Vector3(4.2f, 5f, -0.5f), weaponDir = new Vector3(0.4f, -0.6f, -0.4f) };
                var x = new BPose { hipsY = -1.3f, torsoPitch = 16f, torsoYaw = -20f, headPitch = 5f, handL = Polar(-90f, 5.2f, 1.6f), handR = new Vector3(4.2f, 5f, -0.5f), weaponDir = new Vector3(0.4f, -0.6f, -0.4f) };
                if (t < 0.55f) return BPose.Lerp(idle, w, S(t, 0.05f, 0.55f));
                if (t < 1.1f) return BPose.Lerp(w, x, S(t, 0.55f, 0.74f));
                return BPose.Lerp(x, idle, S(t, 1.1f, 1.9f));
            }
            case Atk.Stomp:
            {
                var w = new BPose { hipsY = 0.3f, hipsZ = -0.3f, torsoPitch = 0f, torsoRoll = -6f, headPitch = 15f, handR = new Vector3(5f, 6f, 0.5f), weaponDir = new Vector3(0.7f, -0.2f, 0.5f), handL = new Vector3(-5f, 6f, 0.5f) };
                var x = new BPose { hipsY = -1.0f, torsoPitch = 18f, headPitch = 25f, handR = new Vector3(4.6f, 4.5f, 1.5f), weaponDir = new Vector3(0.7f, -0.4f, 0.5f), handL = new Vector3(-4.6f, 4.5f, 1.5f) };
                stompOverride = t < 1.4f;
                Vector3 up = new Vector3(1.3f, 4.2f, 1.4f), down = new Vector3(1.3f, ankleHeight, 1.8f);
                Vector3 home = stompHome;
                if (t < 0.85f) { stompFootLocal = Vector3.Lerp(home, up, S(t, 0.1f, 0.8f)); return BPose.Lerp(idle, w, S(t, 0.05f, 0.8f)); }
                if (t < 1.0f) { float k = L(t, 0.85f, 1.0f); stompFootLocal = Vector3.Lerp(up, down, k * k); return BPose.Lerp(w, x, k * k); }
                stompFootLocal = down;
                if (t < 1.4f) return x;
                return BPose.Lerp(x, idle, S(t, 1.4f, 2.2f));
            }
            case Atk.Charge:
            {
                var w = new BPose { hipsY = -1.3f, torsoPitch = 35f, headPitch = 25f, handR = new Vector3(3.6f, 4.5f, -2.8f), weaponDir = new Vector3(0.3f, -0.4f, -1f), handL = new Vector3(-3.6f, 4f, -2.4f) };
                if (t < 0.9f) return BPose.Lerp(idle, w, S(t, 0.05f, 0.85f));
                if (t < 1.8f) { var r = w; r.hipsY += Mathf.Sin(t * 30f) * 0.25f; r.torsoRoll = Mathf.Sin(t * 15f) * 4f; return r; }
                return BPose.Lerp(w, idle, S(t, 1.8f, 2.8f));
            }
            case Atk.Backstep:
            {
                var b = idle;
                b.hipsY += Mathf.Sin(L(t, 0.15f, 0.75f) * Mathf.PI) * 0.6f;
                b.torsoPitch -= 10f * Mathf.Sin(L(t, 0.1f, 0.9f) * Mathf.PI);
                return b;
            }
        }
        return idle;
    }

    // ---- hit shapes (boss root space; ground is y = 0)

    void HitSector(float centerDeg, float halfDeg, float rMin, float rMax, float yMin, float yMax, float dmg, float posture, bool perilous, float knock)
    {
        Vector3 pp = gm.player.transform.position;
        Vector3 lp = transform.InverseTransformPoint(pp);
        float r = new Vector2(lp.x, lp.z).magnitude;
        float a = Mathf.Atan2(lp.x, lp.z) * Mathf.Rad2Deg;
        bool inside = r > rMin - 0.4f && r < rMax + 0.4f
                      && Mathf.Abs(Mathf.DeltaAngle(a, centerDeg)) <= halfDeg
                      && pp.y + gm.player.Height > yMin && pp.y < yMax;
        if (!inside) return;
        Vector3 away = Flat(pp - transform.position).normalized;
        DeliverHit(dmg, posture, perilous, away * knock + Vector3.up * 3f);
    }

    void HitBox(Vector3 min, Vector3 max, float dmg, float posture, bool perilous, float knock)
    {
        Vector3 pp = gm.player.transform.position;
        Vector3 lp = transform.InverseTransformPoint(pp);
        bool inside = lp.x > min.x - 0.4f && lp.x < max.x + 0.4f && lp.z > min.z - 0.4f && lp.z < max.z + 0.4f
                      && lp.y + gm.player.Height > min.y && lp.y < max.y;
        if (!inside) return;
        DeliverHit(dmg, posture, perilous, transform.forward * knock + Vector3.up * 5f);
    }

    void HitCircle(Vector3 centerLocal, float radius, float dmg, float knock)
    {
        Vector3 pp = gm.player.transform.position;
        Vector3 c = transform.TransformPoint(centerLocal);
        Vector3 d = Flat(pp - c);
        bool grounded = pp.y < 0.8f || gm.player.Grounded;
        if (d.magnitude > radius + 0.4f || !grounded || pp.y > 3.5f) return;
        DeliverHit(dmg, 0f, true, d.normalized * knock + Vector3.up * 5f);
    }

    void DeliverHit(float dmg, float posture, bool perilous, Vector3 knockback)
    {
        var hit = new AttackHit
        {
            damage = dmg,
            posture = posture,
            perilous = perilous,
            source = hips.position,
            knockback = knockback,
        };
        gm.playerCombat.ReceiveAttack(hit);
    }

    void Warn(Transform src, float impactAtkTime, bool perilous, float tp)
    {
        float seconds = (impactAtkTime - atkT) / tp;
        gm.hud.Warn(() => src ? src.position : transform.position, seconds, perilous);
        SoundBank.PlayAt(perilous ? "warn_peril" : "warn", src.position, perilous ? 1f : 0.85f, 1f, 0.7f);
    }

    void Glint(bool perilous, Transform at = null)
    {
        Transform t = at ? at : weaponTip;
        gm.fx.Glint(t, Vector3.zero, perilous);
        SoundBank.PlayAt("glint", t.position, 0.9f, perilous ? 0.8f : 1f, 0.4f);
    }

    void SlamFX(Vector3 pos, float radius)
    {
        pos.y = 0.05f;
        gm.fx.Shockwave(pos, radius, 0.45f);
        gm.fx.Debris(pos, 16, 10f, 0.5f);
        gm.fx.Flash(pos + Vector3.up, new Color(1f, 0.7f, 0.4f), 4f, 14f, 0.25f);
        SoundBank.PlayAt("impact", pos, 1f, Random.Range(0.9f, 1.05f), 0.7f);
        ShakeByDistance(pos, 0.55f);
    }

    void ShakeByDistance(Vector3 pos, float amount)
    {
        float d = Vector3.Distance(pos, gm.player.transform.position);
        gm.player.camFX.Shake(amount * Mathf.Clamp01(1f - d / hitShakeDist));
    }

    Vector3 ClosestOnWeapon(Vector3 p)
    {
        Vector3 a = handR.position, b = weaponTip.position;
        Vector3 ab = b - a;
        float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(0.001f, ab.sqrMagnitude));
        return a + ab * t;
    }

    // ================================================================== rig

    void ApplyPose(float dt)
    {
        float rate = (mode == Mode.Attack || mode == Mode.Recoil) ? 30f : (mode == Mode.Stagger || mode == Mode.Dead ? 12f : 7f);
        cur = BPose.Lerp(cur, target, 1f - Mathf.Exp(-rate * dt));
        if (shattered) return;
        BPose p = cur;
        p.torsoPitch -= 7f * flinch;
        p.hipsY += 0.15f * flinch;

        hips.localPosition = new Vector3(0f, hipsHeight + p.hipsY, p.hipsZ);
        hips.localRotation = Quaternion.identity;
        torso.localRotation = Quaternion.Euler(p.torsoPitch, p.torsoYaw, p.torsoRoll);
        head.localRotation = Quaternion.Euler(p.headPitch + headPitchLook, headYaw, 0f);

        Vector3 hR = transform.TransformPoint(p.handR), hL = transform.TransformPoint(p.handL);
        SolveIK(upperR, lowerR, upperLen, lowerLen, hR, upperR.position + transform.TransformDirection(new Vector3(2.5f, -1.5f, -3f)));
        SolveIK(upperL, lowerL, upperLen, lowerLen, hL, upperL.position + transform.TransformDirection(new Vector3(-2.5f, -1.5f, -3f)));

        Vector3 wd = transform.TransformDirection(p.weaponDir.sqrMagnitude > 0.001f ? p.weaponDir.normalized : Vector3.forward);
        Vector3 up = Mathf.Abs(wd.y) > 0.9f ? transform.forward : Vector3.up;
        weaponR.position = handR.position;
        weaponR.rotation = Quaternion.LookRotation(wd, up);
        handL.rotation = lowerL.rotation;

        SolveIK(thighR, shinR, thighLen, shinLen, footR.position, thighR.position + transform.forward * 4f + transform.right * 0.6f);
        SolveIK(thighL, shinL, thighLen, shinLen, footL.position, thighL.position + transform.forward * 4f - transform.right * 0.6f);
    }

    static void SolveIK(Transform upper, Transform lower, float a, float b, Vector3 target, Vector3 pole)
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
        if (axis.sqrMagnitude < 1e-6f) axis = Vector3.Cross(dn, Vector3.forward);
        if (axis.sqrMagnitude < 1e-6f) axis = Vector3.right;
        axis.Normalize();
        Vector3 upperDir = Quaternion.AngleAxis(A, axis) * dn;
        Vector3 elbow = root + upperDir * a;
        Vector3 lowerDir = (root + dn * c - elbow).normalized;
        upper.rotation = Quaternion.LookRotation(upperDir, Vector3.Cross(axis, upperDir));
        lower.rotation = Quaternion.LookRotation(lowerDir, Vector3.Cross(axis, lowerDir));
    }

    void UpdateHeadLook(Vector3 toP, float dt)
    {
        float wantYaw = 0f, wantPitch = 0f;
        if (mode == Mode.Idle || mode == Mode.Intro || (mode == Mode.Attack && Tracking()))
        {
            float a = Vector3.SignedAngle(transform.forward, toP, Vector3.up) - cur.torsoYaw;
            wantYaw = Mathf.Clamp(a, -50f, 50f);
            Vector3 eye = head.position;
            Vector3 d = gm.player.cameraHolder.position - eye;
            wantPitch = Mathf.Clamp(-Mathf.Atan2(d.y, Flat(d).magnitude) * Mathf.Rad2Deg - cur.torsoPitch, -30f, 45f) * 0.6f;
        }
        float k = 1f - Mathf.Exp(-4f * dt);
        headYaw = Mathf.Lerp(headYaw, wantYaw, k);
        headPitchLook = Mathf.Lerp(headPitchLook, wantPitch, k);
    }

    void UpdateFeet(float dt)
    {
        if (shattered) return;
        float speed = Flat(moveVel).magnitude;
        float stepDur = Mathf.Lerp(0.55f, 0.22f, Mathf.Clamp01(speed / 24f));
        float thresh = Mathf.Lerp(1.5f, 3.2f, Mathf.Clamp01(speed / 24f));
        UpdateFoot(fR, fL, stepDur, thresh, dt, stompOverride);
        UpdateFoot(fL, fR, stepDur, thresh, dt, false);
        Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
        footR.rotation = rot;
        footL.rotation = rot;
    }

    void UpdateFoot(Foot f, Foot other, float stepDur, float thresh, float dt, bool overridden)
    {
        if (overridden)
        {
            f.t.position = transform.TransformPoint(stompFootLocal);
            f.planted = f.t.position;
            f.stepping = false;
            f.stepT = 1f;
            return;
        }
        Vector3 desired = GroundAt(transform.TransformPoint(f.home) + Flat(moveVel) * stepDur);
        if (!f.stepping)
        {
            float err = Flat(desired - f.planted).magnitude;
            bool otherBusy = other.stepping && other.stepT < 0.55f;
            if (err > thresh && !otherBusy && mode != Mode.Stagger && mode != Mode.Dead)
            {
                f.stepping = true;
                f.stepT = 0f;
                f.from = f.planted;
                f.to = desired;
            }
        }
        if (f.stepping)
        {
            f.stepT += dt / stepDur;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(f.stepT));
            f.t.position = Vector3.Lerp(f.from, f.to, k) + Vector3.up * Mathf.Sin(Mathf.Clamp01(f.stepT) * Mathf.PI) * 1.3f;
            if (f.stepT >= 1f)
            {
                f.stepping = false;
                f.planted = f.to;
                SoundBank.PlayAt("step", f.planted, 0.8f, Random.Range(0.85f, 1.1f), 0.8f);
                ShakeByDistance(f.planted, 0.12f);
                gm.fx.Dust(f.planted - Vector3.up * ankleHeight, 4, 1.2f, 0.5f);
            }
        }
        else f.t.position = f.planted;
    }

    Vector3 GroundAt(Vector3 p)
    {
        float y = 0f;
        if (Physics.Raycast(new Vector3(p.x, 8f, p.z), Vector3.down, out RaycastHit hit, 12f, EnvMask, QueryTriggerInteraction.Ignore) && hit.point.y < 3.5f)
            y = hit.point.y;
        return new Vector3(p.x, y + ankleHeight, p.z);
    }

    Vector3 Steer(Vector3 desired, float lookAhead)
    {
        float[] angs = { 0f, 25f, -25f, 50f, -50f, 80f, -80f, 115f, -115f };
        foreach (var a in angs)
        {
            Vector3 d = Quaternion.Euler(0f, a, 0f) * desired;
            if (!Physics.SphereCast(transform.position + Vector3.up * 6f, 2.4f, d, out _, lookAhead, EnvMask, QueryTriggerInteraction.Ignore))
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

    Transform CurrentSocket()
    {
        return phase == 1 ? socketBack : (phase == 2 ? socketBelly : socketHead);
    }

    void SetPhaseObjects()
    {
        if (phase2Objects != null) foreach (var o in phase2Objects) if (o) o.SetActive(phase >= 2);
        if (phase3Objects != null) foreach (var o in phase3Objects) if (o) o.SetActive(phase >= 3);
    }

    void Shatter()
    {
        shattered = true;
        SoundBank.PlayAt("impact", hips.position, 1f, 0.7f, 0.5f);
        SoundBank.Play2D("break", 1f, 0.8f);
        gm.SlowMo(0.35f, 1.5f);
        ShakeByDistance(hips.position, 0.9f);
        gm.fx.Debris(hips.position, 40, 14f, 0.8f);
        gm.fx.Dust(new Vector3(hips.position.x, 0f, hips.position.z), 30, 8f, 1.4f);
        if (eyeLights != null) foreach (var l in eyeLights) if (l) l.enabled = false;
        var rends = GetComponentsInChildren<MeshRenderer>(true);
        foreach (var r in rends)
        {
            if (core && r.transform.IsChildOf(core.transform)) continue;
            var go = r.gameObject;
            go.transform.SetParent(null, true);
            go.layer = 0;
            var bc = go.GetComponent<BoxCollider>();
            if (!bc) bc = go.AddComponent<BoxCollider>();
            bc.isTrigger = false;
            var rb = go.AddComponent<Rigidbody>();
            Vector3 s = go.transform.lossyScale;
            rb.mass = Mathf.Clamp(s.x * s.y * s.z * 20f, 1f, 200f);
            Vector3 push = (go.transform.position - hips.position).normalized * Random.Range(2f, 7f) + Vector3.up * Random.Range(1f, 5f);
            rb.linearVelocity = push;
            rb.angularVelocity = Random.insideUnitSphere * 2f;
        }
    }

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
}
