using System.Collections;
using UnityEngine;

public enum HitOutcome { None, Dodged, Parried, Blocked, Hit }

/// <summary>Data an enemy attack sends to the player at its impact frame.</summary>
public struct AttackHit
{
    public float damage;      // full damage
    public float posture;     // posture the boss takes if parried
    public bool perilous;     // red attack: cannot be blocked or parried
    public Vector3 source;    // where the blow comes from (for facing check and effects)
    public Vector3 knockback; // impulse applied on a clean hit
}

/// <summary>
/// Sword combat: 3-hit combo, block (chip damage), perfect parry (posture damage + strong feedback),
/// energy flasks crushed in the mechanical hand, and sword strikes on the boss weak point (phase change + knockback).
/// </summary>
public class PlayerCombat : MonoBehaviour
{
    public PlayerMotor motor;
    public CameraFX camFX;
    public Camera cam;
    public SwordViewModel sword;
    [Tooltip("Coup de grâce à mains nues (boss Chevalier, phase 3). Optionnel.")]
    public HeartFinisher heartFinisher;
    [Tooltip("Fiole d'énergie craquée dans la main mécanique. Sans elle, l'ancienne fiole simple est affichée.")]
    public FlaskCrush flaskCrush;

    [Header("Health")]
    public float maxHealth = 100f;
    public float health = 100f;
    public int maxFlasks = 3;
    public int flasks = 3;
    public float flaskHeal = 40f;
    public float healTime = 0.95f;        // player busy (no attack, no guard)
    public float healFlowDelay = 0.3f;    // after the crack, the first motes reach the arm
    public float healFlowTime = 0.8f;     // health rises while the motes sink in

    [Header("Defense")]
    public float parryWindow = 0.2f;
    public float blockDamageRatio = 0.25f;

    [Header("Offense")]
    public float swordRange = 3.2f;
    public float swordPosture = 3f;
    public float coreReach = 4.2f;        // sword reach on the weak point (core radius included)
    public float phaseKnockback = 22f;    // horizontal bump when a core breaks

    public enum CState { Idle, Attack, Heal, Execute, Stagger, Dead }
    [Header("Debug")]
    public CState cstate = CState.Idle;

    public bool CoreTargetable { get; private set; }
    public bool Blocking { get; private set; }
    public float DisplayHealth { get; private set; } = 100f;

    float lastBlockPress = -10f, currentParryWindow = 0.2f;
    float attackStart, comboUntil, stateEnd, invulnUntil;
    int combo;
    bool hitDone, attackQueued;
    bool flaskCracked;
    float crackAt, healFrom, healLeft;    // healLeft: health still flowing into the arm

    GameManager gm;

    void Start()
    {
        gm = GameManager.I;
        health = maxHealth;
        flasks = maxFlasks;
        DisplayHealth = health;
        if (flaskCrush && sword && sword.vial) { sword.vial.SetActive(false); sword.vial = null; }
    }

    void Update()
    {
        DisplayHealth = Mathf.MoveTowards(DisplayHealth, health, Time.deltaTime * 35f);
        if (cstate == CState.Dead || !gm || !gm.Playing) { if (sword) sword.SetBlocking(false); return; }

        if (healLeft > 0f && Time.time >= healFrom)
        {
            float h = Mathf.Min(healLeft, flaskHeal / healFlowTime * Time.deltaTime);
            healLeft -= h;
            health = Mathf.Min(maxHealth, health + h);
        }

        CoreTargetable = cstate != CState.Execute && CoreInReach();

        // Block / parry: always responsive, even mid-swing (the swing is cancelled).
        if (PInput.blockDown && cstate != CState.Execute && cstate != CState.Heal)
        {
            float since = Time.time - lastBlockPress;
            currentParryWindow = since < 0.35f ? parryWindow * 0.5f : parryWindow; // anti-spam
            lastBlockPress = Time.time;
            if (cstate == CState.Attack) { cstate = CState.Idle; sword.Cancel(); }
        }
        Blocking = PInput.blockHeld && (cstate == CState.Idle);
        sword.SetBlocking(Blocking);

        switch (cstate)
        {
            case CState.Idle:
                if (PInput.attackDown) StartSwing();
                else if (PInput.healDown && flasks > 0 && health + healLeft < maxHealth) StartHeal();
                break;

            case CState.Attack:
            {
                float t = Time.time - attackStart;
                if (PInput.attackDown) attackQueued = true;
                if (!hitDone && t >= 0.09f) { hitDone = true; SwordHit(); }
                if (cstate != CState.Attack) break; // the hit may have triggered a core strike
                if (t >= 0.18f && attackQueued)
                {
                    attackQueued = false;
                    StartSwing();
                }
                else if (t >= 0.3f) cstate = CState.Idle;
                break;
            }

            case CState.Heal:
                if (!flaskCracked && Time.time >= crackAt) CrackFlask();
                if (Time.time >= stateEnd) cstate = CState.Idle;
                break;

            case CState.Stagger:
                if (Time.time >= stateEnd) cstate = CState.Idle;
                break;
        }
    }

    // ------------------------------------------------------------------ offense

    void StartSwing()
    {
        combo = Time.time < comboUntil ? (combo + 1) % 3 : 0;
        comboUntil = Time.time + 0.65f;
        cstate = CState.Attack;
        attackStart = Time.time;
        hitDone = false;
        attackQueued = false;
        sword.PlaySwing(combo);
        SoundBank.Play2D("swing", 0.8f, Random.Range(0.9f, 1.15f));
    }

    void SwordHit()
    {
        Vector3 origin = cam.transform.position;
        Vector3 fwd = cam.transform.forward;
        // The weak point takes priority: a sword blow that reaches it destroys it.
        if (CoreInReach())
        {
            if (gm.boss.HandFinisherNow && heartFinisher) StartCoroutine(heartFinisher.Run());
            else StartCoroutine(CoreStrike());
            return;
        }
        Vector3 c = origin + fwd * (swordRange * 0.6f);
        var cols = Physics.OverlapSphere(c, swordRange * 0.45f, ~((1 << 2) | (1 << 8)), QueryTriggerInteraction.Collide);
        foreach (var col in cols)
        {
            var part = col.GetComponentInParent<BossPart>();
            if (!part || !part.boss) continue;
            Vector3 p = col.ClosestPoint(origin + fwd * 0.5f);
            part.boss.OnSwordHit(swordPosture);
            gm.fx.Sparks(p, (origin - p), 14, 9f, false, 0.04f);
            SoundBank.PlayAt("swordhit", p, 0.9f, Random.Range(0.9f, 1.1f), 0.5f);
            gm.Hitstop(0.04f);
            camFX.Kick(new Vector3(-1.2f, Random.Range(-0.8f, 0.8f), 0f));
            camFX.Shake(0.08f);
            return;
        }
        if (Physics.Raycast(origin, fwd, out RaycastHit hit, swordRange, ~((1 << 2) | (1 << 8)), QueryTriggerInteraction.Ignore))
        {
            gm.fx.Sparks(hit.point, hit.normal, 8, 6f, false, 0.03f);
            SoundBank.PlayAt("swordhit", hit.point, 0.5f, 1.4f, 0.5f);
            camFX.Kick(new Vector3(-0.8f, 0f, 0f));
        }
    }

    /// <summary>True when the boss's weak point is open and within sword reach in front of the player.</summary>
    bool CoreInReach()
    {
        var boss = gm.boss;
        if (!boss || !boss.CoreOpen) return false;
        Vector3 cp = cam.transform.position;
        Vector3 d = boss.core.transform.position - cp;
        float dist = d.magnitude;
        if (dist > coreReach) return false;
        if (Vector3.Angle(cam.transform.forward, d) > (dist < 2f ? 70f : 40f)) return false;
        if (Physics.Raycast(cp, d / dist, out RaycastHit hit, dist + 1f, ~((1 << 2) | (1 << 8)), QueryTriggerInteraction.Ignore))
            return hit.collider == boss.core.col;
        return false;
    }

    /// <summary>
    /// The sword reaches the core: freeze-frame, the core shatters, the boss changes phase
    /// and the shockwave throws the player far back (no chaining phases during the transition).
    /// </summary>
    IEnumerator CoreStrike()
    {
        var boss = gm.boss;
        Vector3 corePos = boss.core.transform.position;
        cstate = CState.Execute;
        sword.SetBlocking(false);
        boss.OnExecutionStart();
        motor.BeginLock();
        motor.LookToward(corePos, 1000f, 1f);

        sword.PlayThrust();
        SoundBank.Play2D("execute", 1f);
        SoundBank.Play2D("shatter", 0.8f);
        gm.Hitstop(0.16f);
        camFX.Shake(0.9f);
        camFX.Kick(new Vector3(-6f, 0f, 0f));
        gm.hud.Flash(boss.CoreColor, 0.6f);
        gm.fx.CoreShatter(corePos);
        yield return new WaitForSecondsRealtime(0.18f);

        gm.SlowMo(0.35f, 0.7f);
        boss.OnCoreDestroyed();

        // Phase-change bump: a shockwave from the core blasts the player away from the boss.
        Vector3 away = motor.transform.position - boss.transform.position;
        away.y = 0f;
        if (away.sqrMagnitude < 0.01f) away = -motor.transform.forward;
        away.Normalize();
        gm.fx.Shockwave(corePos, 6f, 0.5f);
        SoundBank.Play2D("impact", 1f, 0.8f);
        camFX.FovKick(-12f);
        motor.EndLock(away * phaseKnockback + Vector3.up * 11f);
        invulnUntil = Time.time + 1.6f;
        cstate = CState.Idle;
    }

    public void SetInvulnerable(float seconds) { invulnUntil = Time.time + seconds; }

    /// <summary>
    /// The mechanical hand brings up an energy flask and crushes it. A hit before the crack interrupts the
    /// gesture (flask kept); once cracked, the fluid keeps flowing into the arm whatever happens.
    /// </summary>
    public void StartHeal()
    {
        bool crush = flaskCrush && flaskCrush.Ready;
        cstate = CState.Heal;
        flaskCracked = false;
        crackAt = Time.time + (crush ? flaskCrush.crackTime : healTime * 0.8f);
        stateEnd = Time.time + healTime;
        sword.PlayHeal(healTime);
        if (crush) flaskCrush.Play();
    }

    void CrackFlask()
    {
        flaskCracked = true;
        flasks--;
        healLeft += flaskHeal;
        healFrom = Time.time + healFlowDelay;
        gm.hud.Flash(new Color(0.45f, 0.75f, 1f), 0.14f);
        camFX.Kick(new Vector3(-1.2f, 0.8f, 0.6f));
        camFX.Shake(0.1f);
        if (flaskCrush && flaskCrush.Ready) flaskCrush.Crack();
        else SoundBank.Play2D("flask_heal", 0.8f);
    }

    // ------------------------------------------------------------------ defense

    public HitOutcome ReceiveAttack(AttackHit a)
    {
        if (cstate == CState.Dead) return HitOutcome.None;
        if (cstate == CState.Execute || Time.time < invulnUntil) return HitOutcome.Dodged;
        if (motor.Invulnerable)
        {
            SoundBank.Play2D("dodge", 0.9f);
            gm.hud.DodgeFlash();
            return HitOutcome.Dodged;
        }

        Vector3 camPos = cam.transform.position;
        Vector3 toSrc = a.source - camPos; toSrc.y = 0f;
        Vector3 f = cam.transform.forward; f.y = 0f;
        bool facing = toSrc.sqrMagnitude < 0.01f || Vector3.Angle(f, toSrc) < 100f;

        if (!a.perilous && facing && cstate != CState.Heal)
        {
            if (Time.time - lastBlockPress <= currentParryWindow) { Parry(a); return HitOutcome.Parried; }
            if (PInput.blockHeld && (cstate == CState.Idle || cstate == CState.Attack)) { Block(a); return HitOutcome.Blocked; }
        }
        TakeHit(a);
        return HitOutcome.Hit;
    }

    Vector3 SparkPoint(Vector3 source)
    {
        Vector3 camPos = cam.transform.position;
        Vector3 d = source - camPos; d.y = 0f;
        d = d.sqrMagnitude > 0.01f ? d.normalized : cam.transform.forward;
        return camPos + (d + cam.transform.forward).normalized * 1.1f + Vector3.down * 0.12f;
    }

    void Parry(AttackHit a)
    {
        gm.parries++;
        gm.boss.OnParried(a.posture);
        Vector3 p = SparkPoint(a.source);
        gm.fx.Sparks(p, (a.source - p), 45, 14f, false, 0.06f);
        gm.fx.Sparks(p, Vector3.up, 12, 6f, true, 0.05f);
        gm.fx.Flash(p, new Color(1f, 0.85f, 0.6f), 6f, 10f, 0.15f);
        SoundBank.Play2D("parry", 1f, Random.Range(0.96f, 1.04f));
        gm.Hitstop(0.09f);
        camFX.Kick(new Vector3(-3.5f, Random.Range(-1.5f, 1.5f), Random.Range(-2f, 2f)));
        camFX.Shake(0.22f);
        gm.hud.Flash(Color.white, 0.22f);
        gm.hud.ParryText();
        sword.PlayParry();
        Vector3 back = -(a.source - motor.transform.position); back.y = 0f;
        motor.AddImpulse(back.normalized * 2f);
        invulnUntil = Time.time + 0.12f;
    }

    void Block(AttackHit a)
    {
        gm.blocks++;
        float dmg = a.damage * blockDamageRatio;
        health -= dmg;
        gm.boss.OnBlocked();
        Vector3 p = SparkPoint(a.source);
        gm.fx.Sparks(p, (a.source - p), 18, 8f, true, 0.05f);
        SoundBank.Play2D("block", 0.7f, Random.Range(0.95f, 1.05f));
        gm.Hitstop(0.05f);
        camFX.Kick(new Vector3(-2f, 0f, 0f));
        camFX.Shake(0.25f);
        gm.hud.Hurt(0.35f);
        sword.PlayBlockHit();
        Vector3 back = -(a.source - motor.transform.position); back.y = 0f;
        motor.AddImpulse(back.normalized * 5f);
        invulnUntil = Time.time + 0.12f;
        if (health <= 0f) Die();
    }

    void TakeHit(AttackHit a)
    {
        gm.hitsTaken++;
        health -= a.damage;
        SoundBank.Play2D("hurt", 1f);
        camFX.Shake(0.65f);
        camFX.Kick(new Vector3(-4f, Random.Range(-4f, 4f), Random.Range(-5f, 5f)));
        gm.hud.Hurt(1f);
        gm.Hitstop(0.06f);
        motor.AddImpulse(a.knockback);
        sword.Cancel();
        if (flaskCrush) flaskCrush.Cancel();
        cstate = CState.Stagger;
        stateEnd = Time.time + 0.35f;
        invulnUntil = Time.time + 0.45f;
        if (health <= 0f) Die();
    }

    void Die()
    {
        health = 0f;
        cstate = CState.Dead;
        sword.Cancel();
        motor.Die();
        gm.OnPlayerDeath();
    }
}
