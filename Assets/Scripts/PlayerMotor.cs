using UnityEngine;

/// <summary>
/// First-person movement: run, jump + double jump, dash (with i-frames), crouch, slide,
/// wallrun, wall climb with ledge mantle. Built on CharacterController.
/// All tuning values are public so they can be tweaked live in the Inspector.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class PlayerMotor : MonoBehaviour
{
    public Transform cameraHolder;
    public CameraFX camFX;

    [Header("Ground")]
    public float runSpeed = 10f;
    public float crouchSpeed = 5f;
    public float groundAccel = 80f;
    public float groundDecel = 70f;

    [Header("Air")]
    public float airAccel = 30f;
    public float gravity = 28f;
    public float fallMultiplier = 1.3f;
    public float maxFall = 45f;
    public float jumpHeight = 2.2f;
    public float doubleJumpHeight = 1.6f;
    public float coyoteTime = 0.12f;
    public float bufferTime = 0.14f;

    [Header("Dash")]
    public float dashSpeed = 50f;
    public float dashTime = 0.18f;
    public float dashCooldown = 0.5f;
    public float dashIFrames = 0.22f;
    public float dashExitSpeed = 14f;

    [Header("Slide")]
    public float slideSpeed = 16f;
    public float slideFriction = 8f;
    public float slideMinSpeed = 6f;
    public float slideMaxTime = 1.2f;

    [Header("Wall")]
    public float wallRunSpeed = 12f;
    public float wallRunMaxTime = 1.6f;
    public float wallClimbSpeed = 9f;
    public float wallClimbTime = 0.55f;

    [Header("Body")]
    public float standHeight = 1.8f;
    public float crouchHeight = 1.0f;

    public enum MState { Ground, Air, Slide, WallRun, WallClimb, Dash, Locked }

    [Header("Debug")]
    public MState state = MState.Air;
    public Vector3 velocity;
    public float yaw, pitch;

    public bool Crouched => crouched;
    public bool Grounded => state == MState.Ground || state == MState.Slide;
    public float Height => cc ? cc.height : standHeight;
    public bool Invulnerable => Time.time < iframeUntil;
    public CharacterController Controller => cc;

    const int EnvMask = ~((1 << 2) | (1 << 8));

    CharacterController cc;
    bool crouched;
    float coyoteUntil, jumpPressedAt = -10f, dashPressedAt = -10f;
    bool doubleJump = true, climbAvailable = true;
    int airDashes = 1;
    float dashEnd, nextDash, iframeUntil;
    Vector3 dashDir;
    float slideTimer, slideCur;
    Vector3 slideDir;
    Vector3 wallNormal, lastWallNormal;
    float wallRunTimer, wallRunSpeedCur, lastWallTime = -10f;
    float climbTimer;
    float eyeCur = 1.62f, bobT, landDip;
    float deathT = -1f;

    void Awake()
    {
        cc = GetComponent<CharacterController>();
        yaw = transform.eulerAngles.y;
    }

    // ------------------------------------------------------------------ main loop

    void Update()
    {
        var gm = GameManager.I;
        if (PInput.jumpDown) jumpPressedAt = Time.time;
        if (PInput.dashDown) dashPressedAt = Time.time;

        float dt = Time.deltaTime;
        if (deathT >= 0f) { DeathCamera(dt); return; }
        if (gm && !gm.Playing) return;

        Look();
        if (dt <= 0f) return;
        if (state == MState.Locked) { UpdateCamera(dt); return; }

        Vector3 wish = WishDir();
        bool grounded = cc.isGrounded;

        switch (state)
        {
            case MState.Ground: UpdateGround(wish, grounded, dt); break;
            case MState.Air: UpdateAir(wish, grounded, dt); break;
            case MState.Slide: UpdateSlide(wish, grounded, dt); break;
            case MState.WallRun: UpdateWallRun(wish, grounded, dt); break;
            case MState.WallClimb: UpdateWallClimb(dt); break;
            case MState.Dash: UpdateDash(grounded); break;
        }

        UpdateCapsule(dt);
        if (state != MState.Locked)
        {
            CollisionFlags flags = cc.Move(velocity * dt);
            if ((flags & CollisionFlags.Above) != 0 && velocity.y > 0f) velocity.y = 0f;
        }
        UpdateCamera(dt);
    }

    void UpdateGround(Vector3 wish, bool grounded, float dt)
    {
        if (!grounded)
        {
            state = MState.Air;
            coyoteUntil = Time.time + coyoteTime;
            if (velocity.y < 0f) velocity.y = 0f;
            return;
        }
        Vector3 h = Flat(velocity);
        if (PInput.crouchDown && h.magnitude > 7f) { StartSlide(h); return; }
        crouched = PInput.crouchHeld || (crouched && CeilingBlocked());

        float target = crouched ? crouchSpeed : runSpeed;
        Vector3 targetV = wish * target;
        float accel = wish.sqrMagnitude > 0.01f ? groundAccel : groundDecel;
        if (h.magnitude > target + 0.5f && Vector3.Dot(h, wish) > 0.5f) accel = 22f; // keep momentum a bit
        h = Vector3.MoveTowards(h, targetV, accel * dt);
        velocity = h + Vector3.down * 4f;

        if (JumpBuffered())
        {
            ConsumeJump();
            if (TryWallClimb()) return;
            DoJump(jumpHeight);
            return;
        }
        if (DashBuffered()) StartDash(wish);
    }

    void UpdateAir(Vector3 wish, bool grounded, float dt)
    {
        if (grounded && velocity.y <= 0f) { Land(); return; }

        float g = gravity * (velocity.y < 0f ? fallMultiplier : 1f);
        velocity.y = Mathf.Max(velocity.y - g * dt, -maxFall);

        Vector3 h = Flat(velocity);
        float cap = Mathf.Max(h.magnitude, runSpeed);
        Vector3 nh = h + wish * airAccel * dt;
        if (nh.magnitude > cap) nh = nh.normalized * cap;
        velocity = new Vector3(nh.x, velocity.y, nh.z);

        if (JumpBuffered())
        {
            if (Time.time < coyoteUntil) { ConsumeJump(); DoJump(jumpHeight); return; }
            if (TryWallClimb()) { ConsumeJump(); return; }
            if (doubleJump) { ConsumeJump(); doubleJump = false; DoJump(doubleJumpHeight); return; }
        }
        if (airDashes > 0 && DashBuffered()) { airDashes--; StartDash(wish); return; }
        TryStartWallRun();
    }

    void UpdateSlide(Vector3 wish, bool grounded, float dt)
    {
        crouched = true;
        if (!grounded) { state = MState.Air; coyoteUntil = Time.time + coyoteTime; return; }
        slideTimer += dt;
        slideCur -= slideFriction * dt;
        if (wish.sqrMagnitude > 0.01f) slideDir = Vector3.RotateTowards(slideDir, wish, 1.2f * dt, 0f);
        velocity = slideDir * slideCur + Vector3.down * 4f;

        if (JumpBuffered()) { ConsumeJump(); DoJump(jumpHeight); return; }
        if (DashBuffered()) { StartDash(wish); return; }
        if (slideCur < slideMinSpeed || slideTimer > slideMaxTime || !PInput.crouchHeld) state = MState.Ground;
    }

    void UpdateDash(bool grounded)
    {
        velocity = dashDir * dashSpeed;
        bool end = Time.time >= dashEnd || JumpBuffered();
        if (end)
        {
            velocity = dashDir * dashExitSpeed;
            if (grounded) state = MState.Ground;
            else { state = MState.Air; coyoteUntil = 0f; }
        }
    }

    void UpdateWallRun(Vector3 wish, bool grounded, float dt)
    {
        wallRunTimer += dt;
        if (!Physics.Raycast(transform.position + Vector3.up, -wallNormal, out RaycastHit hit, 1.6f, EnvMask, QueryTriggerInteraction.Ignore)
            || Mathf.Abs(hit.normal.y) > 0.3f || IsBoss(hit.collider))
        {
            ExitWall(1.5f);
            return;
        }
        wallNormal = hit.normal;
        if (grounded) { state = MState.Ground; return; }

        Vector3 along = Vector3.Cross(wallNormal, Vector3.up);
        if (Vector3.Dot(along, Flat(velocity)) < 0f) along = -along;
        float gScale = wallRunTimer < 0.9f ? 0.1f : 0.5f;
        velocity.y = Mathf.Max(velocity.y - gravity * gScale * dt, -6f);
        Vector3 hv = along * wallRunSpeedCur - wallNormal * 2f;
        velocity = new Vector3(hv.x, velocity.y, hv.z);

        if (JumpBuffered()) { ConsumeJump(); WallJump(along); return; }
        if (DashBuffered()) { lastWallNormal = wallNormal; lastWallTime = Time.time; StartDash(wish); return; }
        if (PInput.crouchHeld || PInput.move.y < 0.1f || wallRunTimer > wallRunMaxTime) ExitWall(2f);
    }

    void UpdateWallClimb(float dt)
    {
        climbTimer += dt;
        Vector3 chest = transform.position + Vector3.up * (cc.height * 0.8f);
        bool wallAtChest = Physics.Raycast(chest, -wallNormal, out RaycastHit hit, 1.3f, EnvMask, QueryTriggerInteraction.Ignore);
        if (!wallAtChest)
        {
            // Reached the top edge: mantle up and over.
            velocity = -wallNormal * 5.5f + Vector3.up * Mathf.Sqrt(2f * gravity * 1.7f);
            state = MState.Air;
            coyoteUntil = 0f;
            SoundBank.Play2D("jump", 0.8f, 0.8f);
            return;
        }
        wallNormal = hit.normal;
        float speed = wallClimbSpeed * Mathf.Lerp(1f, 0.65f, climbTimer / wallClimbTime);
        velocity = Vector3.up * speed - wallNormal * 1.5f;

        if (JumpBuffered())
        {
            ConsumeJump();
            velocity = wallNormal * 8f + Vector3.up * Mathf.Sqrt(2f * gravity * 1.6f);
            lastWallNormal = wallNormal; lastWallTime = Time.time;
            state = MState.Air; coyoteUntil = 0f;
            doubleJump = true;
            SoundBank.Play2D("jump", 0.8f, 1.1f);
            return;
        }
        if (climbTimer > wallClimbTime || PInput.move.y < 0.1f)
        {
            velocity = Vector3.up * 1.5f + wallNormal * 1f;
            lastWallNormal = wallNormal; lastWallTime = Time.time;
            state = MState.Air;
        }
    }

    // ------------------------------------------------------------------ actions

    void DoJump(float height)
    {
        velocity.y = Mathf.Sqrt(2f * gravity * height);
        state = MState.Air;
        coyoteUntil = 0f;
        if (!CeilingBlocked()) crouched = false;
        SoundBank.Play2D("jump", 0.7f, height < jumpHeight ? 1.25f : 1f);
    }

    void Land()
    {
        float impact = -velocity.y;
        state = MState.Ground;
        doubleJump = true;
        airDashes = 1;
        climbAvailable = true;
        if (impact > 9f)
        {
            landDip = Mathf.Clamp(impact * 0.01f, 0f, 0.28f);
            SoundBank.Play2D("land", Mathf.Clamp01(impact / 25f));
        }
        Vector3 h = Flat(velocity);
        velocity = h + Vector3.down * 4f;
        if (PInput.crouchHeld && h.magnitude > 7f) StartSlide(h);
    }

    void StartSlide(Vector3 h)
    {
        state = MState.Slide;
        slideDir = h.normalized;
        slideCur = Mathf.Max(h.magnitude, slideSpeed);
        slideTimer = 0f;
        crouched = true;
        camFX.FovKick(6f);
        SoundBank.Play2D("slide", 0.8f);
    }

    void StartDash(Vector3 wish)
    {
        ConsumeDash();
        dashDir = wish.sqrMagnitude > 0.01f ? wish.normalized : FlatForward();
        state = MState.Dash;
        dashEnd = Time.time + dashTime;
        nextDash = Time.time + dashCooldown;
        iframeUntil = Time.time + dashIFrames;
        velocity = dashDir * dashSpeed;
        camFX.FovKick(10f);
        SoundBank.Play2D("dash", 0.9f);
    }

    bool TryWallClimb()
    {
        if (!climbAvailable || PInput.move.y < 0.3f) return false;
        Vector3 fwd = FlatForward();
        if (!Physics.Raycast(transform.position + Vector3.up * 1.0f, fwd, out RaycastHit hit, 1.1f, EnvMask, QueryTriggerInteraction.Ignore)) return false;
        if (Mathf.Abs(hit.normal.y) > 0.3f || IsBoss(hit.collider)) return false;
        if (Vector3.Dot(fwd, -hit.normal) < 0.75f) return false; // must face the wall (about 40 degrees)
        state = MState.WallClimb;
        wallNormal = hit.normal;
        climbTimer = 0f;
        climbAvailable = false;
        crouched = false;
        velocity = Vector3.up * wallClimbSpeed;
        SoundBank.Play2D("jump", 0.8f, 0.9f);
        return true;
    }

    void TryStartWallRun()
    {
        if (PInput.move.y < 0.2f) return;
        Vector3 h = Flat(velocity);
        if (h.magnitude < 4f) return;
        if (Physics.Raycast(transform.position + Vector3.up * 0.1f, Vector3.down, 0.9f, EnvMask, QueryTriggerInteraction.Ignore)) return;
        if (!FindSideWall(out RaycastHit hit)) return;
        if (Time.time - lastWallTime < 0.45f && Vector3.Dot(hit.normal, lastWallNormal) > 0.9f) return;
        Vector3 along = Vector3.Cross(hit.normal, Vector3.up);
        if (Vector3.Dot(along, h) < 0f) along = -along;
        if (Vector3.Dot(along, h.normalized) < 0.3f) return;

        state = MState.WallRun;
        wallNormal = hit.normal;
        wallRunTimer = 0f;
        wallRunSpeedCur = Mathf.Clamp(h.magnitude, wallRunSpeed, 18f);
        velocity.y = Mathf.Clamp(velocity.y, 0f, 3f);
        doubleJump = true;
        airDashes = 1;
        SoundBank.Play2D("land", 0.35f, 1.4f);
    }

    bool FindSideWall(out RaycastHit best)
    {
        best = default;
        bool found = false;
        float bestDist = 99f;
        Vector3 origin = transform.position + Vector3.up;
        Vector3 right = transform.right, fwd = FlatForward();
        for (int s = -1; s <= 1; s += 2)
        {
            Vector3[] dirs = { right * s, (right * s + fwd).normalized, (right * s - fwd * 0.5f).normalized };
            foreach (var d in dirs)
            {
                if (Physics.Raycast(origin, d, out RaycastHit hit, 1.2f, EnvMask, QueryTriggerInteraction.Ignore)
                    && Mathf.Abs(hit.normal.y) < 0.25f && hit.distance < bestDist && !IsBoss(hit.collider))
                {
                    best = hit; bestDist = hit.distance; found = true;
                }
            }
        }
        return found;
    }

    void WallJump(Vector3 along)
    {
        Vector3 look = FlatForward();
        Vector3 hdir = wallNormal * 0.9f + along * 0.6f + look * 0.6f;
        hdir.y = 0f;
        hdir.Normalize();
        float hs = Mathf.Max(wallRunSpeedCur, 11f);
        velocity = hdir * hs;
        velocity.y = Mathf.Sqrt(2f * gravity * 1.9f);
        lastWallNormal = wallNormal;
        lastWallTime = Time.time;
        state = MState.Air;
        coyoteUntil = 0f;
        doubleJump = true;
        SoundBank.Play2D("jump", 0.8f, 1.1f);
    }

    void ExitWall(float push)
    {
        velocity += wallNormal * push;
        lastWallNormal = wallNormal;
        lastWallTime = Time.time;
        state = MState.Air;
        coyoteUntil = 0f;
    }

    // ------------------------------------------------------------------ public API

    public void AddImpulse(Vector3 v)
    {
        if (state == MState.Locked) return;
        velocity += v;
        if (v.y > 0.5f && (state == MState.Ground || state == MState.Slide)) { state = MState.Air; coyoteUntil = 0f; }
        if (state == MState.WallRun || state == MState.WallClimb) state = MState.Air;
    }

    public void BeginLock()
    {
        state = MState.Locked;
        cc.enabled = false;
        velocity = Vector3.zero;
    }

    public void EndLock(Vector3 exitVelocity)
    {
        cc.enabled = true;
        velocity = exitVelocity;
        state = MState.Air;
        coyoteUntil = 0f;
        doubleJump = true;
        airDashes = 1;
        climbAvailable = true;
    }

    /// <summary>Smoothly turns the view toward a world point (used by the execution).</summary>
    public void LookToward(Vector3 point, float sharpness, float dt)
    {
        Vector3 d = point - cameraHolder.position;
        float targetYaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        float targetPitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
        float k = 1f - Mathf.Exp(-sharpness * dt);
        yaw = Mathf.LerpAngle(yaw, targetYaw, k);
        pitch = Mathf.Lerp(pitch, targetPitch, k);
        ApplyLook();
    }

    public void Teleport(Vector3 pos, float newYaw)
    {
        bool was = cc.enabled;
        cc.enabled = false;
        transform.position = pos;
        cc.enabled = was;
        yaw = newYaw;
        pitch = 0f;
        velocity = Vector3.zero;
        state = MState.Air;
        ApplyLook();
    }

    public void SetLook(float newYaw, float newPitch)
    {
        yaw = newYaw;
        pitch = newPitch;
        ApplyLook();
    }

    public void Die()
    {
        state = MState.Locked;
        deathT = 0f;
    }

    // ------------------------------------------------------------------ helpers

    void Look()
    {
        var gm = GameManager.I;
        float s = gm ? gm.sensitivity : 2f;
        bool inv = gm && gm.invertY;
        yaw += PInput.look.x * s;
        pitch -= PInput.look.y * s * (inv ? -1f : 1f);
        pitch = Mathf.Clamp(pitch, -88f, 88f);
        ApplyLook();
    }

    void ApplyLook()
    {
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        cameraHolder.localRotation = Quaternion.Euler(pitch, 0f, 0f);
    }

    void UpdateCapsule(float dt)
    {
        float target = crouched ? crouchHeight : standHeight;
        if (!crouched && cc.height < standHeight - 0.01f && CeilingBlocked()) target = cc.height;
        cc.height = Mathf.MoveTowards(cc.height, target, 7f * dt);
        cc.center = new Vector3(0f, cc.height * 0.5f, 0f);
    }

    bool CeilingBlocked()
    {
        float r = cc.radius * 0.9f;
        Vector3 p = transform.position + Vector3.up * (cc.height - r);
        return Physics.SphereCast(p, r, Vector3.up, out _, standHeight - cc.height + 0.1f, EnvMask, QueryTriggerInteraction.Ignore);
    }

    void UpdateCamera(float dt)
    {
        eyeCur = Mathf.Lerp(eyeCur, cc.height - 0.18f, 1f - Mathf.Exp(-14f * dt));
        Vector3 h = Flat(velocity);
        float sp = h.magnitude;
        if (state == MState.Ground && sp > 1f) bobT += dt * sp * 1.05f;
        float bob = state == MState.Ground ? Mathf.Sin(bobT) * 0.035f * Mathf.Clamp01(sp / runSpeed) : 0f;
        landDip = Mathf.Lerp(landDip, 0f, 1f - Mathf.Exp(-8f * dt));
        cameraHolder.localPosition = new Vector3(0f, eyeCur + bob - landDip, 0f);

        float roll = 0f;
        if (state == MState.WallRun) roll = Vector3.Dot(transform.right, -wallNormal) > 0f ? 12f : -12f;
        else if (state == MState.Slide) roll = 4f;
        camFX.SetRoll(roll);
        camFX.speedFov = Mathf.Clamp01((sp - runSpeed) / 10f) * 8f;
    }

    void DeathCamera(float dt)
    {
        deathT += Time.unscaledDeltaTime;
        float k = Mathf.Clamp01(deathT / 1.2f);
        cameraHolder.localPosition = new Vector3(0f, Mathf.Lerp(eyeCur, 0.35f, k * k), 0f);
        camFX.SetRoll(Mathf.Lerp(0f, 50f, k));
    }

    Vector3 WishDir()
    {
        Vector2 m = PInput.move;
        Vector3 d = transform.right * m.x + FlatForward() * m.y;
        return Vector3.ClampMagnitude(d, 1f);
    }

    Vector3 FlatForward()
    {
        Vector3 f = transform.forward;
        f.y = 0f;
        return f.sqrMagnitude > 0.0001f ? f.normalized : Vector3.forward;
    }

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
    static bool IsBoss(Collider c) => c && c.gameObject.layer == 9;
    bool JumpBuffered() => Time.time - jumpPressedAt <= bufferTime;
    void ConsumeJump() { jumpPressedAt = -10f; }
    bool DashBuffered() => Time.time - dashPressedAt <= bufferTime && Time.time >= nextDash;
    void ConsumeDash() { dashPressedAt = -10f; }
}
