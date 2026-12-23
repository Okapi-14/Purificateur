using System.Collections;
using System.IO;
using UnityEngine;

/// <summary>
/// Vérification de l'interface : « Purificateur.exe -menushots dossier » ouvre chaque écran, enregistre une
/// capture de chacun puis quitte.
/// </summary>
public class MenuShots : MonoBehaviour
{
    string dir;

    IEnumerator Start()
    {
        dir = Path.Combine(Application.persistentDataPath, "shots_menu");
        string[] args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-menushots") dir = args[i + 1];
        Directory.CreateDirectory(dir);
        PInput.botFill = () => { };
        var gm = GameManager.I;
        var menu = gm.hud.Menu;

        yield return Shot("M01_accueil");
        menu.Show(GameMenu.Page.Options); yield return Shot("M02_options");
        menu.Show(GameMenu.Page.Keys); yield return Shot("M03_touches");
        menu.Show(GameMenu.Page.Main);

        gm.StartGame();
        if (gm.boss) gm.boss.aiEnabled = false;
        gm.hud.ShowBoss();
        gm.hud.PhaseMessage(gm.boss ? gm.boss.bossName : "PHASE 1", "");
        yield return Shot("M04_jeu");
        gm.hud.Warn(() => gm.boss.transform.position, 0.75f, false); yield return Shot("M05_signal_blanc");
        yield return new WaitForSeconds(1f);
        gm.hud.Warn(() => gm.boss.transform.position, 0.75f, true); yield return Shot("M06_signal_rouge");
        HUD.Cinematic = true; yield return Shot("M07_cinematique", 1.5f);
        HUD.Cinematic = false;
        gm.SetState(GameState.Paused); yield return Shot("M08_pause");
        gm.SetState(GameState.Dead); yield return Shot("M09_mort", 2f);
        gm.SetState(GameState.Victory); yield return Shot("M10_victoire");
        Application.Quit();
    }

    IEnumerator Shot(string name, float wait = 0.7f)
    {
        yield return new WaitForSecondsRealtime(wait);
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
        yield return null;
    }
}
