using UnityEngine;

/// <summary>
/// Central input snapshot, refreshed once per frame by GameManager.
/// Supports AZERTY (ZQSD) and QWERTY (WASD) at the same time.
/// A test bot can replace the real input through botFill.
/// </summary>
public static class PInput
{
    public static Vector2 move, look;
    public static bool jumpDown, dashDown, crouchHeld, crouchDown, attackDown, blockDown, blockHeld, healDown, execDown;

    /// <summary>When set, real input is ignored and this callback fills the fields instead.</summary>
    public static System.Action botFill;

    public static void Clear()
    {
        move = look = Vector2.zero;
        jumpDown = dashDown = crouchHeld = crouchDown = attackDown = blockDown = blockHeld = healDown = execDown = false;
    }

    public static void Poll()
    {
        if (botFill != null)
        {
            Clear();
            botFill();
            return;
        }

        float x = 0f, z = 0f;
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) x += 1f;
        if (Input.GetKey(KeyCode.Q) || Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) x -= 1f;
        if (Input.GetKey(KeyCode.Z) || Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) z += 1f;
        if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) z -= 1f;
        move = Vector2.ClampMagnitude(new Vector2(x, z), 1f);
        look = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"));

        jumpDown = Input.GetKeyDown(KeyCode.Space);
        dashDown = Input.GetKeyDown(KeyCode.LeftShift) || Input.GetKeyDown(KeyCode.RightShift);
        crouchHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C);
        crouchDown = Input.GetKeyDown(KeyCode.LeftControl) || Input.GetKeyDown(KeyCode.C);
        attackDown = Input.GetMouseButtonDown(0);
        blockDown = Input.GetMouseButtonDown(1);
        blockHeld = Input.GetMouseButton(1);
        healDown = Input.GetKeyDown(KeyCode.R);
        execDown = Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.F);
    }
}
