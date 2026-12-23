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
/// « Sire Aubran, le Cœur-Horloge » : chevalier mort-vivant géant (≈ 11 m) en armure de plates, animé entièrement
/// par code (poses clés + IK à deux os + pas procéduraux), comme le Colosse. Les poses sont dans le repère de la
/// racine (unités du modèle) ; la racine est mise à l'échelle (giantScale) et toutes les distances du monde en tiennent compte.
/// Un cœur mécanique noir bat dans sa poitrine ; ses pulsations bleues courent dans les veines de l'armure.
/// Point faible : épaule droite (phase 1), épaule gauche (phase 2), tête (phase 3).
/// Briser la posture le met à genoux et expose le cœur. En phase 3, frapper la tête le fait s'effondrer :
/// le joueur lui arrache alors le cœur avec son bras mécanique (voir HeartFinisher).
/// Attaques de géant : grands bonds à travers l'arène avec explosion à l'atterrissage, orbes d'énergie, rayon.
/// </summary>
public class KnightBoss : BossBase
{
    [Header("Squelette")]
    public Transform hips;
    public Transform torso, head, heartBone, heartMesh, cage;
    public Transform upperR, lowerR, weapon, weaponTip;
    public Transform upperL, lowerL;
    public Transform thighR, shinR, footR, thighL, shinL, footL;
    public Transform elbowR, elbowL, kneeR, kneeL;
    public Transform tassetR, tassetL, tabardF, tabardB;
    public float upperLen = 0.40f, lowerLen = 0.45f, thighLen = 0.58f, shinLen = 0.56f;
    public float hipsHeight = 1.30f, ankleHeight = 0.08f;
    public Vector3 footHomeR = new Vector3(0.22f, 0f, -0.13f), footHomeL = new Vector3(-0.22f, 0f, 0.17f);
    [Tooltip("Échelle du géant (1 = taille humaine, 4,5 ≈ 11 m)")]
    public float giantScale = 6f;
    public float shoulderWiden = 0.145f;
    [Tooltip("Angle avant-bras / lame permis par le poignet (degrés).")]
    public float wristMin = 62f, wristMax = 128f;
    [Tooltip("Part de posture des coups d'épée sur le corps (parades et orbes renvoyées non concernées). 0,5 = deux fois plus de coups.")]
    public float bodyHitPostureScale = 0.5f;
    [Tooltip("Secondes collé au boss avant qu'il ne le balaie d'un revers de main.")]
    public float hugLimit = 2.2f;   // écart d'épaule ajouté par la carrure v3 (unités du modèle)

    [Header("Point faible")]
    public Transform socketShoulderR, socketShoulderL, socketHead, socketHeart;
    public Transform[] cageBars;
    public Light heartLight;
    public HeartPulse pulse;

    [Header("Effets")]
    public Material fxAdditive;
    public Material petalMat, flakeMat, haloMat;

    [Header("Réglages")]
    public float postureDecay = 6f;
    public float postureDecayDelay = 2.5f;
    public float staggerDuration = 5.5f;
    public float collapseDuration = 9f;
    public float[] tempo = { 1f, 1.1f, 1.22f };
    public float[] turnSpeed = { 150f, 190f, 240f };      // °/s : un géant qui pivote vite
    public float[] walkSpeed = { 4.4f, 5.2f, 6.2f };      // m/s
    public Vector2[] cooldown = { new Vector2(0.9f, 1.5f), new Vector2(0.7f, 1.2f), new Vector2(0.45f, 0.95f) };
    public float arenaHalf = 34f;
    public float wakeDistance = 40f;

    public enum Mode { Dormant, Intro, Idle, Attack, Stagger, Recoil, Finisher, Dead }
    public enum Atk { None, Slash, Combo, Thrust, Leap, Kick, Nova, Grab, Wave, Backstep, Bound, Orbs, Laser, Spin, Backhand }

    [Header("Debug")]
    public Mode mode = Mode.Dormant;
    public Atk atk = Atk.None;

    /// <summary>Facteur entre les unités du modèle (poses) et les mètres du monde.</summary>
    public float K => transform.lossyScale.y;
    public bool HeartExposed => core && core.transform.parent == socketHeart;

    public override bool Staggered => mode == Mode.Stagger;
    public override bool CoreOpen => core && core.Targetable && core.gameObject.activeInHierarchy
                                     && (mode == Mode.Idle || mode == Mode.Attack || mode == Mode.Stagger);
    public override bool HandFinisherNow => phase >= 3 && HeartExposed;
    public override Color CoreColor => new Color(0.35f, 0.7f, 1f);
    public override string CoreActionText => HandFinisherNow ? "[Clic]  ARRACHEZ-LUI LE CŒUR" : "[Clic]  FRAPPEZ LE POINT FAIBLE";
    public override string TitleLine => "Prototype  —  Le Chevalier au cœur d'engrenages";
    public override string DeathLine => "Son cœur bat toujours. Le vôtre, plus pour longtemps.";
    public override string VictoryTitle => "CŒUR BRISÉ";

    const int EnvMask = ~((1 << 2) | (1 << 8) | (1 << 9));

    GameManager gm;
    KPose cur, target, snap;
    float modeT, atkT, atkPrevT, cooldownLeft = 1.5f, lastPostureGain, flinch, behindTime, curStagger, sinceBound;
    float hugTime;
    bool introCine, coreRose;
    KnightIntroCinematic cinematic;
    float tellStart = -10f, tellEnd = -10f; bool tellPeril;
    static readonly Color TellRed = new Color(5f, 0.22f, 0.12f), TellWhite = new Color(3.2f, 3.4f, 3.8f);
    float yaw, rootY, strafeSign = 1f, strafeT, spinFrom, spinTo;
    bool roared, hitDone, hitDone2, caught, threw, heartTorn, followUp, collapsing;
    Vector3 moveVel, leapFrom, leapTo, lungeDir;
    float lungeDist, leapHeight;
    Atk lastAtk, lastAtk2;
    float headYaw, headPitchLook, tabardFA, tabardFV, tabardBA, tabardBV;
    KnightWave wave;
    KnightFX.Marker landMarker;
    KnightFX.Beam beam;
    KnightFX.Orb[] orbs;
    int orbCount;
    float beamYaw0, beamYaw1, beamPitch, beamSide = 1f;

    class Foot
    {
        public Transform t;
        public Vector3 home, planted, from, to;
        public float stepT = 1f;
        public bool stepping;
    }
    Foot fR, fL;

    // ================================================================== cycle de vie

    void Awake()
    {
        if (giantScale > 0f) transform.localScale = Vector3.one * giantScale;
    }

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
        core.MoveTo(CurrentSocket(), Vector3.zero, 0.01f, false);
        if (pulse) { pulse.bpm = 38f; pulse.glow = 0.35f; }
        ApplyPose(1f);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        Vector3 prevPos = transform.position;
        UpdateTell();

        Vector3 pp = gm.player.transform.position;
        Vector3 toP = Flat(pp - transform.position);
        float dist = toP.magnitude;
        float angle = Vector3.SignedAngle(transform.forward, toP, Vector3.up);
        behindTime = (Mathf.Abs(angle) > 100f && dist < 3.2f * K) ? behindTime + dt : Mathf.Max(0f, behindTime - dt * 2f);
        hugTime = dist < 1.5f * K ? hugTime + dt : Mathf.Max(0f, hugTime - dt * 1.5f);
        flinch = Mathf.Max(0f, flinch - dt * 5f);
        modeT += dt;
        sinceBound += dt;

        if (mode != Mode.Stagger && mode != Mode.Dead && mode != Mode.Finisher && Time.time - lastPostureGain > postureDecayDelay)
            posture = Mathf.Max(0f, posture - postureDecay * dt);

        target = IdlePose();
        switch (mode)
        {
            case Mode.Dormant:
                target = KneelPose(true);
                if (gm.Playing && aiEnabled && (dist < wakeDistance || gm.runTime > 12f))
                {
                    SetMode(Mode.Intro);
                    introCine = !KnightIntroCinematic.Skip;
                    if (introCine)
                    {
                        // le cœur attend dans sa cage : la cinématique le montre monter dans l'épaule droite
                        if (core) core.MoveTo(socketHeart, Vector3.zero, 0.01f, false);
                        if (!cinematic) cinematic = gameObject.AddComponent<KnightIntroCinematic>();
                        cinematic.Play(this);
                    }
                }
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
        if (mode == Mode.Attack && m != Mode.Attack) StopAttackFX();
        mode = m;
        modeT = 0f;
        snap = cur;
    }

    void StopAttackFX()
    {
        if (beam) beam.Stop();
        if (landMarker) landMarker.Hide();
        if (orbs != null) foreach (var o in orbs) if (o && o.Held) o.Fizzle();
    }

    // ================================================================== modes

    void UpdateIntro(Vector3 toP, float dt)
    {
        // Il se relève lentement, arrache son épée du sol, puis son cœur s'emballe.
        // En cinématique, le même enchaînement est étiré pour laisser voir le cœur monter dans l'épaule.
        float riseA = introCine ? 0.8f : 0.2f, riseD = introCine ? 2.8f : 1.8f;
        float roarA = introCine ? 7.4f : 2.0f, roarB = introCine ? 8.9f : 3.5f, roarAt = introCine ? 7.6f : 2.2f;
        float end = introCine ? KnightIntroCinematic.Length : 4.2f;
        float rise = Mathf.SmoothStep(0f, 1f, (modeT - riseA) / riseD);
        float roar = Mathf.SmoothStep(0f, 1f, (modeT - roarA) / 0.35f) * (1f - Mathf.SmoothStep(0f, 1f, (modeT - roarB) / 0.6f));
        if (introCine && !coreRose && modeT > 3.6f) { coreRose = true; if (core) core.MoveTo(socketShoulderR, Vector3.zero, 2.0f, false); if (pulse) pulse.Surge(1.2f); }
        if (modeT > (introCine ? roarA - 0.4f : 1.2f)) TurnToward(toP, 90f * dt);
        target = KPose.Lerp(KPose.Lerp(KneelPose(true), IdlePose(), rise), RoarPose(), roar);
        if (!roared && modeT > roarAt)
        {
            roared = true;
            SoundBank.PlayAt("roar", head.position, 1f, 1.2f, 0.4f);
            ShakeByDistance(head.position, 0.45f);
            if (pulse) pulse.Surge(1.5f);
            Burst(heartBone.position, 0.4f);
            gm.hud.ShowBoss();
            // l'objectif est montré par la cinématique (cœur dans l'épaule, cibles allumées), plus par du texte
        }
        if (pulse) pulse.glow = Mathf.Lerp(0.35f, 1f, rise);
        if (modeT > end) { if (introCine && core && !coreRose) core.MoveTo(socketShoulderR, Vector3.zero, 0.3f, false); coreRose = true; SetMode(Mode.Idle); cooldownLeft = 0.5f; }
    }

    /// <summary>Le joueur passe la cinématique : le cœur file à l'épaule et le cri part tout de suite.</summary>
    public void SkipIntro()
    {
        if (mode != Mode.Intro || !introCine) return;
        if (core && !coreRose) { coreRose = true; core.MoveTo(socketShoulderR, Vector3.zero, 0.3f, false); }
        if (modeT < 7.3f) modeT = 7.3f;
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
            if (dist > 2.0f * K) dir = toP.normalized;
            if (dist > 1.6f * K && dist < 3.6f * K)
            {
                // il tourne autour du joueur, comme un escrimeur qui cherche l'ouverture
                strafeT -= dt;
                if (strafeT <= 0f) { strafeT = Random.Range(1.2f, 2.6f); strafeSign = Random.value < 0.5f ? -1f : 1f; }
                Vector3 side = Vector3.Cross(Vector3.up, toP.normalized) * strafeSign;
                dir = (dir * 0.5f + side).normalized;
                speed *= 0.55f;
            }
            if (dist > 6f * K) speed *= 1.4f;
            if (dir.sqrMagnitude > 0.01f) transform.position += Steer(dir, 0.8f * K) * speed * dt;
        }

        cooldownLeft -= dt;
        if (cooldownLeft <= 0f && playerAlive && gm.Playing) ChooseAttack(dist, angle);
    }

    void ChooseAttack(float dist, float angle)
    {
        float feetY = gm.player.transform.position.y;
        float d = dist / K;                     // distance en unités du modèle (1 ≈ 4,5 m)
        float r = Random.value;
        float aa = Mathf.Abs(angle);
        Atk a = Atk.None;

        // collé à ses jambes : il le balaie d'un revers de la main gauche (imparable) pour le renvoyer au parcours
        if (hugTime > hugLimit && lastAtk != Atk.Backhand && aa < 150f) a = Atk.Backhand;
        else if (behindTime > 0.45f) a = r < 0.6f ? Atk.Spin : (phase >= 2 ? Atk.Nova : Atk.Backstep);
        else if (followUp && d > 2.6f)
        {
            // le joueur a fui l'explosion : il le punit à distance pendant qu'il revient
            a = phase >= 2 && r < 0.5f ? Atk.Laser : Atk.Orbs;
        }
        else if (d < 1.2f) a = r < 0.4f ? Atk.Backhand : r < 0.65f ? Atk.Kick : r < 0.85f ? (phase >= 2 ? Atk.Nova : Atk.Spin) : Atk.Backstep;
        else if (d < 2.9f && aa < 70f)
        {
            float wS = 4f, wC = 3f, wN = phase >= 2 ? 1.2f : 0f, wG = phase >= 3 ? 2f : 0f, wK = 1f;
            if (lastAtk == Atk.Slash && lastAtk2 == Atk.Slash) wS = 0f;
            if (lastAtk == Atk.Combo) wC *= 0.4f;
            if (feetY > 2.5f) { wS += 2f; wG = 0f; }
            float k = Random.value * (wS + wC + wN + wG + wK);
            a = k < wS ? Atk.Slash : k < wS + wC ? Atk.Combo : k < wS + wC + wN ? Atk.Nova : k < wS + wC + wN + wG ? Atk.Grab : Atk.Kick;
        }
        else if (aa > 70f && d < 1.6f) a = r < 0.55f ? Atk.Backhand : Atk.Spin;
        else if (aa > 70f && d < 2.9f) a = Atk.Spin;
        else if (d < 6f)
        {
            float wT = 3f, wL = 2.5f, wW = phase >= 2 ? 2f : 0f, wO = 1.5f, wR = phase >= 2 ? 1.5f : 0f, wB = sinceBound > 10f ? 1.5f : 0f;
            float k = Random.value * (wT + wL + wW + wO + wR + wB);
            a = k < wT ? Atk.Thrust : (k -= wT) < wL ? Atk.Leap : (k -= wL) < wW ? Atk.Wave : (k -= wW) < wO ? Atk.Orbs : (k -= wO) < wR ? Atk.Laser : Atk.Bound;
            if (aa > 50f && (a == Atk.Thrust || a == Atk.Wave)) a = Atk.None;
        }
        else
        {
            // loin : il bondit sur le joueur, ou le harcèle d'orbes et de rayons
            float wB = 3f, wO = 2f, wR = phase >= 2 ? 2f : 0f;
            if (lastAtk == Atk.Bound) wB = 0.5f;
            float k = Random.value * (wB + wO + wR);
            a = k < wB ? Atk.Bound : k < wB + wO ? Atk.Orbs : Atk.Laser;
        }

        if (a == Atk.None) { cooldownLeft = 0.2f; return; }
        followUp = false;
        StartAttack(a);
    }

    public void StartAttack(Atk a)
    {
        SetMode(Mode.Attack);
        atk = a;
        atkT = atkPrevT = 0f;
        hitDone = hitDone2 = caught = threw = false;
        lastAtk2 = lastAtk;
        lastAtk = a;
        lungeDist = 0f;
        orbCount = 0;
        if (a == Atk.Bound) sinceBound = 0f;
        if (a == Atk.Backhand) hugTime = 0f;
    }

    void UpdateAttack(Vector3 toP, float dt)
    {
        float tp = tempo[phase - 1];
        atkPrevT = atkT;
        atkT += dt * tp;
        if (Tracking()) TurnToward(toP, turnSpeed[phase - 1] * 0.85f * dt);
        target = AttackPose(atkT);
        AttackMotion(dt, tp);
        AttackEvents(tp);
        if (mode == Mode.Attack && atkT >= Duration(atk))
        {
            rootY = 0f;
            Atk done = atk;
            SetMode(Mode.Idle);
            Vector2 cd = cooldown[phase - 1];
            cooldownLeft = Random.Range(cd.x, cd.y);
            if (done == Atk.Backstep) cooldownLeft = 0.1f;
            if (done == Atk.Bound) { followUp = true; cooldownLeft = 0.25f; }
            if (caught) ReleasePlayer(false);
            atk = Atk.None;
        }
    }

    void UpdateStagger()
    {
        float k = Mathf.SmoothStep(0f, 1f, modeT / 0.5f);
        float rise = Mathf.SmoothStep(0f, 1f, (modeT - (curStagger - 1.1f)) / 1.1f);
        target = KPose.Lerp(KPose.Lerp(snap, StaggerPose(), k), IdlePose(), rise);
        if (collapsing && modeT > 0.9f && core && !core.gameObject.activeSelf)
        {
            // la tête a cédé : le cœur se découvre, il n'attend plus que la main du purificateur
            core.gameObject.SetActive(true);
            core.transform.position = heartBone.position;
            core.MoveTo(socketHeart, Vector3.zero, 0.5f, false);
            gm.hud.PhaseMessage("IL S'EFFONDRE", "Son cœur est à nu. Approchez-vous et arrachez-le avec votre main.");
            if (pulse) pulse.Surge(2f);
        }
        if (modeT >= curStagger)
        {
            posture = 0f;
            collapsing = false;
            if (!core.gameObject.activeSelf) core.gameObject.SetActive(true);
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
        if (modeT < 0.5f) transform.position -= transform.forward * 1.6f * K * dt;

        if (!roared && modeT > 0.4f)
        {
            roared = true;
            SoundBank.PlayAt("roar", head.position, 1f, phase == 3 ? 1.1f : 1.2f, 0.4f);
            SoundBank.PlayAt("break", heartBone.position, 0.9f, 1.0f, 0.4f);
            ShakeByDistance(transform.position, 0.6f);
            BreakCage(phase == 2 ? 2 : cageBars.Length);
            Burst(heartBone.position, 0.45f);
            Nova(2.4f * K, false);
            if (pulse) { pulse.Surge(2f); pulse.bpm = phase == 2 ? 62f : 92f; pulse.rune = phase >= 2 ? 1f : 0f; }
            string hint = phase == 2
                ? "L'énergie passe à son épaule gauche. Il lance maintenant des rayons : glissez dessous ou sautez."
                : "L'énergie monte à sa tête. Frappez-la, ou brisez sa posture, puis arrachez-lui le cœur.";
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
        // il s'affaisse à genoux, buste et tête tombés : la main droite lâche l'épée au sol, la gauche s'appuie par terre
        KPose dead = KneelPose(true);
        dead.hipsY = -0.62f; dead.torsoPitch = 50f; dead.headPitch = 45f;
        dead.handR = new Vector3(0.5f, 0.42f, 0.5f); dead.weaponDir = new Vector3(0.3f, -0.12f, 0.95f);
        dead.handL = new Vector3(-0.42f, 0.25f, 0.55f); dead.twoHand = 0f;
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
        flinch = Mathf.Max(flinch, 0.25f);
        AddPosture(amount * bodyHitPostureScale);
    }

    /// <summary>Une orbe renvoyée par une parade lui revient dans la poitrine.</summary>
    public void OnOrbReflected(float amount)
    {
        flinch = 1f;
        AddPosture(amount);
    }

    void AddPosture(float a)
    {
        if (mode == Mode.Stagger || mode == Mode.Recoil || mode == Mode.Dead || mode == Mode.Dormant || mode == Mode.Finisher) return;
        posture += a;
        lastPostureGain = Time.time;
        if (posture >= maxPosture) StartStagger();
    }

    void StartStagger(bool collapse = false)
    {
        posture = maxPosture;
        if (caught) ReleasePlayer(false);
        atk = Atk.None;
        rootY = 0f;
        collapsing = collapse;
        curStagger = collapse ? collapseDuration : staggerDuration;
        SetMode(Mode.Stagger);
        gm.hud.ClearWarnings();
        if (!collapse) gm.hud.BreakText();
        SoundBank.Play2D("break", 1f);
        SoundBank.PlayAt("impact", transform.position, 1f, 0.6f, 0.4f);
        gm.SlowMo(0.35f, 0.45f);
        gm.fx.Sparks(torso.position + transform.forward * 0.4f * K, transform.forward, 40, 10f, true, 0.06f);
        ShakeByDistance(transform.position, 0.6f);
        if (!collapse) core.MoveTo(socketHeart, Vector3.zero, 0.5f, false);
    }

    public override void OnExecutionStart()
    {
        gm.hud.ClearWarnings();
        if (caught) ReleasePlayer(false);
        StopAttackFX();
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
            if (heartTorn)
            {
                SetMode(Mode.Dead);
                gm.hud.HideBoss();
                return;
            }
            // la tête est frappée : il s'effondre, le cœur se découvre (voir UpdateStagger)
            StartStagger(true);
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
        StopAttackFX();
        heartTorn = true;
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
        KPose p = StaggerPose();
        Vector3 toward = transform.InverseTransformPoint(gm.player.cameraHolder.position);
        if (stage == 0)
        {
            p.torsoPitch = 34f; p.headPitch = -18f;
            if (pulse) { pulse.bpm = 150f; pulse.Surge(3f); }
        }
        else if (stage == 1)
        {
            p.torsoPitch = 56f; p.headPitch = 20f; p.hipsY -= 0.04f;
            if (pulse) { pulse.glow = 0.25f; pulse.rune = 0f; pulse.bpm = 30f; }
        }
        else
        {
            p.torsoPitch = 44f; p.headPitch = -6f;
            p.handL = Vector3.Lerp(new Vector3(-0.2f, 0.75f, 0.5f), toward, 0.55f);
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
    /// <summary>Débogage (bot de captures) : replace le chevalier sans passer par l'IA.</summary>
    public void Warp(Vector3 pos, float newYaw) { transform.position = pos; yaw = newYaw; transform.rotation = Quaternion.Euler(0f, yaw, 0f); }
    public void ForceIdle() { rootY = 0f; StopAttackFX(); atk = Atk.None; SetMode(Mode.Idle); cooldownLeft = 999f; followUp = false; }
    /// <summary>Rend la main à l'IA après un ForceIdle (premier coup après un court délai).</summary>
    public void ResumeAI(float delay = 0.8f) { aiEnabled = true; cooldownLeft = delay; }

    // ================================================================== attaques

    public float Duration(Atk a)
    {
        switch (a)
        {
            case Atk.Slash: return 2.0f;
            case Atk.Combo: return 3.2f;
            case Atk.Thrust: return 2.2f;
            case Atk.Leap: return 2.7f;
            case Atk.Kick: return 1.5f;
            case Atk.Nova: return 2.5f;
            case Atk.Grab: return caught ? 2.9f : 2.3f;
            case Atk.Wave: return 2.1f;
            case Atk.Backstep: return 0.9f;
            case Atk.Bound: return 4.4f;
            case Atk.Orbs: return 2.9f;
            case Atk.Laser: return 3.7f;
            case Atk.Spin: return 1.7f;
            case Atk.Backhand: return 1.6f;
        }
        return 1f;
    }

    /// <summary>Instant d'impact (repère de l'attaque), pour le bot de test.</summary>
    public static float ImpactTime(Atk a)
    {
        switch (a)
        {
            case Atk.Slash: return 0.92f;
            case Atk.Combo: return 2.3f;
            case Atk.Thrust: return 1.08f;
            case Atk.Leap: return 1.3f;
            case Atk.Kick: return 0.72f;
            case Atk.Nova: return 1.35f;
            case Atk.Grab: return 0.85f;
            case Atk.Wave: return 0.95f;
            case Atk.Bound: return 2.05f;
            case Atk.Orbs: return 1.35f;
            case Atk.Laser: return 1.35f;
            case Atk.Spin: return 0.62f;
            case Atk.Backhand: return 0.7f;
        }
        return 0.5f;
    }

    bool Tracking()
    {
        float t = atkT;
        switch (atk)
        {
            case Atk.Slash: return t < 0.72f;
            case Atk.Combo: return t < 0.6f || (t > 0.92f && t < 1.15f) || (t > 1.5f && t < 2.05f);
            case Atk.Thrust: return t < 0.82f;
            case Atk.Leap: return t < 0.52f;
            case Atk.Kick: return t < 0.4f;
            case Atk.Nova: return t < 0.5f;
            case Atk.Grab: return t < 0.62f;
            case Atk.Wave: return t < 0.78f;
            case Atk.Backstep: return true;
            case Atk.Bound: return t < 0.7f;
            case Atk.Orbs: return true;
            case Atk.Laser: return t < 1.05f;
            case Atk.Spin: return false;
            case Atk.Backhand: return t < 0.45f;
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
                if (Cross(0.92f)) { HitSector(0f, 75f, 0.2f, 2.6f, 0f, 1.2f, 26f, 20f, false, 8f); GroundFX(weaponTip.position, 1.2f * K * 0.5f, false); }
                break;
            case Atk.Combo:
                if (Cross(0.05f)) Warn(weaponTip, 0.78f, false, tp);
                if (Cross(0.78f - g)) Glint(false);
                if (Cross(0.66f)) Whoosh();
                if (Cross(0.78f)) HitSector(0f, 85f, 0.2f, 2.6f, 0f, 0.7f, 20f, 14f, false, 6f);
                if (Cross(0.92f)) Warn(weaponTip, 1.30f, false, tp);
                if (Cross(1.30f - g)) Glint(false);
                if (Cross(1.18f)) Whoosh();
                if (Cross(1.30f)) HitSector(0f, 85f, 0.2f, 2.6f, 0f, 0.7f, 20f, 14f, false, 6f);
                if (Cross(1.5f)) Warn(weaponTip, 2.30f, false, tp);
                if (Cross(2.30f - g)) Glint(false);
                if (Cross(2.17f)) Whoosh();
                if (Cross(2.30f)) { HitBox(new Vector3(-0.5f, 0f, 0.2f), new Vector3(0.5f, 1.2f, 2.5f), 34f, 24f, false, 10f); GroundFX(weaponTip.position, 0.7f * K, true); }
                break;
            case Atk.Thrust:
                if (Cross(0.05f)) Warn(weaponTip, 1.05f, true, tp);
                if (Cross(1.05f - g)) Glint(true);
                if (Cross(0.85f))
                {
                    lungeDir = transform.forward;
                    float d = Flat(gm.player.transform.position - transform.position).magnitude;
                    lungeDist = Mathf.Clamp(d - 2.0f * K, 0.5f * K, 4.2f * K);
                    Whoosh();
                }
                if (!hitDone && atkT > 0.95f && atkT < 1.25f)
                {
                    Vector3 lp = Local(gm.player.transform.position);
                    if (Mathf.Abs(lp.x) < 0.42f && lp.z > -0.2f && lp.z < 2.5f && lp.y < 0.9f && lp.y + gm.player.Height / K > 0.02f)
                    {
                        hitDone = true;
                        DeliverHit(38f, 0f, true, transform.forward * 14f + Vector3.up * 4f);
                    }
                }
                break;
            case Atk.Leap:
                if (Cross(0.05f)) { Warn(head, 1.3f, true, tp); SoundBank.PlayAt("roar", head.position, 0.7f, 1.4f, 0.4f); }
                if (Cross(0.55f))
                {
                    Vector3 to = gm.player.transform.position;
                    PrepareJump(to, 0.7f * K, 4.2f * K, 1.1f * K);
                    SoundBank.PlayAt("knight_lift", transform.position, 1f, 0.8f, 0.5f);
                    gm.fx.Dust(transform.position, 14, 0.6f * K, 1.2f);
                }
                if (Cross(1.3f - g)) Glint(true);
                if (Cross(1.3f))
                {
                    Vector3 c = transform.TransformPoint(0f, 0f, 1.0f);
                    HitCircleAt(c, 1.8f * K, 36f, 13f, 3.2f);
                    GroundFX(c, 1.8f * K, true);
                }
                break;
            case Atk.Kick:
                // piétinement : il lève le pied et l'écrase devant lui
                if (Cross(0.05f)) Warn(footR, 0.72f, false, tp);
                if (Cross(0.72f - g)) Glint(false, footR);
                if (Cross(0.72f))
                {
                    Vector3 c = footR.position; c.y = 0f;
                    HitCircleAt(c, 0.75f * K, 22f, 10f, 2.4f, 12f, false);
                    GroundFX(c, 1.3f * K, false);
                    ShakeByDistance(c, 0.5f);
                }
                break;
            case Atk.Nova:
                if (Cross(0.05f)) { Warn(heartBone, 1.35f, true, tp); SoundBank.PlayAt("roar", head.position, 0.8f, 1.4f, 0.4f); }
                if (Cross(0.3f) && pulse) pulse.Surge(1.4f);
                if (Cross(1.35f - g)) Glint(true, heartBone);
                if (Cross(1.35f)) Nova(2.8f * K, true);
                break;
            case Atk.Grab:
                if (Cross(0.05f)) Warn(lowerL, 0.85f, true, tp);
                if (Cross(0.85f - g)) Glint(true, lowerL);
                if (Cross(0.85f)) TryGrab();
                if (caught)
                {
                    HoldPlayer();
                    if (Cross(1.35f)) { if (pulse) pulse.Surge(2f); SoundBank.PlayAt("hum", heartBone.position, 1f, 1.4f, 0.4f); gm.player.camFX.Shake(0.35f); gm.hud.Hurt(0.6f); }
                    if (Cross(1.9f)) ReleasePlayer(true);
                }
                break;
            case Atk.Wave:
                if (Cross(0.05f)) Warn(weaponTip, 0.95f, true, tp);
                if (Cross(0.95f - g)) Glint(true);
                if (Cross(0.85f)) Whoosh();
                if (Cross(0.95f)) LaunchWave();
                break;
            case Atk.Spin:
                // demi-tour éclair, l'épée rase le sol : sauter ou esquiver
                if (Cross(0.05f)) { Warn(weaponTip, 0.62f, false, tp); SoundBank.PlayAt("roar", head.position, 0.6f, 1.5f, 0.4f); }
                if (Cross(0.62f - g)) Glint(false);
                if (Cross(0.45f)) Whoosh();
                if (!hitDone && Cross(0.62f)) { hitDone = HitSector(0f, 110f, 0.2f, 2.7f, 0f, 0.65f, 24f, 16f, false, 9f); }
                break;
            case Atk.Backhand:
                // revers de la main gauche au ras du sol : imparable, il éjecte loin le joueur collé à lui
                if (Cross(0.05f)) { Warn(lowerL, 0.7f, true, tp); SoundBank.PlayAt("roar", head.position, 0.5f, 1.7f, 0.4f); }
                if (Cross(0.7f - g)) Glint(true, lowerL);
                if (Cross(0.55f)) Whoosh();
                if (!hitDone && Cross(0.7f))
                {
                    hitDone = HitSector(-25f, 110f, 0f, 2.1f, 0f, 0.7f, 18f, 0f, true, 22f);
                    Vector3 c = lowerL.position; c.y = 0f;
                    GroundFX(c, 0.9f * K, true);
                    ShakeByDistance(c, 0.25f);
                }
                break;
            case Atk.Bound: BoundEvents(tp, g); break;
            case Atk.Orbs: OrbEvents(tp); break;
            case Atk.Laser: LaserEvents(tp); break;
        }
    }

    // ---- grand bond : il traverse l'arène et retombe dans une explosion d'énergie

    void BoundEvents(float tp, float g)
    {
        if (Cross(0.05f))
        {
            Warn(head, 2.05f, true, tp);
            SoundBank.PlayAt("roar", head.position, 1f, 1.1f, 0.3f);
            if (pulse) pulse.Surge(1.5f);
        }
        if (Cross(0.78f))
        {
            // vise l'endroit où sera le joueur, sans retomber dans un mur
            Vector3 pp = gm.player.transform.position;
            Vector3 v = gm.player.GetComponent<CharacterController>() ? gm.player.GetComponent<CharacterController>().velocity : Vector3.zero;
            Vector3 aim = pp + Flat(v) * 0.5f;
            PrepareJump(aim, 0f, 30f, 0f);
            leapHeight = Mathf.Lerp(7f, 15f, Mathf.Clamp01(Flat(leapTo - leapFrom).magnitude / 25f));
            if (!landMarker) landMarker = KnightFX.Marker.Create(fxAdditive);
            landMarker.Show(leapTo, 2.5f * K, (2.05f - 0.8f) / tp);
            SoundBank.PlayAt("knight_lift", transform.position, 1f, 0.7f, 0.4f);
            SoundBank.PlayAt("impact", transform.position, 0.8f, 0.5f, 0.4f);
            gm.fx.Dust(transform.position, 24, 0.9f * K, 1.6f);
            ShakeByDistance(transform.position, 0.35f);
        }
        if (Cross(2.05f - g)) Glint(true, heartBone);
        if (Cross(2.05f))
        {
            if (landMarker) landMarker.Hide();
            Vector3 c = transform.position; c.y = 0f;
            HitCircleAt(c, 2.5f * K, 45f, 18f, 5f, 0f, true);
            BlueRing(c, 2.8f * K, 0.7f);
            BlueRing(c, 1.4f * K, 0.4f);
            GroundFX(c, 2.4f * K, true);
            gm.fx.Shockwave(c + Vector3.up * 0.3f, 2.4f * K, 0.6f);
            gm.fx.Flash(c + Vector3.up * 3f, new Color(0.4f, 0.7f, 1f), 12f, 40f, 0.6f);
            PetalBurst.Spawn(c + Vector3.up * 1.5f, petalMat, flakeMat, haloMat, 0.55f);
            SoundBank.PlayAt("impact", c, 1f, 0.55f, 0.2f);
            SoundBank.PlayAt("break", c, 0.8f, 0.6f, 0.3f);
            ShakeByDistance(c, 1.1f);
            gm.SlowMo(0.6f, 0.15f);
        }
    }

    /// <summary>Calcule leapFrom / leapTo vers aim, à distance stopShort du point visé, sans finir dans un obstacle.</summary>
    void PrepareJump(Vector3 aim, float stopShort, float maxLen, float minLen)
    {
        leapFrom = transform.position;
        Vector3 d = Flat(aim - leapFrom);
        float len = Mathf.Clamp(d.magnitude - stopShort, minLen, maxLen);
        Vector3 dir = d.sqrMagnitude > 0.01f ? d.normalized : transform.forward;
        float lim = arenaHalf - 0.6f * K;
        float r = 0.35f * K;
        while (len > 0.5f)
        {
            Vector3 p = leapFrom + dir * len;
            bool inside = Mathf.Abs(p.x) < lim && Mathf.Abs(p.z) < lim;
            if (inside && !Physics.CheckSphere(p + Vector3.up * (r + 2.4f), r, EnvMask, QueryTriggerInteraction.Ignore)) break;
            len -= 0.8f;
        }
        leapTo = leapFrom + dir * Mathf.Max(0f, len);
        leapTo.y = 0f;
        yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
        leapHeight = 0.6f * K;
    }

    // ---- orbes d'énergie : elles sortent du cœur et chassent le joueur (on peut les parer)

    void OrbEvents(float tp)
    {
        int n = phase == 1 ? 3 : phase == 2 ? 4 : 6;
        if (orbs == null || orbs.Length < 6)
        {
            orbs = new KnightFX.Orb[6];
            for (int i = 0; i < orbs.Length; i++) orbs[i] = KnightFX.Orb.Create(haloMat, fxAdditive);
        }
        if (Cross(0.05f)) { Warn(heartBone, 1.35f, false, tp); SoundBank.PlayAt("hum", heartBone.position, 1f, 1.1f, 0.3f); if (pulse) pulse.Surge(1.2f); }
        // elles naissent une à une devant la poitrine et tournent autour de la main
        for (int i = 0; i < n; i++)
        {
            float tb = 0.35f + i * 0.09f;
            if (Cross(tb))
            {
                orbs[i].Hold(this, i, n);
                gm.fx.Flash(heartBone.position + transform.forward * 0.3f * K, new Color(0.4f, 0.7f, 1f), 3f, 10f, 0.2f);
                SoundBank.PlayAt("glint", heartBone.position, 0.6f, 1.6f + i * 0.08f, 0.4f);
            }
            float tl = 1.35f + i * 0.13f;
            if (Cross(tl))
            {
                float speed = phase == 1 ? 17f : phase == 2 ? 19f : 21f;
                orbs[i].Launch(gm.player.cameraHolder.position - Vector3.up * 0.4f, speed, phase >= 3 ? 70f : 50f);
                SoundBank.PlayAt("swing", orbs[i].transform.position, 0.8f, 1.7f, 0.5f);
            }
        }
    }

    /// <summary>Où une orbe tenue flotte (autour de la main gauche levée).</summary>
    public Vector3 OrbHoldPoint(int i, int n)
    {
        Vector3 hand = lowerL.position + lowerL.forward * lowerLen * K;
        float a = i / (float)Mathf.Max(1, n) * Mathf.PI * 2f + Time.time * 3.2f;
        Vector3 r = transform.right * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a);
        return hand + transform.forward * 0.25f * K + r * 0.28f * K;
    }

    /// <summary>Une orbe touche le joueur (parable : non périlleuse).</summary>
    public HitOutcome OrbHit(Vector3 at, Vector3 dir)
    {
        var hit = new AttackHit { damage = 16f, posture = 10f, perilous = false, source = at - dir * 2f, knockback = Flat(dir).normalized * 6f + Vector3.up * 2f };
        return gm.playerCombat.ReceiveAttack(hit);
    }

    // ---- rayon : il ouvre la visière et balaie le sol d'un faisceau (glisser dessous, sauter, esquiver)

    void LaserEvents(float tp)
    {
        if (!beam) beam = KnightFX.Beam.Create(fxAdditive, haloMat);
        Vector3 eye = EyePoint();
        if (Cross(0.05f))
        {
            Warn(head, 1.35f, true, tp);
            SoundBank.PlayAt("hum", head.position, 1f, 0.9f, 0.3f);
            beam.Charge(eye);
            beamSide = Random.value < 0.5f ? -1f : 1f;
        }
        Vector3 pp = gm.player.transform.position;
        if (atkT < 1.35f)
        {
            // il cible le joueur (un fil fin trahit la visée), puis fige l'angle de départ du balayage
            // à 1,35 m du sol : on passe dessous en glissant, ou par-dessus en sautant
            Vector3 aimAt = pp + Vector3.up * 1.35f;
            beam.Aim(eye, aimAt, Mathf.Clamp01(atkT / 1.3f));
            Vector3 d = aimAt - eye;
            float yw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            beamYaw0 = yw - 32f * beamSide; beamYaw1 = yw + 32f * beamSide;
            beamPitch = -Mathf.Atan2(d.y, Flat(d).magnitude) * Mathf.Rad2Deg;
        }
        if (Cross(1.35f - 0.3f * tp)) Glint(true, head);
        if (Cross(1.35f))
        {
            SoundBank.PlayAt("execute", eye, 0.8f, 0.6f, 0.3f);
            SoundBank.PlayAt("hum", eye, 1f, 0.7f, 0.3f);
            ShakeByDistance(eye, 0.3f);
        }
        if (atkT >= 1.35f && atkT < 2.55f)
        {
            float k = Mathf.SmoothStep(0f, 1f, (atkT - 1.35f) / 1.2f);
            float yw = Mathf.LerpAngle(beamYaw0, beamYaw1, k);
            Vector3 dir = Quaternion.Euler(beamPitch, yw, 0f) * Vector3.forward;
            float len = 60f;
            Vector3 end = eye + dir * len;
            if (Physics.Raycast(eye, dir, out RaycastHit h, len, EnvMask, QueryTriggerInteraction.Ignore)) { end = h.point; len = h.distance; }
            else if (dir.y < -0.01f) { float tg = -eye.y / dir.y; if (tg < len) { len = tg; end = eye + dir * tg; } }
            beam.Fire(eye, end, 1f - Mathf.SmoothStep(0f, 1f, (atkT - 2.4f) / 0.15f));
            if (Random.value < 0.6f) gm.fx.Dust(end, 2, 0.6f, 0.8f);
            if (Random.value < 0.25f) gm.fx.Sparks(end, Vector3.up, 6, 8f, false, 0.05f);
            // touche le joueur si le faisceau traverse sa capsule
            if (!hitDone)
            {
                Vector3 a = pp + Vector3.up * 0.3f, b = pp + Vector3.up * (gm.player.Height - 0.2f);
                if (SegSegDist(eye, end, a, b) < 0.45f)
                {
                    hitDone = true;
                    DeliverHit(32f, 0f, true, Flat(dir).normalized * 10f + Vector3.up * 4f);
                    gm.fx.Flash(pp + Vector3.up, new Color(0.4f, 0.7f, 1f), 6f, 8f, 0.3f);
                }
            }
        }
        else if (atkT >= 2.55f) beam.Stop();
    }

    Vector3 EyePoint() => head.TransformPoint(new Vector3(0f, 0.19f, 0.13f));

    static float SegSegDist(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2)
    {
        Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
        float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
        float s, t;
        float c = Vector3.Dot(d1, r), b = Vector3.Dot(d1, d2);
        float denom = a * e - b * b;
        s = denom > 1e-6f ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
        t = (b * s + f) / Mathf.Max(e, 1e-6f);
        if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / Mathf.Max(a, 1e-6f)); }
        else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / Mathf.Max(a, 1e-6f)); }
        return ((p1 + d1 * s) - (p2 + d2 * t)).magnitude;
    }

    void AttackMotion(float dt, float tp)
    {
        float t = atkT;
        Vector3 f = transform.forward;
        switch (atk)
        {
            case Atk.Slash: Lunge(f, t, 0.78f, 1.0f, 0.5f * K, dt, tp); break;
            case Atk.Combo:
                Lunge(f, t, 0.66f, 0.82f, 0.3f * K, dt, tp);
                Lunge(f, t, 1.18f, 1.34f, 0.3f * K, dt, tp);
                Lunge(f, t, 2.18f, 2.34f, 0.6f * K, dt, tp);
                break;
            case Atk.Thrust:
                if (lungeDist > 0f) Lunge(lungeDir, t, 0.88f, 1.12f, lungeDist, dt, tp);
                break;
            case Atk.Leap: Jump(t, 0.6f, 1.3f); break;
            case Atk.Bound: Jump(t, 0.8f, 2.05f); break;
            case Atk.Grab: Lunge(f, t, 0.7f, 0.88f, 0.6f * K, dt, tp); break;
            case Atk.Wave: Lunge(f, t, 0.85f, 1.0f, 0.3f * K, dt, tp); break;
            case Atk.Kick: Lunge(f, t, 0.55f, 0.72f, 0.25f * K, dt, tp); break;
            case Atk.Backhand: Lunge(f, t, 0.5f, 0.7f, 0.15f * K, dt, tp); break;
            case Atk.Spin:
            {
                // demi-tour éclair vers le joueur, l'épée en avant
                if (Cross(0.3f))
                {
                    Vector3 toP = Flat(gm.player.transform.position - transform.position);
                    spinFrom = yaw; spinTo = Mathf.Atan2(toP.x, toP.z) * Mathf.Rad2Deg;
                }
                if (t >= 0.3f && t <= 0.7f) yaw = Mathf.LerpAngle(spinFrom, spinTo, Mathf.SmoothStep(0f, 1f, (t - 0.3f) / 0.4f));
                break;
            }
            case Atk.Backstep:
            {
                float v = Mathf.Sin(Mathf.Clamp01((t - 0.1f) / 0.5f) * Mathf.PI) * 3.4f * K;
                Vector3 back = -f;
                if (!Physics.SphereCast(transform.position + Vector3.up * 1.2f * K, 0.4f * K, back, out _, 0.6f * K, EnvMask, QueryTriggerInteraction.Ignore))
                    transform.position += back * v * dt * tp;
                break;
            }
        }
    }

    void Jump(float t, float a, float b)
    {
        if (t >= a && t <= b)
        {
            float k = Mathf.Clamp01((t - a) / (b - a));
            Vector3 p = Vector3.Lerp(leapFrom, leapTo, Mathf.SmoothStep(0f, 1f, k));
            transform.position = new Vector3(p.x, transform.position.y, p.z);
            rootY = 4f * leapHeight * k * (1f - k);
        }
        else
        {
            if (rootY > 0f && t > b) { Vector3 p = transform.position; p.x = leapTo.x; p.z = leapTo.z; transform.position = p; }
            rootY = 0f;
        }
    }

    void Lunge(Vector3 dir, float t, float a, float b, float distance, float dt, float tp)
    {
        if (t < a || t > b) return;
        float speed = distance / (b - a) * Mathf.PI * 0.5f * Mathf.Sin((t - a) / (b - a) * Mathf.PI);
        if (Physics.SphereCast(transform.position + Vector3.up * 1.2f * K, 0.4f * K, dir, out _, 0.5f * K, EnvMask, QueryTriggerInteraction.Ignore)) return;
        // pas de recouvrement avec le joueur : il s'arrête au contact
        Vector3 toP = Flat(gm.player.transform.position - transform.position);
        if (toP.magnitude < 0.6f * K && Vector3.Dot(toP, dir) > 0f) return;
        transform.position += dir * speed * dt * tp;
    }

    // ---- empoignade (phase 3) : il ramasse le joueur et le serre devant son cœur

    void TryGrab()
    {
        if (motorDodging()) return;
        Vector3 lp = Local(gm.player.transform.position);
        var pc = gm.playerCombat;
        if (pc.cstate == PlayerCombat.CState.Dead || pc.cstate == PlayerCombat.CState.Execute) return;
        if (Mathf.Abs(lp.x) < 0.45f && lp.z > 0.25f && lp.z < 1.5f && lp.y < 0.55f && lp.y > -0.2f)
        {
            caught = true;
            gm.player.BeginLock();
            gm.hud.ClearWarnings();
            SoundBank.Play2D("block", 1f, 0.5f);
            gm.Hitstop(0.08f);
            gm.player.camFX.Shake(0.5f);
        }
    }

    bool motorDodging()
    {
        if (gm.player.Invulnerable) { SoundBank.Play2D("dodge", 0.9f); gm.hud.DodgeFlash(); return true; }
        return false;
    }

    void HoldPlayer()
    {
        // le joueur est soulevé dans le poing, face au cœur
        Vector3 hand = lowerL.position + lowerL.forward * lowerLen * K;
        Vector3 want = hand - Vector3.up * 1.4f + transform.forward * 0.1f * K;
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
                knockback = transform.forward * 16f + Vector3.up * 7f,
            };
            gm.playerCombat.ReceiveAttack(hit);
            Burst(heartBone.position + transform.forward * 0.3f * K, 0.25f);
        }
    }

    // ---- onde et vague d'énergie

    void Nova(float radius, bool damage)
    {
        Vector3 c = transform.position + Vector3.up * 0.1f;
        BlueRing(c, radius, 0.5f);
        gm.fx.Flash(heartBone.position, new Color(0.35f, 0.65f, 1f), 10f, radius * 1.5f, 0.5f);
        SoundBank.PlayAt("impact", c, 1f, 1.0f, 0.4f);
        ShakeByDistance(c, 0.6f);
        Vector3 pp = gm.player.transform.position;
        Vector3 d = Flat(pp - transform.position);
        if (damage && d.magnitude < radius && pp.y < 4.5f)
            DeliverHit(30f, 0f, true, d.normalized * 14f + Vector3.up * 6f);
        else if (!damage && d.magnitude < radius)
            gm.player.AddImpulse(d.normalized * 12f + Vector3.up * 5f);
    }

    void LaunchWave()
    {
        if (!wave) wave = KnightWave.Create(fxAdditive);
        wave.Launch(this, transform.position + transform.forward * 1.0f * K, transform.forward, 24f, 1.7f, 2.2f);
        SoundBank.PlayAt("impact", weaponTip.position, 1f, 1.1f, 0.4f);
        gm.fx.Flash(weaponTip.position, new Color(0.35f, 0.65f, 1f), 6f, 14f, 0.3f);
    }

    /// <summary>Appelé par la vague quand elle traverse le joueur.</summary>
    public void WaveHit(Vector3 dir)
    {
        DeliverHit(26f, 0f, true, dir * 10f + Vector3.up * 4f);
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
                gm.fx.Debris(b.position, 6, 8f, 0.2f);
            b.gameObject.SetActive(false);
        }
    }

    void Burst(Vector3 pos, float scale)
    {
        PetalBurst.Spawn(pos, petalMat, flakeMat, haloMat, scale);
    }

    // ================================================================== poses (repère racine, unités du modèle)

    static float L(float t, float a, float b) => Mathf.Clamp01((t - a) / (b - a));

    KPose IdlePose()
    {
        float tt = Time.time;
        float b = Mathf.Sin(tt * 1.3f);
        float walk = Mathf.Clamp01(Flat(moveVel).magnitude / Mathf.Max(1f, walkSpeed[Mathf.Clamp(phase - 1, 0, 2)]));
        float sway = Mathf.Sin(tt * 3.2f) * walk;
        var p = new KPose
        {
            hipsY = -0.07f + b * 0.008f - walk * 0.03f,
            torsoPitch = 9f + b * 1.0f + walk * 5f,
            torsoYaw = -8f + sway * 4f,
            torsoRoll = sway * 2f,
            headPitch = 8f,
            handR = new Vector3(0.40f, 1.00f + b * 0.01f, 0.22f),
            weaponDir = new Vector3(0.15f, -0.55f, 1f),
            handL = new Vector3(-0.36f, 1.10f, 0.12f - sway * 0.08f),
        };
        if (phase >= 3)
        {
            // phase 3 : plus voûté, plus nerveux, l'épée traîne au sol
            p.torsoPitch += 6f;
            p.torsoRoll += Mathf.Sin(tt * 11f) * 0.8f;
            p.handR = new Vector3(0.40f, 0.98f, 0.18f);
            p.weaponDir = new Vector3(0.2f, -0.55f, 1f);
            p.handL = new Vector3(-0.34f, 1.2f, 0.35f);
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
            // agenouillé, les deux mains sur le pommeau de l'épée plantée
            p.handR = new Vector3(0.04f, 1.35f, 0.55f); p.weaponDir = new Vector3(0f, -1f, 0.08f);
            p.handL = new Vector3(-0.06f, 1.42f, 0.52f);
        }
        else
        {
            p.handR = new Vector3(0.5f, 0.62f, 0.32f); p.weaponDir = new Vector3(0.6f, -0.3f, 0.55f);
            p.handL = new Vector3(-0.34f, 0.28f, 0.42f);
        }
        return p;
    }

    /// <summary>Effondré sur les genoux, assis sur les talons, buste penché : le cœur est à hauteur d'homme.</summary>
    KPose StaggerPose()
    {
        return new KPose
        {
            hipsY = -0.92f, hipsZ = -0.05f, torsoPitch = 48f, headPitch = 26f,
            handR = new Vector3(0.5f, 0.45f, 0.45f), weaponDir = new Vector3(0.3f, -0.15f, 1f),
            handL = new Vector3(-0.42f, 0.15f, 0.55f),
            footR = new Vector3(0.2f, ankleHeight, -0.12f), footL = new Vector3(-0.2f, ankleHeight, -0.16f), footW = 1f,
        };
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
            handL = handL == default ? new Vector3(-0.38f, 1.1f, 0.1f) : handL,
        };
    }

    static KPose Feet(KPose p, Vector3 r, Vector3 l, float w) { p.footR = r; p.footL = l; p.footW = w; return p; }

    Key[] kSlash, kCombo, kThrust, kLeap, kKick, kNova, kGrab, kGrabHold, kWave, kBack, kBound, kOrbs, kLaser, kSpin, kBackhand;

    // Toutes les poses visent le sol devant lui : le joueur est petit, un coup horizontal à hauteur d'épaule passerait au-dessus.
    void BuildKeys()
    {
        var slashWind = P(-0.06f, 0f, -4f, -38f, 0f, new Vector3(0.42f, 2.05f, -0.12f), new Vector3(0.25f, 0.55f, -0.8f), 0f, new Vector3(-0.36f, 1.25f, 0.05f));
        var slashWind2 = slashWind; slashWind2.handR.y += 0.05f; slashWind2.torsoYaw -= 4f;
        var slashMid = P(-0.2f, 0.1f, 22f, -5f, 10f, new Vector3(0.2f, 1.12f, 0.72f), new Vector3(-0.25f, -0.6f, 1f), 0f, new Vector3(-0.38f, 1.1f, 0.15f));
        var slashEnd = P(-0.26f, 0.12f, 30f, 25f, 16f, new Vector3(-0.05f, 0.98f, 0.55f), new Vector3(-0.6f, -0.55f, 0.45f), 0f, new Vector3(-0.42f, 1.05f, 0f));
        kSlash = new[] { new Key(0f, IDLE), new Key(0.7f, slashWind), new Key(0.8f, slashWind2), new Key(0.92f, slashMid, true), new Key(1.02f, slashEnd), new Key(1.35f, slashEnd), new Key(2.0f, IDLE) };

        // triple taille : coup droit de droite à gauche, revers de gauche à droite, puis grand coup vertical à deux mains.
        // Chaque coup a son armé (le buste se vrille), un point de passage pour que la lame décrive un arc
        // au lieu de couper en ligne droite, l'impact, puis une fin de geste qui emporte le buste.
        var c1Wind = P(-0.12f, 0f, 14f, -50f, 6f, new Vector3(0.62f, 1.25f, -0.1f), new Vector3(0.7f, -0.1f, -0.7f), 0f, new Vector3(-0.4f, 1.15f, 0.2f));
        var c1Coil = P(-0.14f, 0f, 16f, -56f, 8f, new Vector3(0.64f, 1.28f, -0.14f), new Vector3(0.65f, -0.05f, -0.75f), 0f, new Vector3(-0.4f, 1.18f, 0.24f));
        var c1Arc = P(-0.2f, 0.05f, 24f, -28f, 10f, new Vector3(0.52f, 1.0f, 0.45f), new Vector3(0.95f, -0.35f, 0.3f), 0f, new Vector3(-0.38f, 1.1f, 0.2f));
        var c1Hit = P(-0.24f, 0.08f, 30f, 0f, 14f, new Vector3(0.1f, 0.92f, 0.72f), new Vector3(0f, -0.42f, 1f), 0f, new Vector3(-0.36f, 1.05f, 0.15f));
        var c1Follow = P(-0.24f, 0.08f, 30f, 28f, 14f, new Vector3(-0.18f, 0.98f, 0.58f), new Vector3(-0.85f, -0.35f, 0.45f), 0f, new Vector3(-0.45f, 1.1f, 0f));
        var c1End = P(-0.22f, 0.06f, 26f, 45f, 12f, new Vector3(-0.3f, 1.05f, 0.35f), new Vector3(-0.9f, -0.2f, -0.3f), 0f, new Vector3(-0.48f, 1.15f, -0.12f));
        var c2Wind = P(-0.14f, 0f, 16f, 50f, 8f, new Vector3(-0.25f, 1.3f, 0.22f), new Vector3(-0.75f, -0.05f, -0.65f), 0f, new Vector3(-0.48f, 1.15f, -0.12f));
        var c2Arc = P(-0.2f, 0.05f, 24f, 26f, 10f, new Vector3(-0.1f, 1.0f, 0.6f), new Vector3(-0.9f, -0.35f, 0.3f), 0f, new Vector3(-0.45f, 1.1f, 0f));
        var c2Hit = P(-0.24f, 0.08f, 30f, 0f, 14f, new Vector3(0.12f, 0.92f, 0.72f), new Vector3(0.05f, -0.42f, 1f), 0f, new Vector3(-0.4f, 1.05f, 0.05f));
        var c2Follow = P(-0.24f, 0.08f, 30f, -30f, 14f, new Vector3(0.46f, 0.98f, 0.5f), new Vector3(0.85f, -0.35f, 0.4f), 0f, new Vector3(-0.4f, 1.1f, 0.15f));
        var c2End = P(-0.2f, 0.05f, 24f, -42f, 12f, new Vector3(0.58f, 1.08f, 0.25f), new Vector3(0.85f, -0.2f, -0.4f), 0f, new Vector3(-0.4f, 1.15f, 0.2f));
        var c3Rise = P(-0.06f, 0f, -2f, -14f, -2f, new Vector3(0.2f, 1.8f, 0.25f), new Vector3(0.1f, 0.9f, -0.3f), 1f);
        var over = P(0f, -0.05f, -12f, -6f, -6f, new Vector3(0.12f, 2.2f, -0.05f), new Vector3(0.05f, 0.45f, -0.9f), 1f);
        var over2 = over; over2.handR.y += 0.04f; over2.torsoPitch -= 3f;
        var c3Arc = P(-0.16f, 0.08f, 8f, 0f, 6f, new Vector3(0.08f, 1.85f, 0.55f), new Vector3(0f, 0.35f, 1f), 1f);
        var overHit = P(-0.3f, 0.15f, 32f, 0f, 18f, new Vector3(0.05f, 0.98f, 0.72f), new Vector3(0f, -0.4f, 0.9f), 1f);
        var c3Bite = P(-0.38f, 0.18f, 38f, 0f, 22f, new Vector3(0.05f, 0.9f, 0.78f), new Vector3(0f, -0.45f, 0.88f), 1f);
        kCombo = new[] { new Key(0f, IDLE), new Key(0.45f, c1Wind), new Key(0.62f, c1Coil), new Key(0.72f, c1Arc), new Key(0.78f, c1Hit, true), new Key(0.86f, c1Follow), new Key(0.98f, c1End),
                         new Key(1.15f, c2Wind), new Key(1.24f, c2Arc), new Key(1.30f, c2Hit, true), new Key(1.37f, c2Follow), new Key(1.5f, c2End),
                         new Key(1.8f, c3Rise), new Key(2.08f, over), new Key(2.18f, over2), new Key(2.25f, c3Arc), new Key(2.30f, overHit, true), new Key(2.38f, c3Bite),
                         new Key(2.75f, c3Bite), new Key(3.2f, IDLE) };

        var thWind = P(-0.25f, -0.1f, 12f, -40f, 8f, new Vector3(0.36f, 1.2f, -0.3f), new Vector3(-0.05f, -0.15f, 1f), 1f);
        var thHit = P(-0.32f, 0.2f, 24f, 10f, 14f, new Vector3(0.1f, 1.12f, 0.78f), new Vector3(0f, -0.42f, 1f), 1f);
        kThrust = new[] { new Key(0f, IDLE), new Key(0.85f, thWind), new Key(1.08f, thHit, true), new Key(1.45f, thHit), new Key(2.2f, IDLE) };

        var crouch = Feet(P(-0.38f, 0f, 25f, 0f, -10f, new Vector3(0.18f, 1.9f, -0.2f), new Vector3(0f, 0.3f, -0.95f), 1f), new Vector3(0.18f, ankleHeight, 0.05f), new Vector3(-0.18f, ankleHeight, -0.05f), 0.6f);
        var air = Feet(P(0f, 0f, -15f, 0f, -5f, new Vector3(0.1f, 2.3f, 0.0f), new Vector3(0f, 0.6f, -0.8f), 1f), new Vector3(0.17f, 0.45f, 0.15f), new Vector3(-0.17f, 0.35f, -0.2f), 1f);
        var land = Feet(P(-0.5f, 0.08f, 38f, 0f, 20f, new Vector3(0.05f, 0.85f, 0.68f), new Vector3(0f, -0.5f, 0.8f), 1f), new Vector3(0.18f, ankleHeight, 0.25f), new Vector3(-0.18f, ankleHeight, -0.2f), 1f);
        kLeap = new[] { new Key(0f, IDLE), new Key(0.5f, crouch), new Key(0.75f, air), new Key(1.12f, air), new Key(1.3f, land, true), new Key(1.8f, land), new Key(2.7f, IDLE) };

        // grand bond : accroupi, il s'élance, retombe un genou à terre et reste bas un moment (fenêtre pour frapper l'épaule ou la tête)
        var bCrouch = Feet(P(-0.45f, -0.05f, 30f, 0f, -18f, new Vector3(0.45f, 0.9f, 0.2f), new Vector3(0.2f, -0.5f, 0.85f), 0f, new Vector3(-0.38f, 0.55f, 0.45f)),
                           new Vector3(0.2f, ankleHeight, 0.1f), new Vector3(-0.2f, ankleHeight, -0.15f), 0.7f);
        var bAir = Feet(P(0f, 0f, -18f, 0f, -12f, new Vector3(0.5f, 1.5f, -0.25f), new Vector3(0.3f, -0.3f, -0.9f), 0f, new Vector3(-0.55f, 1.6f, -0.1f)),
                        new Vector3(0.17f, 0.5f, 0.2f), new Vector3(-0.17f, 0.3f, -0.25f), 1f);
        var bFall = Feet(P(-0.05f, 0f, 10f, 0f, 10f, new Vector3(0.55f, 1.85f, 0.1f), new Vector3(0.2f, 0.4f, -0.9f), 0f, new Vector3(-0.55f, 1.4f, 0.2f)),
                         new Vector3(0.17f, 0.25f, 0.25f), new Vector3(-0.17f, 0.2f, -0.1f), 1f);
        var bLand = Feet(P(-0.78f, 0.1f, 42f, 0f, 26f, new Vector3(0.45f, 0.75f, 0.55f), new Vector3(0.4f, -0.55f, 0.6f), 0f, new Vector3(-0.35f, 0.25f, 0.7f)),
                         new Vector3(0.2f, ankleHeight, 0.35f), new Vector3(-0.2f, ankleHeight, -0.42f), 1f);
        kBound = new[] { new Key(0f, IDLE), new Key(0.7f, bCrouch), new Key(0.95f, bAir), new Key(1.75f, bFall), new Key(2.05f, bLand, true), new Key(3.4f, bLand), new Key(4.4f, IDLE) };

        var kickWind = Feet(P(-0.02f, -0.05f, -6f, -8f, 8f, new Vector3(0.42f, 1.08f, 0.15f), new Vector3(0.2f, -0.5f, 0.85f), 0f, new Vector3(-0.42f, 1.25f, 0.0f)),
                            new Vector3(0.15f, 0.6f, 0.45f), new Vector3(-0.17f, ankleHeight, -0.05f), 1f);
        var kickHit = Feet(P(-0.12f, 0.05f, 12f, -4f, 16f, new Vector3(0.45f, 1.0f, 0.2f), new Vector3(0.2f, -0.5f, 0.85f), 0f, new Vector3(-0.42f, 1.15f, 0.1f)),
                           new Vector3(0.15f, ankleHeight, 0.62f), new Vector3(-0.17f, ankleHeight, -0.05f), 1f);
        kKick = new[] { new Key(0f, IDLE), new Key(0.55f, kickWind), new Key(0.72f, kickHit, true), new Key(1.0f, kickHit), new Key(1.5f, IDLE) };

        var novaCharge = P(-0.3f, 0f, -28f, 0f, -30f, new Vector3(0.7f, 1.4f, -0.2f), new Vector3(0.6f, -0.6f, -0.3f), 0f, new Vector3(-0.7f, 1.45f, -0.2f));
        var novaHit = P(-0.35f, 0.05f, 20f, 0f, 15f, new Vector3(0.55f, 0.95f, 0.35f), new Vector3(0.5f, -0.45f, 0.4f), 0f, new Vector3(-0.55f, 0.95f, 0.35f));
        kNova = new[] { new Key(0f, IDLE), new Key(1.1f, novaCharge), new Key(1.35f, novaHit, true), new Key(1.8f, novaHit), new Key(2.5f, IDLE) };

        var grabWind = P(-0.15f, -0.05f, 10f, -30f, 8f, new Vector3(0.45f, 1.0f, 0.15f), new Vector3(0.3f, -0.5f, 0.75f), 0f, new Vector3(-0.6f, 1.5f, -0.2f));
        var grabReach = P(-0.3f, 0.18f, 45f, 22f, 24f, new Vector3(0.45f, 0.85f, 0.25f), new Vector3(0.3f, -0.4f, 0.75f), 0f, new Vector3(-0.05f, 0.7f, 0.85f));
        var grabLift = P(-0.1f, 0.1f, -5f, 20f, -10f, new Vector3(0.48f, 1.05f, 0.15f), new Vector3(0.3f, -0.5f, 0.7f), 0f, new Vector3(-0.05f, 1.8f, 0.62f));
        kGrab = new[] { new Key(0f, IDLE), new Key(0.65f, grabWind), new Key(0.85f, grabReach, true), new Key(1.3f, grabReach), new Key(2.3f, IDLE) };
        kGrabHold = new[] { new Key(0f, IDLE), new Key(0.65f, grabWind), new Key(0.85f, grabReach, true), new Key(1.2f, grabLift), new Key(1.85f, grabLift), new Key(1.95f, grabReach, true), new Key(2.9f, IDLE) };

        var wWind = P(-0.2f, 0f, 14f, -50f, 8f, new Vector3(0.55f, 1.1f, -0.05f), new Vector3(0.8f, -0.35f, -0.5f), 0f, new Vector3(-0.38f, 1.1f, 0.1f));
        var wMid = P(-0.3f, 0.1f, 28f, 0f, 14f, new Vector3(0.05f, 0.88f, 0.7f), new Vector3(0f, -0.5f, 1f), 0f, new Vector3(-0.4f, 1.05f, 0.1f));
        var wEnd = P(-0.3f, 0.1f, 26f, 45f, 14f, new Vector3(-0.22f, 1.0f, 0.5f), new Vector3(-0.9f, -0.3f, 0.15f), 0f, new Vector3(-0.45f, 1.1f, -0.05f));
        kWave = new[] { new Key(0f, IDLE), new Key(0.7f, wWind), new Key(0.95f, wMid, true), new Key(1.05f, wEnd), new Key(1.5f, wEnd), new Key(2.1f, IDLE) };

        var hop = P(-0.12f, -0.1f, 2f, -12f, 4f, new Vector3(0.4f, 1.05f, 0.15f), new Vector3(0.2f, -0.5f, 1f), 0f);
        kBack = new[] { new Key(0f, IDLE), new Key(0.25f, hop), new Key(0.9f, IDLE) };

        // orbes : la main gauche se lève devant le cœur, puis se tend vers le joueur
        var orbCharge = P(-0.12f, 0f, -12f, 0f, -4f, new Vector3(0.45f, 1.02f, 0.1f), new Vector3(0.2f, -0.5f, 0.85f), 0f, new Vector3(-0.15f, 1.62f, 0.5f));
        var orbThrow = P(-0.15f, 0.05f, 8f, 0f, 6f, new Vector3(0.45f, 1.02f, 0.12f), new Vector3(0.2f, -0.5f, 0.85f), 0f, new Vector3(-0.05f, 1.55f, 0.78f));
        kOrbs = new[] { new Key(0f, IDLE), new Key(0.5f, orbCharge), new Key(1.3f, orbCharge), new Key(1.45f, orbThrow, true), new Key(2.2f, orbThrow), new Key(2.9f, IDLE) };

        // rayon : il se cabre, puis penche la tête pour balayer le sol
        var lzCharge = P(-0.12f, -0.05f, -14f, 0f, -16f, new Vector3(0.42f, 1.02f, 0.1f), new Vector3(0.2f, -0.5f, 0.85f), 0f, new Vector3(-0.4f, 1.3f, 0.25f));
        var lzFire = P(-0.18f, 0f, 6f, 0f, 4f, new Vector3(0.45f, 1.02f, 0.12f), new Vector3(0.2f, -0.5f, 0.85f), 0f, new Vector3(-0.42f, 1.3f, 0.3f));
        kLaser = new[] { new Key(0f, IDLE), new Key(0.9f, lzCharge), new Key(1.35f, lzFire, true), new Key(2.55f, lzFire), new Key(3.7f, IDLE) };

        // demi-tour éclair, l'épée rase le sol
        var spWind = P(-0.18f, 0f, 16f, -50f, 8f, new Vector3(0.6f, 1.12f, -0.1f), new Vector3(0.85f, -0.3f, -0.45f), 0f, new Vector3(-0.36f, 1.1f, 0.1f));
        var spMid = P(-0.26f, 0.08f, 28f, 0f, 14f, new Vector3(0.1f, 0.92f, 0.72f), new Vector3(0f, -0.42f, 1f), 0f, new Vector3(-0.4f, 1.05f, 0.1f));
        var spEnd = P(-0.26f, 0.08f, 26f, 42f, 14f, new Vector3(-0.22f, 1.0f, 0.5f), new Vector3(-0.9f, -0.3f, 0.15f), 0f, new Vector3(-0.45f, 1.1f, -0.05f));
        kSpin = new[] { new Key(0f, IDLE), new Key(0.3f, spWind), new Key(0.62f, spMid, true), new Key(0.75f, spEnd), new Key(1.05f, spEnd), new Key(1.7f, IDLE) };

        // revers de main : le gantelet gauche part de sa hanche droite et balaie le sol devant lui vers la gauche
        var bhWind = P(-0.12f, 0f, 12f, -38f, 6f, new Vector3(0.48f, 1.05f, -0.05f), new Vector3(0.3f, -0.5f, -0.8f), 0f, new Vector3(0.3f, 1.25f, 0.3f));
        var bhMid = P(-0.45f, 0.1f, 42f, 0f, 18f, new Vector3(0.55f, 0.85f, 0.12f), new Vector3(0.3f, -0.5f, -0.8f), 0f, new Vector3(-0.3f, 0.55f, 0.8f));
        var bhEnd = P(-0.4f, 0.08f, 36f, 40f, 14f, new Vector3(0.5f, 0.9f, 0.12f), new Vector3(0.3f, -0.5f, -0.8f), 0f, new Vector3(-0.8f, 0.75f, 0.45f));
        kBackhand = new[] { new Key(0f, IDLE), new Key(0.45f, bhWind), new Key(0.7f, bhMid, true), new Key(0.82f, bhEnd), new Key(1.1f, bhEnd), new Key(1.6f, IDLE) };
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
            case Atk.Bound: return Track(t, kBound);
            case Atk.Orbs: return Track(t, kOrbs);
            case Atk.Laser: return Track(t, kLaser);
            case Atk.Spin: return Track(t, kSpin);
            case Atk.Backhand: return Track(t, kBackhand);
        }
        return IdlePose();
    }

    // ================================================================== zones de coup (repère racine, unités du modèle, sol à y = 0)

    Vector3 Local(Vector3 world) => transform.InverseTransformPoint(world);

    bool HitSector(float centerDeg, float halfDeg, float rMin, float rMax, float yMin, float yMax, float dmg, float post, bool perilous, float knock)
    {
        Vector3 pp = gm.player.transform.position;
        Vector3 lp = Local(pp);
        float tol = 0.3f / K;
        float r = new Vector2(lp.x, lp.z).magnitude;
        float a = Mathf.Atan2(lp.x, lp.z) * Mathf.Rad2Deg;
        bool inside = r > rMin - tol && r < rMax + tol
                      && Mathf.Abs(Mathf.DeltaAngle(a, centerDeg)) <= halfDeg
                      && lp.y + gm.player.Height / K > yMin && lp.y < yMax;
        if (!inside) return false;
        Vector3 away = Flat(pp - transform.position).normalized;
        DeliverHit(dmg, post, perilous, away * knock + Vector3.up * 3f);
        return true;
    }

    void HitBox(Vector3 min, Vector3 max, float dmg, float post, bool perilous, float knock)
    {
        Vector3 lp = Local(gm.player.transform.position);
        float tol = 0.3f / K;
        bool inside = lp.x > min.x - tol && lp.x < max.x + tol && lp.z > min.z - tol && lp.z < max.z + tol
                      && lp.y + gm.player.Height / K > min.y && lp.y < max.y;
        if (!inside) return;
        DeliverHit(dmg, post, perilous, transform.forward * knock + Vector3.up * 4f);
    }

    /// <summary>Disque au sol (mètres). Au-delà de maxHeight au-dessus du sol, le joueur saute par-dessus.</summary>
    void HitCircleAt(Vector3 c, float radius, float dmg, float knock, float maxHeight, float post = 0f, bool perilous = true)
    {
        Vector3 pp = gm.player.transform.position;
        Vector3 d = Flat(pp - c);
        if (d.magnitude > radius + 0.3f || pp.y - c.y > maxHeight) return;
        Vector3 dir = d.sqrMagnitude > 0.01f ? d.normalized : transform.forward;
        DeliverHit(dmg, post, perilous, dir * knock + Vector3.up * 5f);
    }

    void DeliverHit(float dmg, float post, bool perilous, Vector3 knockback)
    {
        var hit = new AttackHit { damage = dmg, posture = post, perilous = perilous, source = hips.position, knockback = knockback };
        gm.playerCombat.ReceiveAttack(hit);
    }

    void Warn(Transform src, float impactAtkTime, bool perilous, float tp)
    {
        float seconds = (impactAtkTime - atkT) / tp;
        // signal sur le boss lui-même : ses veines virent au rouge (esquiver) ou au blanc (parer) pendant l'armé
        tellStart = Time.time; tellEnd = Time.time + Mathf.Max(0.15f, seconds); tellPeril = perilous;
        gm.hud.Warn(() => src ? src.position : transform.position, seconds, perilous);
        SoundBank.PlayAt(perilous ? "warn_peril" : "warn", src.position, perilous ? 1f : 0.85f, 1.1f, 0.5f);
    }

    void UpdateTell()
    {
        if (!pulse) return;
        float now = Time.time, v = 0f;
        bool live = mode == Mode.Attack || mode == Mode.Intro;
        if (live && now >= tellStart && now <= tellEnd)
            v = Mathf.SmoothStep(0.25f, 1f, (now - tellStart) / Mathf.Max(0.01f, tellEnd - tellStart)); // monte pendant l'armé
        else if (now > tellEnd && now < tellEnd + 0.35f)
            v = 1f - (now - tellEnd) / 0.35f;                                                             // s'éteint après l'impact
        if (!live && now <= tellEnd) v = 0f;
        pulse.tell = v;
        pulse.tellColor = tellPeril ? TellRed : TellWhite;
    }

    void Glint(bool perilous, Transform at = null)
    {
        Transform t = at ? at : weaponTip;
        gm.fx.Glint(t, Vector3.zero, perilous);
        SoundBank.PlayAt("glint", t.position, 0.9f, perilous ? 0.8f : 1f, 0.3f);
    }

    void Whoosh() { SoundBank.PlayAt("knight_swing", weaponTip.position, 1f, Random.Range(0.94f, 1.05f), 0.5f); }

    void GroundFX(Vector3 pos, float radius, bool big)
    {
        pos.y = 0.05f;
        gm.fx.Debris(pos, big ? 26 : 12, big ? 12f : 7f, big ? 0.35f : 0.25f);
        gm.fx.Dust(pos, big ? 22 : 10, radius * 0.5f, big ? 1.6f : 1.0f);
        BlueRing(pos, radius, 0.4f);
        gm.fx.Flash(pos + Vector3.up * 0.8f, new Color(0.45f, 0.7f, 1f), big ? 6f : 3f, radius * 2.5f, 0.25f);
        SoundBank.PlayAt("impact", pos, big ? 1f : 0.8f, Random.Range(0.8f, 0.95f), 0.4f);
        ShakeByDistance(pos, big ? 0.6f : 0.3f);
    }

    void ShakeByDistance(Vector3 pos, float amount)
    {
        float d = Vector3.Distance(pos, gm.player.transform.position);
        gm.player.camFX.Shake(amount * Mathf.Clamp01(1f - d / 45f));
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
        float rate = (mode == Mode.Attack || mode == Mode.Recoil) ? 24f : (mode == Mode.Stagger || mode == Mode.Dead || mode == Mode.Finisher ? 9f : 7f);
        cur = KPose.Lerp(cur, target, 1f - Mathf.Exp(-rate * dt));
        KPose p = cur;
        p.torsoPitch -= 6f * flinch;
        p.hipsY += 0.03f * flinch;
        if (mode == Mode.Finisher) p.torsoRoll += Mathf.Sin(Time.unscaledTime * 41f) * 2.5f * flinch;

        float k = K;
        hips.localPosition = new Vector3(0f, hipsHeight + p.hipsY, p.hipsZ);
        hips.localRotation = Quaternion.Euler(0f, p.torsoYaw * 0.3f, 0f);
        torso.localRotation = Quaternion.Euler(p.torsoPitch, p.torsoYaw * 0.7f, p.torsoRoll);
        head.localRotation = Quaternion.Euler(p.headPitch + headPitchLook, headYaw, 0f);

        Vector3 wdL = p.weaponDir.sqrMagnitude > 1e-4f ? p.weaponDir.normalized : Vector3.forward;
        // à deux mains, la main gauche se referme sur la fusée, sous la droite
        Vector3 handLp = Vector3.Lerp(p.handL, p.handR - wdL * 0.21f + new Vector3(-0.02f, 0f, 0f), Mathf.Clamp01(p.twoHand));
        Vector3 hR = transform.TransformPoint(p.handR), hL = transform.TransformPoint(handLp);
        // carrure de colosse : les poses ont été réglées pour des épaules plus étroites, les mains libres suivent l'écart des épaules
        Vector3 widen = torso.right * (shoulderWiden * k);
        hR += widen * (1f - Mathf.Clamp01(p.twoHand));
        hL -= widen * (1f - Mathf.Clamp01(p.twoHand));
        Vector3 right = transform.right;
        SolveLimb(upperR, lowerR, upperLen * k, lowerLen * k, hR, upperR.position + transform.TransformDirection(new Vector3(0.5f, -0.4f, -0.6f)), right);
        SolveLimb(upperL, lowerL, upperLen * k, lowerLen * k, hL, upperL.position + transform.TransformDirection(new Vector3(-0.5f, -0.4f, -0.6f)), right);

        Vector3 wd = transform.TransformDirection(wdL);
        Vector3 fore = lowerR.forward;
        // Poignet : le gantelet est solidaire de l'épée (lame ⟂ manchette). On garde l'angle avant-bras / lame
        // dans ce qu'un poignet permet, sinon la manchette sort de l'avant-bras et l'épée bascule d'un coup.
        float wristAng = Vector3.Angle(fore, wd);
        float clamped = Mathf.Clamp(wristAng, wristMin, wristMax);
        if (!Mathf.Approximately(clamped, wristAng))
        {
            Vector3 axis = Vector3.Cross(fore, wd);
            if (axis.sqrMagnitude < 1e-6f) axis = Vector3.Cross(fore, transform.up);
            if (axis.sqrMagnitude < 1e-6f) axis = transform.right;
            wd = Quaternion.AngleAxis(clamped, axis.normalized) * fore;
        }
        Vector3 up = fore - wd * Vector3.Dot(fore, wd);
        weapon.position = lowerR.position + lowerR.forward * lowerLen * k;
        weapon.rotation = Quaternion.LookRotation(wd, up.normalized);
        if (p.twoHand > 0.01f)
        {
            // la main gauche reprend la fusée telle qu'elle est vraiment, sous la main droite
            Vector3 grip = weapon.position - weapon.forward * (0.21f * k) - weapon.right * (0.02f * k);
            Vector3 hL2 = Vector3.Lerp(hL, grip, Mathf.Clamp01(p.twoHand));
            SolveLimb(upperL, lowerL, upperLen * k, lowerLen * k, hL2, upperL.position + transform.TransformDirection(new Vector3(-0.5f, -0.4f, -0.6f)), right);
        }

        SolveLimb(thighR, shinR, thighLen * k, shinLen * k, footR.position, thighR.position + transform.forward * 1.5f * k + right * 0.15f * k, right);
        SolveLimb(thighL, shinL, thighLen * k, shinLen * k, footL.position, thighL.position + transform.forward * 1.5f * k - right * 0.15f * k, right);

        // articulations : cubitières et genouillères à mi-angle, elles couvrent le pli
        Joint(elbowR, upperR, lowerR); Joint(elbowL, upperL, lowerL);
        Joint(kneeR, thighR, shinR); Joint(kneeL, thighL, shinL);

        // tassettes : elles suivent la cuisse comme de vraies lames articulées
        if (tassetR) tassetR.localRotation = Quaternion.Euler(-Mathf.Max(0f, ThighSwing(thighR)) * 0.85f, 0f, 0f);
        if (tassetL) tassetL.localRotation = Quaternion.Euler(-Mathf.Max(0f, ThighSwing(thighL)) * 0.85f, 0f, 0f);
    }

    static void Joint(Transform j, Transform upper, Transform lower)
    {
        if (!j) return;
        j.SetPositionAndRotation(lower.position, Quaternion.Slerp(upper.rotation, lower.rotation, 0.5f));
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
        c = Mathf.Clamp(c, Mathf.Abs(a - b) + 0.01f * a, (a + b) * 0.999f);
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
        bool look = mode == Mode.Idle || (mode == Mode.Intro && modeT > 1.2f) || (mode == Mode.Attack && (Tracking() || atk == Atk.Laser && atkT < 2.6f));
        if (look)
        {
            float a = Vector3.SignedAngle(transform.forward, toP, Vector3.up) - cur.torsoYaw;
            wantYaw = Mathf.Clamp(a, -60f, 60f);
            Vector3 d = gm.player.cameraHolder.position - head.position;
            wantPitch = Mathf.Clamp(-Mathf.Atan2(d.y, Flat(d).magnitude) * Mathf.Rad2Deg - cur.torsoPitch, -30f, 50f) * 0.7f;
        }
        float k = 1f - Mathf.Exp(-6f * dt);
        headYaw = Mathf.Lerp(headYaw, wantYaw, k);
        headPitchLook = Mathf.Lerp(headPitchLook, wantPitch, k);
    }

    void UpdateFeet(float dt)
    {
        float speed = Flat(moveVel).magnitude;
        float sk = Mathf.Clamp01(speed / 9f);
        float stepDur = Mathf.Lerp(0.55f, 0.36f, sk);
        float thresh = Mathf.Lerp(0.2f, 0.5f, sk) * K;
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
            f.t.position = AboveGround(transform.TransformPoint(poseLocal));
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
                SoundBank.PlayAt("knight_lift", f.planted, 0.45f, Random.Range(0.94f, 1.05f), 0.5f); // le mécanisme de la jambe
            }
        }
        Vector3 pos;
        if (f.stepping)
        {
            f.stepT += dt / stepDur;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(f.stepT));
            pos = Vector3.Lerp(f.from, f.to, k) + Vector3.up * Mathf.Sin(Mathf.Clamp01(f.stepT) * Mathf.PI) * 0.12f * K;
            if (f.stepT >= 1f)
            {
                f.stepping = false;
                f.planted = f.to;
                // pas de géant en armure : masse d'acier, plaques, pavés, purge de vapeur (hauteur presque fixe : ralentir le son le ramollit)
                SoundBank.PlayAt("knight_step", f.planted, 0.9f, Random.Range(0.94f, 1.05f), 0.5f);
                ShakeByDistance(f.planted, 0.09f);
                if (Random.value < 0.5f) gm.fx.Dust(f.planted, 3, 0.25f * K, 0.8f);
            }
        }
        else pos = f.planted;
        f.t.position = w > 0.01f ? AboveGround(Vector3.Lerp(pos, transform.TransformPoint(poseLocal), w)) : pos;
    }

    // la cheville ne descend jamais sous le sol réel (pavés, marches) : sinon le pied s'enfonce quand il frappe
    Vector3 AboveGround(Vector3 p)
    {
        if (rootY > 0.05f) return p;
        float g = GroundAt(p).y;
        if (p.y < g) p.y = g;
        return p;
    }

    Vector3 GroundAt(Vector3 p)
    {
        float y = 0f;
        float k = K;
        if (Physics.Raycast(new Vector3(p.x, p.y + 1.0f * k, p.z), Vector3.down, out RaycastHit hit, 3f * k, EnvMask, QueryTriggerInteraction.Ignore) && hit.point.y < p.y + 0.35f * k)
            y = hit.point.y;
        return new Vector3(p.x, y + ankleHeight * k, p.z);
    }

    Vector3 Steer(Vector3 desired, float lookAhead)
    {
        float[] angs = { 0f, 25f, -25f, 50f, -50f, 80f, -80f, 115f, -115f };
        foreach (var a in angs)
        {
            Vector3 d = Quaternion.Euler(0f, a, 0f) * desired;
            if (!Physics.SphereCast(transform.position + Vector3.up * 1.2f * K, 0.4f * K, d, out _, lookAhead, EnvMask, QueryTriggerInteraction.Ignore))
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

    public Transform CurrentSocket() => phase == 1 ? socketShoulderR : (phase == 2 ? socketShoulderL : socketHead);

    // ================================================================== tabards et pulsations

    void UpdateCloth(float dt)
    {
        Vector3 lv = transform.InverseTransformDirection(moveVel) / K;
        float swingR = ThighSwing(thighR), swingL = ThighSwing(thighL);
        float wantF = -Mathf.Max(0f, Mathf.Max(swingR, swingL)) * 0.9f + lv.z * 6f - cur.torsoPitch * 0.3f;
        float wantB = Mathf.Max(0f, -Mathf.Min(swingR, swingL)) * 0.9f + lv.z * 8f - cur.torsoPitch * 0.3f;
        wantF += Mathf.Sin(Time.time * 1.0f) * 2f;
        wantB += Mathf.Sin(Time.time * 0.9f + 1f) * 2f;
        if (rootY > 0.5f) { wantF += 25f; wantB -= 25f; }
        Spring(ref tabardFA, ref tabardFV, Mathf.Clamp(wantF, -70f, 30f), dt);
        Spring(ref tabardBA, ref tabardBV, Mathf.Clamp(wantB, -30f, 70f), dt);
        if (tabardF) tabardF.localRotation = Quaternion.Euler(tabardFA, 0f, 0f);
        if (tabardB) tabardB.localRotation = Quaternion.Euler(tabardBA, 0f, 0f);
    }

    static void Spring(ref float a, ref float v, float target, float dt)
    {
        v += ((target - a) * 40f - v * 7f) * dt;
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
