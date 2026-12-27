using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Runs the cinematic in the build: loads the environment scene, shows the title screen,
// plays the Timeline with fades, handles pause (Esc), sound toggle (M) and the end screen.
public class CinematicController : MonoBehaviour
{
    enum State { Loading, Title, Playing, Paused, End }

    public PlayableDirector director;
    public string environmentScene = "Campfire";

    [Header("Screens")]
    public CanvasGroup titleScreen;
    public CanvasGroup pauseScreen;
    public CanvasGroup endScreen;
    public GameObject titleFirst;
    public GameObject pauseFirst;
    public GameObject endFirst;

    [Header("Overlays")]
    public Image fade;
    public CanvasGroup controlsHint;
    public Text toast;
    public List<Text> soundLabels = new List<Text>();

    [Header("Menu blur")]
    public Volume menuBlur;
    public float focusPullTime = 1.5f;

    [Header("Menu sounds")]
    [Tooltip("Loops played behind the title screen.")]
    public AudioClip[] titleLoops;
    public float[] titleVolumes;
    [Tooltip("Loops played behind the end screen.")]
    public AudioClip[] endLoops;
    public float[] endVolumes;
    public float menuSoundFade = 1.5f;

    [Header("Timing")]
    public float fadeInTime = 2f;
    public float fadeOutTime = 3f;
    public float screenFadeTime = 0.6f;
    [Tooltip("Seconds the screen stays black after the film before the end screen appears.")]
    public float endBlackHold = 2f;

    const string MutedKey = "LastLight.Muted";

    // Survives the scene reload: true = skip the title screen and start the film right away
    static bool playAfterReload;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        playAfterReload = false;
    }

    State state = State.Loading;
    float toastTimer;
    float stateTime;

    // Start poses of the animated characters. Their animation tracks start from the
    // character's current position, so it is reset before every playback.
    readonly List<Transform> animatedRoots = new List<Transform>();
    readonly List<Vector3> startPositions = new List<Vector3>();
    readonly List<Quaternion> startRotations = new List<Quaternion>();
    readonly List<CinemachineVirtualCameraBase> cameras = new List<CinemachineVirtualCameraBase>();
    AudioSource[] titleSources;
    AudioSource[] endSources;

    IEnumerator Start()
    {
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        if (director == null || director.playableAsset == null)
        {
            Debug.LogError("CinematicController: no PlayableDirector with a Timeline assigned.");
            yield break;
        }
        director.stopped += OnCinematicFinished;
        director.Stop();
        StoreStartPoses();
        titleSources = CreateLoopSources(titleLoops);
        endSources = CreateLoopSources(endLoops);
        SetAlpha(fade, 1f);
        HideAll();
        if (menuBlur != null)
            menuBlur.weight = 1f; // stays 0 in the editor so the scene can be judged sharp
        ApplySound(PlayerPrefs.GetInt(MutedKey, 0) == 1, false);

        Scene environment = SceneManager.GetSceneByName(environmentScene);
        if (!environment.isLoaded)
        {
            yield return SceneManager.LoadSceneAsync(environmentScene, LoadSceneMode.Additive);
            environment = SceneManager.GetSceneByName(environmentScene);
        }
        if (!environment.isLoaded)
        {
            Debug.LogError("CinematicController: environment scene '" + environmentScene + "' could not be loaded. Is it in the build profile?");
            yield break;
        }
        // Lighting, fog and skybox come from the active scene
        SceneManager.SetActiveScene(environment);

        if (playAfterReload)
        {
            // Give the first camera two frames to settle behind the black screen
            ShowFirstFrame();
            yield return null;
            yield return null;
            playAfterReload = false;
            Begin();
        }
        else
        {
            ShowTitle();
        }
    }

    void Update()
    {
        stateTime += Time.unscaledDeltaTime;
        Keyboard keyboard = Keyboard.current;

        if (keyboard != null && keyboard.mKey.wasPressedThisFrame)
            ToggleSound();
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
        {
            if (state == State.Playing) Pause();
            else if (state == State.Paused) Resume();
        }

        switch (state)
        {
            case State.Title:
                SetAlpha(fade, 1f - Mathf.Clamp01(stateTime / 1.5f));
                FadeScreen(titleScreen, true);
                if (controlsHint != null)
                    controlsHint.alpha = Mathf.MoveTowards(controlsHint.alpha, 1f, Time.unscaledDeltaTime / screenFadeTime);
                break;
            case State.Playing:
                float time = (float)director.time;
                float fadeIn = 1f - Mathf.Clamp01(time / fadeInTime);
                float fadeOut = Mathf.Clamp01((time - ((float)director.duration - fadeOutTime)) / fadeOutTime);
                SetAlpha(fade, Mathf.Max(fadeIn, fadeOut));
                FadeScreen(titleScreen, false);
                FadeScreen(endScreen, false);
                if (controlsHint != null)
                    controlsHint.alpha = Mathf.Min(controlsHint.alpha, Mathf.Clamp01(1f - (stateTime - 4f) / 1f));
                break;
            case State.Paused:
                FadeScreen(pauseScreen, true);
                break;
            case State.End:
                FadeScreen(endScreen, stateTime >= endBlackHold);
                break;
        }
        if (state != State.Paused)
            FadeScreen(pauseScreen, false);

        FadeLoops(titleSources, titleVolumes, state == State.Title || (state == State.Loading && !playAfterReload));
        FadeLoops(endSources, endVolumes, state == State.End);
        if (state != State.Playing && state != State.Title && controlsHint != null)
            controlsHint.alpha = 0f;

        // Background stays out of focus on the menus and pulls into focus when the cinematic starts
        if (menuBlur != null)
        {
            float target = state == State.Playing ? 0f : 1f;
            menuBlur.weight = Mathf.MoveTowards(menuBlur.weight, target, Time.unscaledDeltaTime / focusPullTime);
        }

        if (toast != null)
        {
            toastTimer -= Time.unscaledDeltaTime;
            Color c = toast.color;
            c.a = Mathf.Clamp01(toastTimer);
            toast.color = c;
        }
    }

    // ---------- Menu actions (wired to buttons) ----------

    public void Begin()
    {
        if (state == State.End)
        {
            Reload(true); // "Watch Again"
            return;
        }
        Time.timeScale = 1f;
        AudioListener.pause = false;
        director.Stop();
        RestoreStartPoses();
        director.time = 0;
        director.Play();
        EnterState(State.Playing, null);
    }

    public void Resume()
    {
        Time.timeScale = 1f;
        AudioListener.pause = false;
        director.Resume();
        EnterState(State.Playing, null);
    }

    public void Restart()
    {
        Reload(true);
    }

    public void ReturnToTitle()
    {
        Reload(false);
    }

    public void ToggleSound()
    {
        ApplySound(AudioListener.volume > 0f, true);
    }

    public void Quit()
    {
        Application.Quit();
    }

    // ---------- Internals ----------

    // Reloads the scenes, so cameras, characters and particles start every playback in the same state.
    void Reload(bool playImmediately)
    {
        if (state == State.Loading)
            return;
        state = State.Loading;
        playAfterReload = playImmediately;
        Time.timeScale = 1f;
        director.Stop();
        AudioListener.pause = false;
        SetAlpha(fade, 1f);
        StartCoroutine(FadeOutAndReload());
    }

    IEnumerator FadeOutAndReload()
    {
        // Let the menu and the end music fade out before the scene is replaced
        for (float t = 0f; t < menuSoundFade; t += Time.unscaledDeltaTime)
        {
            FadeScreen(endScreen, false);
            yield return null;
        }
        SceneManager.LoadScene(gameObject.scene.name);
    }

    AudioSource[] CreateLoopSources(AudioClip[] clips)
    {
        if (clips == null)
            return new AudioSource[0];
        AudioSource[] sources = new AudioSource[clips.Length];
        for (int i = 0; i < clips.Length; i++)
        {
            if (clips[i] == null)
                continue;
            sources[i] = gameObject.AddComponent<AudioSource>();
            sources[i].clip = clips[i];
            sources[i].loop = true;
            sources[i].playOnAwake = false;
            sources[i].ignoreListenerPause = true;
            sources[i].volume = 0f;
        }
        return sources;
    }

    // Fades the menu loops in or out; they keep running while the menu is visible.
    void FadeLoops(AudioSource[] sources, float[] volumes, bool audible)
    {
        if (sources == null)
            return;
        for (int i = 0; i < sources.Length; i++)
        {
            AudioSource source = sources[i];
            if (source == null)
                continue;
            float target = audible ? (volumes != null && i < volumes.Length ? volumes[i] : 0.3f) : 0f;
            source.volume = Mathf.MoveTowards(source.volume, target, Time.unscaledDeltaTime / menuSoundFade);
            if (audible && !source.isPlaying)
                source.Play();
            else if (!audible && source.isPlaying && source.volume <= 0f)
                source.Stop();
        }
    }

    void StoreStartPoses()
    {
        foreach (PlayableBinding binding in director.playableAsset.outputs)
        {
            Animator animator = director.GetGenericBinding(binding.sourceObject) as Animator;
            if (animator == null || animatedRoots.Contains(animator.transform))
                continue;
            animatedRoots.Add(animator.transform);
            startPositions.Add(animator.transform.position);
            startRotations.Add(animator.transform.rotation);
        }

        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            cameras.AddRange(root.GetComponentsInChildren<CinemachineVirtualCameraBase>(true));
    }

    void RestoreStartPoses()
    {
        for (int i = 0; i < animatedRoots.Count; i++)
            animatedRoots[i].SetPositionAndRotation(startPositions[i], startRotations[i]);

        // The cameras still remember where Erika was at the end; forget it so they cut instead of
        // swinging (damping) to her start position.
        foreach (CinemachineVirtualCameraBase cam in cameras)
        {
            if (cam != null)
                cam.PreviousStateIsValid = false;
        }
    }

    void ShowFirstFrame()
    {
        RestoreStartPoses();
        director.time = 0;
        director.Evaluate();
    }

    void ShowTitle()
    {
        ShowFirstFrame();
        EnterState(State.Title, titleFirst);
    }

    void Pause()
    {
        director.Pause();
        Time.timeScale = 0f;
        AudioListener.pause = true;
        EnterState(State.Paused, pauseFirst);
    }

    void OnCinematicFinished(PlayableDirector finished)
    {
        if (state != State.Playing)
            return;
        SetAlpha(fade, 1f);
        EnterState(State.End, endFirst);
    }

    void EnterState(State next, GameObject firstSelected)
    {
        state = next;
        stateTime = 0f;
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(firstSelected);
    }

    void ApplySound(bool muted, bool showToast)
    {
        AudioListener.volume = muted ? 0f : 1f;
        PlayerPrefs.SetInt(MutedKey, muted ? 1 : 0);
        foreach (Text label in soundLabels)
            if (label != null) label.text = muted ? "SOUND: OFF" : "SOUND: ON";
        if (showToast && toast != null)
        {
            toast.text = muted ? "SOUND OFF" : "SOUND ON";
            toastTimer = 1.8f;
        }
    }

    void HideAll()
    {
        foreach (CanvasGroup group in new[] { titleScreen, pauseScreen, endScreen })
            if (group != null) { group.alpha = 0f; group.interactable = false; group.blocksRaycasts = false; }
    }

    void FadeScreen(CanvasGroup group, bool visible)
    {
        if (group == null)
            return;
        float step = Time.unscaledDeltaTime / screenFadeTime;
        group.alpha = Mathf.MoveTowards(group.alpha, visible ? 1f : 0f, step);
        group.interactable = visible;
        group.blocksRaycasts = visible;
    }

    static void SetAlpha(Graphic graphic, float alpha)
    {
        if (graphic == null)
            return;
        Color color = graphic.color;
        color.a = alpha;
        graphic.color = color;
    }

    void OnDestroy()
    {
        if (director != null)
            director.stopped -= OnCinematicFinished;
        Time.timeScale = 1f;
        AudioListener.pause = false;
    }
}
