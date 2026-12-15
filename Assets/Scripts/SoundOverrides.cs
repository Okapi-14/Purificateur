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
        return variants.TryGetValue(name, out var l) && l.Count > 0 ? l[Random.Range(0, l.Count)] : null;
    }
}
