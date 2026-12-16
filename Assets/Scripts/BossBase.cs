using UnityEngine;

/// <summary>
/// What the player, the HUD and the game flow need to know about a boss.
/// Le Colosse (Boss) and the Chevalier au cœur d'engrenages (KnightBoss) both derive from it.
/// </summary>
public abstract class BossBase : MonoBehaviour
{
    [Header("Boss")]
    public string bossName = "BOSS";
    public float maxPosture = 100f;
    public bool aiEnabled = true;
    public float posture;
    public int phase = 1;
    public WeakPoint core;

    public float PostureRatio => posture / maxPosture;
    public abstract bool Staggered { get; }
    /// <summary>The weak point can be struck right now.</summary>
    public abstract bool CoreOpen { get; }

    public abstract void OnParried(float amount);
    public abstract void OnBlocked();
    public abstract void OnSwordHit(float amount);
    public abstract void OnExecutionStart();
    public abstract void OnCoreDestroyed();

    // ---- debug helpers (automatic screenshot bots)
    public abstract void ForceStagger();
    public abstract void ForcePhase(int p);

    // ---- presentation (HUD texts and colours)
    public virtual Color CoreColor => new Color(1f, 0.55f, 0.15f);
    public virtual string CoreActionText => "[Clic]  FRAPPEZ LE CŒUR";
    public virtual string TitleLine => "Prototype  —  Le Colosse";
    public virtual string DeathLine => "Le Colosse veille toujours.";
    public virtual string VictoryTitle => "COLOSSE PURIFIÉ";

    /// <summary>True when the next blow on the weak point is the bare-hand finisher (the heart is torn out).</summary>
    public virtual bool HandFinisherNow => false;
}
