using UnityEngine;

/// <summary>
/// Procedural first-person sword animation (no animation clips):
/// idle sway, 3-hit combo, block guard, parry flick, block recoil, heal, execution thrust.
/// </summary>
public class SwordViewModel : MonoBehaviour
{
    public Transform sword;     // grip pivot, child of the camera
    public Transform tip;       // blade tip, for effects
    public GameObject vial;     // heal vial, shown while healing
    public PlayerMotor motor;

    enum Anim { None, Swing, Parry, BlockHit, ThrustWind, Thrust, Heal }
    Anim anim;
    float animStart, animDur;
    int swingIndex;
    bool blocking;

    Vector3 curPos;
    Quaternion curRot;
    Vector2 sway;

    static readonly Vector3 IdlePos = new Vector3(0.30f, -0.34f, 0.62f);
    static readonly Vector3 IdleRot = new Vector3(40f, -12f, -16f);
    static readonly Vector3 BlockPos = new Vector3(0.24f, -0.14f, 0.55f);
    static readonly Vector3 BlockRot = new Vector3(14f, -6f, 84f);

    // Swing keyframes: start pose (A) and end pose (B).
    static readonly Vector3[] SwingAPos = { new Vector3(0.48f, 0.05f, 0.45f), new Vector3(-0.42f, -0.08f, 0.5f), new Vector3(0.12f, 0.28f, 0.42f) };
    static readonly Vector3[] SwingARot = { new Vector3(20f, 0f, -62f), new Vector3(85f, 0f, 82f), new Vector3(-22f, 0f, -6f) };
    static readonly Vector3[] SwingBPos = { new Vector3(-0.36f, -0.36f, 0.6f), new Vector3(0.48f, -0.2f, 0.55f), new Vector3(0.05f, -0.46f, 0.66f) };
    static readonly Vector3[] SwingBRot = { new Vector3(102f, 0f, 62f), new Vector3(85f, 0f, -82f), new Vector3(112f, 0f, -6f) };

    void Start()
    {
        curPos = IdlePos;
        curRot = Quaternion.Euler(IdleRot);
        if (vial) vial.SetActive(false);
    }

    public void SetBlocking(bool b) { blocking = b; }
    public void PlaySwing(int index) { swingIndex = index % 3; Begin(Anim.Swing, 0.3f); }
    public void PlayParry() { Begin(Anim.Parry, 0.2f); }
    public void PlayBlockHit() { Begin(Anim.BlockHit, 0.18f); }
    public void PlayThrustWind() { Begin(Anim.ThrustWind, 10f); }
    public void PlayThrust() { Begin(Anim.Thrust, 0.55f); }
    public void PlayHeal(float dur) { Begin(Anim.Heal, dur); }
    public void Cancel() { anim = Anim.None; }

    void Begin(Anim a, float dur)
    {
        anim = a;
        animStart = Time.time;
        animDur = dur;
    }

    static float EaseOut(float t) => 1f - (1f - t) * (1f - t) * (1f - t);
    static float Smooth(float t) => t * t * (3f - 2f * t);

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        float t = animDur > 0f ? Mathf.Clamp01((Time.time - animStart) / animDur) : 1f;
        if (anim != Anim.None && t >= 1f && anim != Anim.ThrustWind) anim = Anim.None;

        Vector3 basePos = blocking ? BlockPos : IdlePos;
        Quaternion baseRot = Quaternion.Euler(blocking ? BlockRot : IdleRot);
        Vector3 pos = basePos;
        Quaternion rot = baseRot;
        bool direct = false;

        switch (anim)
        {
            case Anim.Swing:
            {
                int i = swingIndex;
                Quaternion ra = Quaternion.Euler(SwingARot[i]), rb = Quaternion.Euler(SwingBRot[i]);
                float tt = t * 0.3f; // seconds
                if (tt < 0.05f)
                {
                    float k = Smooth(tt / 0.05f);
                    pos = Vector3.Lerp(IdlePos, SwingAPos[i], k); rot = Quaternion.Slerp(Quaternion.Euler(IdleRot), ra, k);
                }
                else if (tt < 0.14f)
                {
                    float k = EaseOut((tt - 0.05f) / 0.09f);
                    pos = Vector3.Lerp(SwingAPos[i], SwingBPos[i], k); rot = Quaternion.Slerp(ra, rb, k);
                    pos += Vector3.forward * Mathf.Sin(k * Mathf.PI) * 0.15f;
                }
                else
                {
                    float k = Smooth((tt - 0.14f) / 0.16f);
                    pos = Vector3.Lerp(SwingBPos[i], IdlePos, k); rot = Quaternion.Slerp(rb, Quaternion.Euler(IdleRot), k);
                }
                direct = true;
                break;
            }
            case Anim.Parry:
            {
                float k = Mathf.Sin(t * Mathf.PI);
                pos = BlockPos + new Vector3(0.03f, 0.08f, 0.1f) * k;
                rot = Quaternion.Euler(BlockRot + new Vector3(-28f, 10f, 14f) * k);
                direct = true;
                break;
            }
            case Anim.BlockHit:
            {
                float k = Mathf.Sin(t * Mathf.PI);
                pos = BlockPos + new Vector3(0f, -0.06f, -0.14f) * k;
                rot = Quaternion.Euler(BlockRot + new Vector3(12f, 0f, -6f) * k);
                direct = true;
                break;
            }
            case Anim.ThrustWind:
                pos = new Vector3(0.22f, -0.12f, 0.22f);
                rot = Quaternion.Euler(90f, 0f, 0f);
                break;
            case Anim.Thrust:
            {
                float tt = t * animDur;
                float k = EaseOut(Mathf.Clamp01(tt / 0.08f));
                pos = Vector3.Lerp(new Vector3(0.22f, -0.12f, 0.22f), new Vector3(0.06f, -0.06f, 1.0f), k);
                rot = Quaternion.Euler(90f, 0f, 0f);
                if (tt > 0.35f)
                {
                    float r = Smooth((tt - 0.35f) / 0.2f);
                    pos = Vector3.Lerp(pos, basePos, r); rot = Quaternion.Slerp(rot, baseRot, r);
                }
                direct = true;
                break;
            }
            case Anim.Heal:
                pos = new Vector3(0.42f, -0.62f, 0.4f);
                rot = Quaternion.Euler(70f, -20f, -20f);
                break;
        }
        if (vial) vial.SetActive(anim == Anim.Heal);

        // Sway with mouse movement and bob with running.
        sway = Vector2.Lerp(sway, -PInput.look * 0.012f, 1f - Mathf.Exp(-10f * dt));
        sway = Vector2.ClampMagnitude(sway, 0.06f);
        float sp = motor ? new Vector2(motor.velocity.x, motor.velocity.z).magnitude : 0f;
        float bob = motor && motor.Grounded ? Mathf.Sin(Time.time * 11f) * 0.012f * Mathf.Clamp01(sp / 10f) : 0f;
        pos += new Vector3(sway.x, sway.y + bob, 0f);

        float sharp = direct ? 60f : 18f;
        curPos = Vector3.Lerp(curPos, pos, 1f - Mathf.Exp(-sharp * Mathf.Max(dt, 0.0001f)));
        curRot = Quaternion.Slerp(curRot, rot, 1f - Mathf.Exp(-sharp * Mathf.Max(dt, 0.0001f)));
        sword.localPosition = curPos;
        sword.localRotation = curRot;
    }
}
