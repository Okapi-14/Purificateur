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
/// heal flasks, and the "Frappe purificatrice" execution on the boss weak point.
/// </summary>
public class PlayerCombat : MonoBehaviour
{
    public PlayerMotor motor;
    public CameraFX camFX;
    public Camera cam;
    public SwordViewModel sword;

    [Header("Health")]
    public float maxHealth = 100f;
    public float health = 100f;
    public int maxFlasks = 3;
    public int flasks = 3;
    public float flaskHeal = 40f;
    public float healTime = 0.8f;

    [Header("Defense")]
    public float parryWindow = 0.2f;
    public float blockDamageRatio = 0.25f;

    [Header("Offense")]
    public float swordRange = 3.2f;
    public float swordPosture = 3f;
    public float executeRange = 9.5f;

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

    GameManager gm;

    void Start()
    {
        gm = GameManager.I;
        health = maxHealth;
        flasks = maxFlasks;
        DisplayHealth = health;
    }

    void Update()
    {
        DisplayHealth = Mathf.MoveTowards(DisplayHealth, health, Time.deltaTime * 35f);
        if (cstate == CState.Dead || !gm || !gm.Playing) { if (sword) sword.SetBlocking(false); return; }

        CoreTargetable = cstate != CState.Execute && CheckCoreTarget();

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
                if ((PInput.execDown || PInput.attackDown) && CoreTargetable) StartCoroutine(Execution());
                else if (PInput.attackDown) StartSwing();
                else if (PInput.healDown && flasks > 0 && health < maxHealth) StartHeal();
                break;

            case CState.Attack:
            {
                float t = Time.time - attackStart;
                if (PInput.attackDown || PInput.execDown) attackQueued = true;
                if (!hitDone && t >= 0.09f) { hitDone = true; SwordHit(); }
                if (t >= 0.18f && attackQueued)
                {
                    attackQueued = false;
                    if (CoreTargetable) StartCoroutine(Execution());
                    else StartSwing();
                }
                else if (t >= 0.3f) cstate = CState.Idle;
                break;
            }

            case CState.Heal:
                if (Time.time >= stateEnd)
                {
                    flasks--;
                    health = Mathf.Min(maxHealth, health + flaskHeal);
                    gm.hud.Flash(new Color(1f, 0.6f, 0.25f), 0.25f);
                    SoundBank.Play2D("heal", 0.8f);
                    cstate = CState.Idle;
                }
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

    bool CheckCoreTarget()
    {
        var boss = gm.boss;
        if (!boss || !boss.core || !boss.core.Targetable) return false;
        Vector3 cp = cam.transform.position;
        Vector3 d = boss.core.transform.position - cp;
        float dist = d.magnitude;
        if (dist > executeRange) return false;
        if (Vector3.Angle(cam.transform.forward, d) > (dist < 3f ? 40f : 18f)) return false;
        if (Physics.Raycast(cp, d / dist, out RaycastHit hit, dist + 1f, ~((1 << 2) | (1 << 8)), QueryTriggerInteraction.Ignore))
            return hit.collider == boss.core.col;
        return false;
    }

    IEnumerator Execution()
    {
        var boss = gm.boss;
        var core = boss.core;
        cstate = CState.Execute;
        sword.SetBlocking(false);
        boss.OnExecutionStart();
        motor.BeginLock();

        Vector3 startCam = cam.transform.parent.position;
        Vector3 corePos = core.transform.position;
        Vector3 dir = (corePos - startCam).normalized;
        Vector3 endCam = corePos - dir * 1.3f;
        Vector3 camOffset = motor.cameraHolder.position - motor.transform.position;
        float dur = Mathf.Clamp(Vector3.Distance(startCam, endCam) / 38f, 0.08f, 0.26f);

        sword.PlayThrustWind();
        camFX.FovKick(18f);
        SoundBank.Play2D("dash", 1f, 0.8f);

        float t = 0f;
        while (t < dur)
        {
            float dt = Time.unscaledDeltaTime;
            t += dt;
            float k = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / dur), 2f);
            motor.transform.position = Vector3.Lerp(startCam, endCam, k) - camOffset;
            motor.LookToward(corePos, 25f, dt);
            yield return null;
        }
        motor.LookToward(corePos, 1000f, 1f);

        // The strike.
        sword.PlayThrust();
        SoundBank.Play2D("execute", 1f);
        SoundBank.Play2D("shatter", 0.8f);
        gm.Hitstop(0.14f);
        camFX.Shake(0.9f);
        camFX.Kick(new Vector3(-6f, 0f, 0f));
        gm.hud.Flash(new Color(1f, 0.55f, 0.15f), 0.6f);
        gm.fx.CoreShatter(corePos);
        yield return new WaitForSecondsRealtime(0.14f);

        gm.SlowMo(0.3f, 0.9f);
        boss.OnCoreDestroyed();
        yield return new WaitForSecondsRealtime(0.3f);

        motor.EndLock(-dir * 6f + Vector3.up * 5f);
        invulnUntil = Time.time + 1.2f;
        cstate = CState.Idle;
    }

    void StartHeal()
    {
        cstate = CState.Heal;
        stateEnd = Time.time + healTime;
        sword.PlayHeal(healTime);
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
        SoundBank.Play2D("block", 1f, Random.Range(0.95f, 1.05f));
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
