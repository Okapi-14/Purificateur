using UnityEditor;
using UnityEngine;

/// <summary>Imports the WAV overrides of Resources/SFX uncompressed in memory, in stereo (keeps the reverb tails).</summary>
public class SfxImport : AssetPostprocessor
{
    void OnPreprocessAudio()
    {
        if (!assetPath.Replace('\\', '/').Contains("/Resources/SFX/")) return;
        var ai = (AudioImporter)assetImporter;
        ai.forceToMono = false;
        ai.loadInBackground = false;
        var s = ai.defaultSampleSettings;
        s.loadType = AudioClipLoadType.DecompressOnLoad;
        s.compressionFormat = AudioCompressionFormat.PCM;
        s.preloadAudioData = true;
        ai.defaultSampleSettings = s;
    }
}
