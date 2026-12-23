using System;
using UnityEngine;

/// <summary>Actions du joueur, dans l'ordre affiché par la page « Touches ».</summary>
public enum GameAction { Forward, Back, Left, Right, Jump, Dash, Crouch, Attack, Block, Heal }

/// <summary>
/// Touches modifiables et sauvegardées. Par défaut une action accepte plusieurs touches (AZERTY et QWERTY
/// à la fois) ; dès que le joueur en choisit une, elle les remplace toutes.
/// Le projet lit les touches par position physique : sur un AZERTY, la touche Z renvoie KeyCode.W. On garde
/// donc le caractère réellement tapé pour l'afficher.
/// </summary>
public static class KeyBinds
{
    class Bind
    {
        public string label, defaultName, name;
        public KeyCode[] defaults, keys;
    }

    static readonly Bind[] binds =
    {
        B("Avancer", "Z / W", KeyCode.Z, KeyCode.W, KeyCode.UpArrow),
        B("Reculer", "S", KeyCode.S, KeyCode.DownArrow),
        B("Aller à gauche", "Q / A", KeyCode.Q, KeyCode.A, KeyCode.LeftArrow),
        B("Aller à droite", "D", KeyCode.D, KeyCode.RightArrow),
        B("Sauter, grimper", "Espace", KeyCode.Space),
        B("Esquiver", "Maj", KeyCode.LeftShift, KeyCode.RightShift),
        B("S'accroupir, glisser", "Ctrl / C", KeyCode.LeftControl, KeyCode.C),
        B("Attaquer", "Clic gauche", KeyCode.Mouse0),
        B("Bloquer, parer", "Clic droit", KeyCode.Mouse1),
        B("Craquer une fiole d'énergie", "R", KeyCode.R),
    };

    static bool loaded;

    static Bind B(string label, string name, params KeyCode[] keys)
    {
        return new Bind { label = label, defaultName = name, name = name, defaults = keys, keys = keys };
    }

    static Bind Of(GameAction a)
    {
        if (!loaded) Load();
        return binds[(int)a];
    }

    public static int Count => binds.Length;
    public static string Label(GameAction a) => Of(a).label;
    public static string Name(GameAction a) => Of(a).name;

    public static bool Held(GameAction a)
    {
        foreach (var k in Of(a).keys) if (Input.GetKey(k)) return true;
        return false;
    }

    public static bool Down(GameAction a)
    {
        foreach (var k in Of(a).keys) if (Input.GetKeyDown(k)) return true;
        return false;
    }

    /// <summary>Touches gardées par le jeu : pause et changement de boss.</summary>
    static bool Reserved(KeyCode k) => k == KeyCode.Escape || k == KeyCode.P || k == KeyCode.F9;

    /// <summary>Touche ou bouton de souris enfoncé pendant cette image, sinon KeyCode.None.</summary>
    public static KeyCode Pressed()
    {
        for (var k = KeyCode.Backspace; k <= KeyCode.Mouse6; k++)
            if (Input.GetKeyDown(k)) return k;
        return KeyCode.None;
    }

    /// <summary>Associe la touche à l'action. Renvoie null si c'est fait, sinon la raison du refus.</summary>
    public static string Rebind(GameAction a, KeyCode key, string typed)
    {
        if (Reserved(key)) return "Cette touche est réservée au jeu.";
        for (int i = 0; i < binds.Length; i++)
            if (i != (int)a && Array.IndexOf(Of((GameAction)i).keys, key) >= 0)
                return "Touche déjà utilisée : " + binds[i].label + ".";
        var b = Of(a);
        b.keys = new[] { key };
        b.name = DisplayName(key, typed);
        PlayerPrefs.SetInt("key_" + a, (int)key);
        PlayerPrefs.SetString("keyname_" + a, b.name);
        PlayerPrefs.Save();
        return null;
    }

    public static void ResetAll()
    {
        for (int i = 0; i < binds.Length; i++)
        {
            binds[i].keys = binds[i].defaults;
            binds[i].name = binds[i].defaultName;
            PlayerPrefs.DeleteKey("key_" + (GameAction)i);
            PlayerPrefs.DeleteKey("keyname_" + (GameAction)i);
        }
        PlayerPrefs.Save();
    }

    static void Load()
    {
        loaded = true;
        for (int i = 0; i < binds.Length; i++)
        {
            int k = PlayerPrefs.GetInt("key_" + (GameAction)i, 0);
            if (k == 0) continue;
            binds[i].keys = new[] { (KeyCode)k };
            binds[i].name = PlayerPrefs.GetString("keyname_" + (GameAction)i, ((KeyCode)k).ToString());
        }
    }

    static string DisplayName(KeyCode k, string typed)
    {
        switch (k)
        {
            case KeyCode.Mouse0: return "Clic gauche";
            case KeyCode.Mouse1: return "Clic droit";
            case KeyCode.Mouse2: return "Clic molette";
            case KeyCode.Space: return "Espace";
            case KeyCode.LeftShift: return "Maj gauche";
            case KeyCode.RightShift: return "Maj droite";
            case KeyCode.LeftControl: return "Ctrl gauche";
            case KeyCode.RightControl: return "Ctrl droit";
            case KeyCode.LeftAlt: return "Alt";
            case KeyCode.RightAlt:
            case KeyCode.AltGr: return "Alt Gr";
            case KeyCode.Tab: return "Tab";
            case KeyCode.Return: return "Entrée";
            case KeyCode.KeypadEnter: return "Entrée (pavé)";
            case KeyCode.Backspace: return "Retour arrière";
            case KeyCode.CapsLock: return "Verr. maj";
            case KeyCode.UpArrow: return "Flèche haut";
            case KeyCode.DownArrow: return "Flèche bas";
            case KeyCode.LeftArrow: return "Flèche gauche";
            case KeyCode.RightArrow: return "Flèche droite";
        }
        if (k > KeyCode.Mouse2 && k <= KeyCode.Mouse6) return "Souris " + (k - KeyCode.Mouse0 + 1);
        if (!string.IsNullOrEmpty(typed) && !char.IsControl(typed[0]) && !char.IsWhiteSpace(typed[0]))
            return typed.Substring(0, 1).ToUpperInvariant();
        return k.ToString();
    }
}
