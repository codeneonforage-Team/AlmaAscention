using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class AudioSettingsPage : MonoBehaviour
{
    [SerializeField] private Slider master;
    [SerializeField] private Slider music;
    [SerializeField] private Slider effects;
    [SerializeField] private TMP_Text masterValue;
    [SerializeField] private TMP_Text musicValue;
    [SerializeField] private TMP_Text effectsValue;
    [SerializeField] private Button preview;

    private AudioManager audioManager;

    private void Awake()
    {
        audioManager = AudioManager.Instance;
        master.onValueChanged.AddListener(value =>
        {
            audioManager.SetMasterVolume(value);
            ShowValue(masterValue, value);
        });
        music.onValueChanged.AddListener(value =>
        {
            audioManager.SetMusicVolume(value);
            ShowValue(musicValue, value);
        });
        effects.onValueChanged.AddListener(value =>
        {
            audioManager.SetEffectsVolume(value);
            ShowValue(effectsValue, value);
        });
        preview.onClick.AddListener(audioManager.PreviewEffects);
    }

    private void OnEnable()
    {
        LoadSlider(master, masterValue, audioManager.MasterVolume);
        LoadSlider(music, musicValue, audioManager.MusicVolume);
        LoadSlider(effects, effectsValue, audioManager.EffectsVolume);
    }

    private void OnDisable()
    {
        if (audioManager != null) audioManager.SavePreferences();
    }

    private static void LoadSlider(Slider slider, TMP_Text label, float volume)
    {
        slider.SetValueWithoutNotify(volume);
        ShowValue(label, volume);
    }

    private static void ShowValue(TMP_Text label, float value) =>
        label.text = $"{Mathf.RoundToInt(value * 100f)}%";
}
