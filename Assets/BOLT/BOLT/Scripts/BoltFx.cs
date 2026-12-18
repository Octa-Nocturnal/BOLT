using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.Video;

// Outils de feedback de BOLT : courbes d'animation, sons, VFX en vidéo, retour visuel des boutons.

public static class Ease
{
    public static float OutCubic(float t) { t = Mathf.Clamp01(t); return 1 - (1 - t) * (1 - t) * (1 - t); }
    public static float InCubic(float t) { t = Mathf.Clamp01(t); return t * t * t; }
    public static float InOutCubic(float t) { t = Mathf.Clamp01(t); return t < 0.5f ? 4 * t * t * t : 1 - Mathf.Pow(-2 * t + 2, 3) / 2; }

    // Dépasse un peu la valeur d'arrivée puis revient (effet "ressort")
    public static float OutBack(float t)
    {
        t = Mathf.Clamp01(t);
        const float c1 = 1.70158f, c3 = c1 + 1;
        return 1 + c3 * Mathf.Pow(t - 1, 3) + c1 * Mathf.Pow(t - 1, 2);
    }
}

// ---------- Sons ----------
// Les fichiers sont dans Assets/Resources/BOLT/sons/ (take_card, place_card, trash_card, attack, attack_shield).
public class BoltSfx
{
    readonly AudioSource[] voices;
    readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
    int next;

    public BoltSfx(GameObject host, int count = 8)
    {
        voices = new AudioSource[count];
        for (int i = 0; i < count; i++)
        {
            var s = host.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0;
            voices[i] = s;
        }
    }

    // pitchJitter : légère variation de hauteur pour qu'un son répété ne soit jamais identique
    public void Play(string name, float volume = 1f, float pitchJitter = 0.05f)
    {
        AudioClip clip = Clip(name);
        if (clip == null) return;
        AudioSource s = null;
        foreach (var v in voices)
            if (!v.isPlaying) { s = v; break; }
        if (s == null) { s = voices[next]; next = (next + 1) % voices.Length; }
        s.Stop();
        s.clip = clip;
        s.volume = volume;
        s.pitch = 1 + Random.Range(-pitchJitter, pitchJitter);
        s.Play();
    }

    AudioClip Clip(string name)
    {
        if (!clips.TryGetValue(name, out AudioClip clip))
        {
            clip = Resources.Load<AudioClip>("BOLT/sons/" + name);
            if (clip == null) Debug.LogWarning("BOLT : son introuvable : Resources/BOLT/sons/" + name);
            clips[name] = clip;
        }
        return clip;
    }
}

// ---------- VFX en vidéo ----------
// Les vidéos sont dans Assets/Resources/BOLT/vfx/. Fond noir = transparent : elles sont affichées en mode
// "Écran" (comme le mode de fusion Écran de Photoshop / After Effects) grâce au shader BoltEcran.
public class VfxHandle
{
    public RectTransform rect;
    public RawImage image;
    public VideoPlayer player;

    public bool Alive => rect != null;

    public void Play()
    {
        if (!Alive) return;
        image.enabled = true;
        player.Play();
    }

    public void Show(bool visible)
    {
        if (!Alive || image.enabled == visible) return;
        image.enabled = visible;
        if (visible) player.Play(); else player.Pause();
    }

    public void Stop()
    {
        if (Alive) Object.Destroy(rect.gameObject);
    }
}

public class BoltVfx
{
    readonly Material material;
    readonly Dictionary<string, VideoClip> clips = new Dictionary<string, VideoClip>();

    public BoltVfx()
    {
        Shader shader = Resources.Load<Shader>("BOLT/BoltEcran");
        if (shader == null) shader = Shader.Find("BOLT/Ecran");
        if (shader != null) material = new Material(shader);
        else Debug.LogWarning("BOLT : shader BoltEcran introuvable (Resources/BOLT/BoltEcran.shader) : les VFX auront un fond noir");
    }

    // Crée un effet à la position pos (pixels du plateau, origine en haut à gauche de parent).
    // autoPlay = false : la vidéo se prépare sans s'afficher, on appelle Play() pile au bon moment.
    public VfxHandle Spawn(string name, RectTransform parent, Vector2 pos, float size, bool loop = false,
                           bool autoPlay = true, Color? tint = null)
    {
        VideoClip clip = Clip(name);
        if (clip == null || parent == null) return null;

        var go = new GameObject(name, typeof(RectTransform), typeof(RawImage), typeof(VideoPlayer));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(pos.x, -pos.y);
        rect.sizeDelta = new Vector2(size, size);

        var texture = new RenderTexture(Mathf.Max(16, (int)clip.width), Mathf.Max(16, (int)clip.height), 0);
        texture.Create();
        var previous = RenderTexture.active;
        RenderTexture.active = texture;
        GL.Clear(true, true, Color.black);
        RenderTexture.active = previous;
        go.AddComponent<ReleaseTexture>().texture = texture;

        var image = go.GetComponent<RawImage>();
        image.texture = texture;
        if (material != null) image.material = material;
        image.raycastTarget = false;
        image.color = tint ?? Color.white;
        image.enabled = false;

        var player = go.GetComponent<VideoPlayer>();
        player.playOnAwake = false;
        player.source = VideoSource.VideoClip;
        player.clip = clip;
        player.renderMode = VideoRenderMode.RenderTexture;
        player.targetTexture = texture;
        player.audioOutputMode = VideoAudioOutputMode.None;
        player.isLooping = loop;
        player.skipOnDrop = true;
        player.waitForFirstFrame = true;
        player.errorReceived += (p, message) => { if (p) Object.Destroy(p.gameObject); };
        if (!loop)
        {
            player.loopPointReached += p => { if (p) Object.Destroy(p.gameObject); };
            Object.Destroy(go, (float)clip.length + 4f); // sécurité si la vidéo ne démarre jamais
        }
        player.Prepare();

        var handle = new VfxHandle { rect = rect, image = image, player = player };
        if (autoPlay) handle.Play();
        return handle;
    }

    VideoClip Clip(string name)
    {
        if (!clips.TryGetValue(name, out VideoClip clip))
        {
            clip = Resources.Load<VideoClip>("BOLT/vfx/" + name);
            if (clip == null) Debug.LogWarning("BOLT : VFX introuvable : Resources/BOLT/vfx/" + name);
            clips[name] = clip;
        }
        return clip;
    }
}

// Libère la texture de rendu d'un VFX quand il disparaît
public class ReleaseTexture : MonoBehaviour
{
    public RenderTexture texture;

    void OnDestroy()
    {
        if (texture == null) return;
        texture.Release();
        Destroy(texture);
    }
}

// ---------- Boutons ----------
// Bouton visible : il s'enfonce quand on appuie puis rebondit.
// Zone invisible posée sur une maquette : un flash blanc montre qu'on l'a bien touchée.
public class Pressable : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
{
    public bool invisible;
    bool down;

    public void OnPointerDown(PointerEventData e)
    {
        down = true;
        StopAllCoroutines();
        if (invisible) StartCoroutine(Flash());
        else transform.localScale = Vector3.one * 0.92f;
    }

    public void OnPointerUp(PointerEventData e)
    {
        if (!down) return;
        down = false;
        if (!invisible) StartCoroutine(Bounce());
    }

    public void OnPointerExit(PointerEventData e)
    {
        if (!down || invisible) return;
        down = false;
        StartCoroutine(Bounce());
    }

    IEnumerator Bounce()
    {
        const float duration = 0.22f;
        for (float t = 0; t < duration; t += Time.unscaledDeltaTime)
        {
            transform.localScale = Vector3.one * Mathf.LerpUnclamped(0.92f, 1f, Ease.OutBack(t / duration));
            yield return null;
        }
        transform.localScale = Vector3.one;
    }

    IEnumerator Flash()
    {
        var go = new GameObject("Flash", typeof(RectTransform), typeof(Image));
        var rect = (RectTransform)go.transform;
        rect.SetParent(transform, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        var image = go.GetComponent<Image>();
        image.raycastTarget = false;
        const float duration = 0.3f;
        for (float t = 0; t < duration; t += Time.unscaledDeltaTime)
        {
            image.color = new Color(1, 1, 1, 0.3f * (1 - t / duration));
            yield return null;
        }
        Destroy(go);
    }
}
