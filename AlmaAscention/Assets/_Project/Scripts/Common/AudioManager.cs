using UnityEngine;

public sealed class AudioManager : MonoBehaviour
{
    private const string MasterKey = "Audio.Master";
    private const string MusicKey = "Audio.Music";
    private const string EffectsKey = "Audio.Effects";

    public static AudioManager Instance { get; private set; }
    public float MasterVolume { get; private set; }
    public float MusicVolume { get; private set; }
    public float EffectsVolume { get; private set; }

    private AudioSource music;
    private AudioSource effects;
    private AudioClip preview;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Create()
    {
        var host = new GameObject(nameof(AudioManager));
        DontDestroyOnLoad(host);
        Instance = host.AddComponent<AudioManager>();
    }

    private void Awake()
    {
        music = gameObject.AddComponent<AudioSource>();
        music.playOnAwake = false;
        music.loop = true;
        effects = gameObject.AddComponent<AudioSource>();
        effects.playOnAwake = false;
        MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MasterKey, 1f));
        MusicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MusicKey, 1f));
        EffectsVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(EffectsKey, 1f));
        ApplyVolumes();
    }

    public void SetMasterVolume(float volume)
    {
        MasterVolume = Mathf.Clamp01(volume);
        PlayerPrefs.SetFloat(MasterKey, MasterVolume);
        ApplyVolumes();
    }

    public void SetMusicVolume(float volume)
    {
        MusicVolume = Mathf.Clamp01(volume);
        PlayerPrefs.SetFloat(MusicKey, MusicVolume);
        ApplyVolumes();
    }

    public void SetEffectsVolume(float volume)
    {
        EffectsVolume = Mathf.Clamp01(volume);
        PlayerPrefs.SetFloat(EffectsKey, EffectsVolume);
        ApplyVolumes();
    }

    public void SavePreferences() => PlayerPrefs.Save();

    public void PlayMusic(AudioClip clip)
    {
        if (clip != null && music.clip == clip && music.isPlaying) return;
        music.Stop();
        music.clip = clip;
        if (clip != null) music.Play();
    }

    public void PlayEffect(AudioClip clip)
    {
        if (clip != null) effects.PlayOneShot(clip);
    }

    public void PreviewEffects()
    {
        if (preview == null)
        {
            const int rate = 22050;
            var samples = new float[rate / 4];
            for (int i = 0; i < samples.Length; i++)
            {
                float time = (float)i / rate;
                float envelope = Mathf.Min(1f, time * 120f) * Mathf.Pow(1f - (float)i / samples.Length, 2f);
                samples[i] = .25f * envelope * Mathf.Sin(2f * Mathf.PI * 660f * time);
            }
            preview = AudioClip.Create("Volume Preview", samples.Length, 1, rate, false);
            preview.SetData(samples, 0);
        }
        PlayEffect(preview);
    }

    private void ApplyVolumes()
    {
        music.volume = MasterVolume * MusicVolume;
        effects.volume = MasterVolume * EffectsVolume;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (preview != null) Destroy(preview);
    }
}
