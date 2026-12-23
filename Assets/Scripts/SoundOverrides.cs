using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>
/// Remplace les sons synthétisés de SoundBank par des fichiers audio : tout clip placé dans
/// Resources/SFX nommé « nom.wav » ou « nom_1.wav, nom_2.wav… » remplace le son « nom »
/// (une variante est tirée au hasard à chaque lecture).
/// </summary>
public static class SoundOverrides
{
    static Dictionary<string, List<AudioClip>> variants;
    static readonly Dictionary<string, int> last = new Dictionary<string, int>();

    static void Load()
    {
        variants = new Dictionary<string, List<AudioClip>>();
        foreach (var c in Resources.LoadAll<AudioClip>("SFX"))
        {
            var key = Regex.Replace(c.name, "_\\d+$", "");
            if (!variants.TryGetValue(key, out var l)) variants[key] = l = new List<AudioClip>();
            l.Add(c);
        }
    }

    /// <summary>Renvoie une variante du son remplacé, ou null si aucun fichier ne le remplace.</summary>
    public static AudioClip Pick(string name)
    {
        if (variants == null) Load();
        if (!variants.TryGetValue(name, out var l) || l.Count == 0) return null;
        // jamais deux fois la même variante de suite : sinon l'oreille repère la répétition (pas, coups d'épée)
        int k = l.Count > 1 ? Random.Range(0, l.Count - 1) : 0;
        if (l.Count > 1 && last.TryGetValue(name, out int prev) && k >= prev) k++;
        last[name] = k;
        return l[k];
    }
}
