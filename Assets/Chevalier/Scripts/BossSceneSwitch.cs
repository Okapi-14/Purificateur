using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>F9 : passe d'un boss à l'autre (scène du Chevalier &lt;-&gt; scène du Colosse), si les deux sont dans le build.</summary>
public class BossSceneSwitch : MonoBehaviour
{
    void Update()
    {
        if (!Input.GetKeyDown(KeyCode.F9) || SceneManager.sceneCountInBuildSettings < 2) return;
        int next = (SceneManager.GetActiveScene().buildIndex + 1) % SceneManager.sceneCountInBuildSettings;
        Time.timeScale = 1f;
        SceneManager.LoadScene(next);
    }
}
