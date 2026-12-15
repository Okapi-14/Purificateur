using UnityEngine;

/// <summary>Garde un effet (pluie, poussière) centré au-dessus de la caméra, sans suivre sa rotation.</summary>
public class Paris1890SuiviCamera : MonoBehaviour
{
    [Tooltip("Caméra suivie (Camera.main si vide)")] public Transform cible;
    [Tooltip("Décalage par rapport à la caméra")] public Vector3 decalage = new Vector3(0f, 12f, 0f);

    void LateUpdate()
    {
        if (cible == null && Camera.main != null) cible = Camera.main.transform;
        if (cible == null) return;
        transform.position = cible.position + decalage;
        transform.rotation = Quaternion.identity;
    }
}
