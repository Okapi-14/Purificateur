using System.Collections;
using UnityEngine;

/// <summary>
/// Coup de grâce de la phase 3 : pas d'épée. Le bras gauche mécanique du purificateur plonge dans la
/// poitrine du chevalier, referme ses doigts sur le cœur, l'arrache, le lève devant ses yeux et le broie :
/// le cœur explose en pétales et flocons bleus. (Lore : le bras du purificateur se nourrit de cette
/// énergie vitale ; ses propres veines s'allument au contact du cœur.)
/// Tout est chronométré en temps réel pour rester lisible pendant les ralentis.
/// </summary>
public class HeartFinisher : MonoBehaviour
{
    public MechArm arm;
    public PlayerMotor motor;
    public PlayerCombat combat;
    public SwordViewModel sword;
    public Camera cam;

    public bool Running { get; private set; }

    public IEnumerator Run()
    {
        var gm = GameManager.I;
        var boss = gm.boss as KnightBoss;
        if (!boss || Running) yield break;
        Running = true;

        combat.cstate = PlayerCombat.CState.Execute;
        sword.SetBlocking(false);
        sword.Cancel();
        boss.FinisherBegin();
        motor.BeginLock();
        if (sword.sword) sword.sword.gameObject.SetActive(false);
        arm.Show(true);
        arm.driven = true;
        Vector3 armFrom = arm.root.position + arm.root.rotation * arm.palmOffset;
        Vector3 armFromFwd = arm.root.forward;
        if (!arm.showAtRest)
        {
            armFrom = cam.transform.position + cam.transform.TransformDirection(new Vector3(-0.3f, -0.6f, 0.1f));
            armFromFwd = cam.transform.forward;
        }
        if (arm.pulse) { arm.pulse.glow = 1f; arm.pulse.bpm = 70f; }
        SoundBank.Play2D("execute", 0.9f, 0.85f);

        Transform heart = boss.heartMesh;
        float K = boss.K;
        // Le chevalier est un géant effondré : le joueur se hisse face à sa poitrine, la caméra dans l'axe du cœur.
        Vector3 camOffset = cam.transform.position - motor.transform.position;
        Vector3 startPos = motor.transform.position;
        float groundY = boss.transform.position.y;

        // ---------------------------------------------------------------- A. il s'avance, le bras se lève
        float t = 0f;
        Vector3 standPos = Vector3.zero;
        while (t < 0.38f)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.SmoothStep(0f, 1f, t / 0.38f);
            Vector3 h = heart.position;
            Vector3 n = boss.torso.forward; n.y = Mathf.Min(n.y, 0.2f); n.Normalize();
            Vector3 camWant = h + n * (0.14f * K + 0.5f);
            standPos = camWant - camOffset;
            standPos.y = Mathf.Max(standPos.y, groundY);
            motor.transform.position = Vector3.Lerp(startPos, standPos, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.6f;
            motor.LookToward(h, 14f, Time.unscaledDeltaTime);
            Vector3 dir = (h - cam.transform.position).normalized;
            Vector3 ready = cam.transform.position + cam.transform.TransformDirection(new Vector3(-0.16f, -0.24f, 0.32f));
            arm.Reach(Vector3.Lerp(armFrom, ready, k), Vector3.Slerp(armFromFwd, dir, k), cam.transform.up);
            arm.curl = Mathf.Lerp(arm.restCurl, 0f, k);
            yield return null;
        }

        // ---------------------------------------------------------------- B. la main plonge dans la poitrine
        Vector3 from = arm.root.position + arm.root.rotation * arm.palmOffset;
        t = 0f;
        while (t < 0.16f)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / 0.16f);
            k = k * k;
            Vector3 dir = (heart.position - cam.transform.position).normalized;
            arm.Reach(Vector3.Lerp(from, heart.position, k), dir, cam.transform.up);
            arm.curl = 0f;
            motor.LookToward(heart.position, 14f, Time.unscaledDeltaTime);
            yield return null;
        }
        boss.FinisherStage(0);
        gm.Hitstop(0.14f);
        motor.camFX.Shake(0.55f);
        motor.camFX.Kick(new Vector3(-3f, 2f, 3f));
        PetalBurst.Spawn(heart.position, boss.petalMat, boss.flakeMat, boss.haloMat, 0.12f);
        gm.fx.Flash(heart.position, new Color(0.4f, 0.7f, 1f), 9f, 7f, 0.4f);
        gm.hud.Flash(new Color(0.55f, 0.8f, 1f), 0.25f);
        SoundBank.Play2D("impact", 1f, 0.75f);
        SoundBank.Play2D("block", 0.9f, 0.55f);
        if (arm.pulse) arm.pulse.Surge(3f);

        // ---------------------------------------------------------------- C. les doigts se referment sur le cœur
        t = 0f;
        while (t < 0.45f)
        {
            t += Time.unscaledDeltaTime;
            arm.curl = Mathf.SmoothStep(0f, 0.62f, t / 0.3f);
            if (boss.pulse) boss.pulse.scaleMul = Mathf.Lerp(1f, 0.42f, Mathf.SmoothStep(0f, 1f, t / 0.35f)); // le cœur se contracte dans la main
            Vector3 dir = (heart.position - cam.transform.position).normalized;
            arm.Reach(heart.position + Random.insideUnitSphere * 0.004f, dir, cam.transform.up);
            motor.camFX.Shake(0.02f);
            yield return null;
        }
        SoundBank.Play2D("hum", 1f, 2.2f);

        // ---------------------------------------------------------------- D. il l'arrache
        Vector3 grabDir = (heart.position - cam.transform.position).normalized;
        Vector3 grabPoint = heart.position;
        Transform torn = null;
        t = 0f;
        while (t < 0.6f)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.08f) / 0.45f));
            if (torn == null && t > 0.1f)
            {
                if (boss.pulse) boss.pulse.beatTransform = null;
                torn = boss.DetachHeart();
                torn.SetParent(arm.palm, true);
                boss.FinisherStage(1);
                gm.SlowMo(0.35f, 1.1f);
                gm.fx.Flash(grabPoint, new Color(0.4f, 0.7f, 1f), 10f, 9f, 0.5f);
                PetalBurst.Spawn(grabPoint, boss.petalMat, boss.flakeMat, boss.haloMat, 0.22f);
                SoundBank.Play2D("break", 1f, 1.3f);
                SoundBank.Play2D("shatter", 0.8f, 1.4f);
                motor.camFX.Shake(0.6f);
                motor.camFX.Kick(new Vector3(4f, -2f, -4f));
                gm.hud.Flash(new Color(0.5f, 0.75f, 1f), 0.35f);
            }
            Vector3 p = grabPoint - grabDir * (0.32f + 0.12f * K) * k + Vector3.up * 0.03f * k;
            arm.Reach(p, grabDir, cam.transform.up);
            motor.LookToward(boss.head.position * 0.4f + p * 0.6f, 6f, Time.unscaledDeltaTime);
            yield return null;
        }

        // ---------------------------------------------------------------- E. il le lève devant ses yeux ; le chevalier tend la main vers son cœur
        Vector3 held0 = arm.root.position + arm.root.rotation * arm.palmOffset;
        t = 0f;
        bool reached = false;
        while (t < 0.85f)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.SmoothStep(0f, 1f, t / 0.6f);
            if (!reached && t > 0.25f) { reached = true; boss.FinisherStage(2); }
            Vector3 target = cam.transform.position + cam.transform.forward * 0.42f - cam.transform.up * 0.05f + cam.transform.right * 0.02f;
            Vector3 fwd = Vector3.Slerp(grabDir, (cam.transform.forward + cam.transform.right * 0.6f).normalized, k);
            arm.Reach(Vector3.Lerp(held0, target, k), fwd, cam.transform.up);
            arm.curl = 0.62f + 0.06f * Mathf.Sin(t * 40f);
            if (boss.pulse) { boss.pulse.bpm = 190f; boss.pulse.Surge(1.5f); }
            motor.LookToward(boss.head.position * 0.5f + target * 0.5f, 3f, Time.unscaledDeltaTime);
            yield return null;
        }

        // ---------------------------------------------------------------- F. il le broie
        t = 0f;
        Vector3 hs = torn ? torn.localScale : Vector3.one;
        while (t < 0.22f)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / 0.22f);
            arm.curl = Mathf.Lerp(0.62f, 1f, k * k);
            if (torn) torn.localScale = Vector3.Scale(hs, new Vector3(1f - 0.3f * k, 1f + 0.15f * k, 1f - 0.3f * k));
            motor.camFX.Shake(0.03f);
            yield return null;
        }
        Vector3 burst = torn ? torn.position : arm.palm.position;
        if (torn) torn.gameObject.SetActive(false);
        PetalBurst.Spawn(burst, boss.petalMat, boss.flakeMat, boss.haloMat, 1f);
        gm.fx.Flash(burst, new Color(0.45f, 0.75f, 1f), 14f, 14f, 1.4f);
        gm.hud.Flash(new Color(0.7f, 0.88f, 1f), 0.8f);
        gm.SlowMo(0.2f, 1.6f);
        motor.camFX.Shake(0.85f);
        motor.camFX.Kick(new Vector3(-5f, 0f, 0f));
        motor.camFX.FovKick(-10f);
        SoundBank.Play2D("shatter", 1f, 0.9f);
        SoundBank.Play2D("execute", 1f, 1.1f);
        SoundBank.Play2D("break", 1f, 0.7f);
        if (arm.pulse) arm.pulse.Surge(4f);
        boss.OnCoreDestroyed();

        // ---------------------------------------------------------------- G. la main s'ouvre, les pétales retombent
        Vector3 hold = arm.root.position;
        Quaternion holdRot = arm.root.rotation;
        t = 0f;
        while (t < 1.9f)
        {
            t += Time.unscaledDeltaTime;
            arm.curl = Mathf.Lerp(1f, 0.08f, Mathf.SmoothStep(0f, 1f, t / 0.9f));
            float down = Mathf.SmoothStep(0f, 1f, (t - 1.1f) / 0.8f);
            arm.root.position = hold + (-cam.transform.up * 0.55f - cam.transform.forward * 0.1f) * down;
            arm.root.rotation = holdRot;
            yield return null;
        }
        arm.driven = false;
        if (!arm.showAtRest) arm.Show(false);
        if (arm.pulse) { arm.pulse.glow = 0.6f; arm.pulse.bpm = 70f; }
        if (sword.sword) sword.sword.gameObject.SetActive(true);
        Vector3 back = motor.transform.position - boss.transform.position; back.y = 0f;
        motor.EndLock(back.normalized * 2f);
        combat.SetInvulnerable(2f);
        combat.cstate = PlayerCombat.CState.Idle;
        Running = false;
    }

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
}
