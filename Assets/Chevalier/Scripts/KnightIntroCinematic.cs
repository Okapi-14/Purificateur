using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Cinématique de réveil de Sire Aubran, jouée quand le joueur entre dans son périmètre.
/// Elle remplace les textes d'aide : on le voit se relever, son cœur quitte la cage et monte se loger
/// dans l'épaule droite, les deux autres cibles (épaule gauche, tête) s'allument un instant, puis il rugit.
/// La caméra du joueur est empruntée (post-process conservé) et rendue à la fin. Saut = passer.
/// </summary>
public class KnightIntroCinematic : MonoBehaviour
{
    /// <summary>Le bot de captures la désactive.</summary>
    public static bool Skip;
    public const float Length = 9.8f;           // durée de l'intro du chevalier en mode cinématique
    const float ReturnTime = 0.6f;

    public bool Running { get; private set; }

    KnightBoss boss;
    Camera cam;
    Transform camParent;
    Vector3 camLocalPos;
    Quaternion camLocalRot;
    float fov0;
    CameraFX camFX;
    readonly List<Camera> hidden = new List<Camera>();
    bool skipped;

    public void Play(KnightBoss b)
    {
        if (Running) return;
        boss = b;
        StartCoroutine(Run());
    }

    IEnumerator Run()
    {
        var gm = GameManager.I;
        var motor = gm.player;
        camFX = motor.camFX;
        cam = camFX ? camFX.cam : Camera.main;
        if (!cam) yield break;
        Running = true;
        skipped = false;

        motor.BeginLock();
        SetCinematicHUD(true);

        // emprunter la caméra : on la sort du joueur, on coupe les secousses et la caméra d'arme
        camParent = cam.transform.parent;
        camLocalPos = cam.transform.localPosition;
        camLocalRot = cam.transform.localRotation;
        fov0 = cam.fieldOfView;
        if (camFX) camFX.enabled = false;
        hidden.Clear();
        foreach (var c in Camera.allCameras)
            if (c != cam && c.enabled && c.transform.IsChildOf(motor.transform)) { c.enabled = false; hidden.Add(c); }
        cam.transform.SetParent(null, true);

        Vector3 startPos = cam.transform.position;
        Quaternion startRot = cam.transform.rotation;
        Vector3 lookSm = boss.transform.position + Vector3.up * 1.3f * boss.K;
        float t = 0f;
        bool echoL = false, echoH = false, echoR = false;

        while (t < Length && !skipped)
        {
            float dt = Time.deltaTime;           // 0 en pause : la cinématique s'arrête avec le jeu
            t += dt;
            if (t > 1.2f && PInput.jumpDown) { skipped = true; boss.SkipIntro(); break; }

            Vector3 pos, look; float fov;
            if (t < 3.2f)
            {
                // 1. depuis les yeux du joueur, lente avancée vers le géant agenouillé qui se relève
                float k = Mathf.SmoothStep(0f, 1f, t / 3.2f);
                Vector3 chest = B(0f, 1.25f, 0f);
                pos = Vector3.Lerp(startPos, Vector3.Lerp(startPos, chest, 0.3f), k);
                look = Vector3.Lerp(startPos + startRot * Vector3.forward * 10f, chest, Mathf.SmoothStep(0f, 1f, t / 1.2f));
                fov = Mathf.Lerp(fov0, 50f, k);
            }
            else if (t < 6.2f)
            {
                // 2. gros plan : le cœur sort de sa cage et monte dans l'épaule droite (la caméra le suit)
                float k = Mathf.SmoothStep(0f, 1f, (t - 3.2f) / 3f);
                pos = Vector3.Lerp(B(0.55f, 1.75f, 1.25f), B(1.0f, 2.05f, 1.05f), k);
                look = boss.core ? boss.core.transform.position : B(0.46f, 2.0f, 0f);
                fov = 38f;
                if (!echoR && t > 5.6f) { echoR = true; Echo(boss.socketShoulderR, 1.2f); }
            }
            else if (t < 7.4f)
            {
                // 3. recul : les deux autres cibles s'allument l'une après l'autre (épaule gauche, puis tête)
                float k = Mathf.SmoothStep(0f, 1f, (t - 6.2f) / 1.2f);
                pos = Vector3.Lerp(B(0.6f, 2.0f, 2.2f), B(0f, 1.8f, 3.1f), k);
                look = B(0f, 2.05f, 0f);
                fov = 48f;
                if (!echoL && t > 6.35f) { echoL = true; Echo(boss.socketShoulderL, 1.4f); }
                if (!echoH && t > 6.8f) { echoH = true; Echo(boss.socketHead, 1.4f); }
            }
            else
            {
                // 4. contre-plongée face à lui : le cri, puis retour au joueur
                float k = Mathf.SmoothStep(0f, 1f, (t - 7.4f) / 2.0f);
                pos = Vector3.Lerp(B(0.45f, 0.45f, 2.6f), B(0.3f, 0.35f, 2.3f), k);
                look = boss.head ? boss.head.position : B(0f, 2.3f, 0f);
                fov = Mathf.Lerp(55f, 60f, k);
                if (t > 7.6f && t < 8.6f && camFX) Shaky(0.25f * (1f - (t - 7.6f)));
            }

            if (t > Length - ReturnTime)
            {
                // fondu de cadrage vers la vue du joueur, qui regarde maintenant le chevalier
                float k = Mathf.SmoothStep(0f, 1f, (t - (Length - ReturnTime)) / ReturnTime);
                FacePlayerToBoss(motor);
                Vector3 pPos = camParent ? camParent.TransformPoint(camLocalPos) : startPos;
                Quaternion pRot = camParent ? camParent.rotation * camLocalRot : startRot;
                pos = Vector3.Lerp(pos, pPos, k);
                look = Vector3.Lerp(look, pPos + pRot * Vector3.forward * 20f, k);
                fov = Mathf.Lerp(fov, fov0, k);
            }

            lookSm = Vector3.Lerp(lookSm, look, 1f - Mathf.Exp(-8f * dt));
            cam.transform.position = pos;
            Vector3 d = lookSm - pos;
            if (d.sqrMagnitude > 1e-4f) cam.transform.rotation = Quaternion.LookRotation(d, Vector3.up);
            cam.fieldOfView = fov;
            yield return null;
        }

        FacePlayerToBoss(motor);
        cam.transform.SetParent(camParent, false);
        cam.transform.localPosition = camLocalPos;
        cam.transform.localRotation = camLocalRot;
        cam.fieldOfView = fov0;
        if (camFX) camFX.enabled = true;
        foreach (var c in hidden) if (c) c.enabled = true;
        hidden.Clear();
        SetCinematicHUD(false);
        motor.EndLock(Vector3.zero);
        Running = false;
    }

    Vector3 B(float x, float y, float z) => boss.transform.TransformPoint(new Vector3(x, y, z));

    void Shaky(float amount)
    {
        float s = Mathf.Max(0f, amount);
        cam.transform.position += new Vector3(Mathf.PerlinNoise(Time.time * 25f, 0.2f) - 0.5f, Mathf.PerlinNoise(0.6f, Time.time * 25f) - 0.5f, 0f) * s;
    }

    void FacePlayerToBoss(PlayerMotor motor)
    {
        Vector3 to = boss.transform.position + Vector3.up * 1.6f * boss.K - motor.cameraHolder.position;
        motor.yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
        motor.pitch = Mathf.Clamp(-Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg, -60f, 10f);
        motor.transform.rotation = Quaternion.Euler(0f, motor.yaw, 0f);
        motor.cameraHolder.localRotation = Quaternion.Euler(motor.pitch, 0f, 0f);
    }

    /// <summary>Un écho du cœur s'allume sur une cible future, puis s'éteint.</summary>
    void Echo(Transform socket, float life)
    {
        if (!socket || !boss.core || !boss.core.visual) return;
        var go = Instantiate(boss.core.visual.gameObject);
        go.name = "EchoCible";
        go.transform.position = socket.position;
        go.transform.localScale = boss.core.visual.lossyScale;
        go.transform.SetParent(socket, true);
        foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
        StartCoroutine(Fade(go.transform, life));
        var gm = GameManager.I;
        gm.fx.Flash(socket.position, new Color(0.4f, 0.7f, 1f), 5f, 2.5f * boss.K, 0.5f);
        SoundBank.PlayAt("hum", socket.position, 0.9f, 1.3f, 0.4f);
        if (boss.pulse) boss.pulse.Surge(0.8f);
    }

    IEnumerator Fade(Transform tr, float life)
    {
        Vector3 s0 = tr.localScale;
        float t = 0f;
        while (t < life && tr)
        {
            t += Time.deltaTime;
            float k = t / life;
            float pop = k < 0.15f ? k / 0.15f : 1f - Mathf.SmoothStep(0f, 1f, (k - 0.55f) / 0.45f);
            tr.localScale = s0 * Mathf.Max(0.01f, pop * (1f + 0.15f * Mathf.Sin(t * 12f)));
            yield return null;
        }
        if (tr) Destroy(tr.gameObject);
    }

    // L'interface expose HUD.Cinematic (bandes noires, ATH masqué) ; on la pilote sans en dépendre à la compilation.
    static void SetCinematicHUD(bool on)
    {
        var f = typeof(HUD).GetField("Cinematic", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
        if (f != null && f.FieldType == typeof(bool)) f.SetValue(null, on);
        else
        {
            var p = typeof(HUD).GetProperty("Cinematic", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            if (p != null && p.PropertyType == typeof(bool) && p.CanWrite) p.SetValue(null, on);
        }
    }
}
