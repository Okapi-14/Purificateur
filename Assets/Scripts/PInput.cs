using UnityEngine;

/// <summary>
/// Central input snapshot, refreshed once per frame by GameManager.
/// Keys come from KeyBinds (AZERTY and QWERTY at the same time by default, rebindable in the menu).
/// A test bot can replace the real input through botFill.
/// </summary>
public static class PInput
{
    public static Vector2 move, look;
    public static bool jumpDown, dashDown, crouchHeld, crouchDown, attackDown, blockDown, blockHeld, healDown;

    /// <summary>When set, real input is ignored and this callback fills the fields instead.</summary>
    public static System.Action botFill;

    public static void Clear()
    {
        move = look = Vector2.zero;
        jumpDown = dashDown = crouchHeld = crouchDown = attackDown = blockDown = blockHeld = healDown = false;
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
        if (KeyBinds.Held(GameAction.Right)) x += 1f;
        if (KeyBinds.Held(GameAction.Left)) x -= 1f;
        if (KeyBinds.Held(GameAction.Forward)) z += 1f;
        if (KeyBinds.Held(GameAction.Back)) z -= 1f;
        move = Vector2.ClampMagnitude(new Vector2(x, z), 1f);
        look = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"));

        jumpDown = KeyBinds.Down(GameAction.Jump);
        dashDown = KeyBinds.Down(GameAction.Dash);
        crouchHeld = KeyBinds.Held(GameAction.Crouch);
        crouchDown = KeyBinds.Down(GameAction.Crouch);
        attackDown = KeyBinds.Down(GameAction.Attack);
        blockDown = KeyBinds.Down(GameAction.Block);
        blockHeld = KeyBinds.Held(GameAction.Block);
        healDown = KeyBinds.Down(GameAction.Heal);
    }
}
