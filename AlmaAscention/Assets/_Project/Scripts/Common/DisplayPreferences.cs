using UnityEngine;

public static class DisplayPreferences
{
    public const int ProjectDefaultFrameRate = -2;
    private const string Prefix = "Graphics.";
    private static int defaultVSync;
    private static int defaultTargetFrameRate;
    private static int frameRate = ProjectDefaultFrameRate;

    public struct Options
    {
        public int Width, Height, FrameRate;
        public FullScreenMode Mode;

        public bool SameDisplay(Options other) =>
            Width == other.Width && Height == other.Height && Mode == other.Mode;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        defaultVSync = QualitySettings.vSyncCount;
        defaultTargetFrameRate = Application.targetFrameRate;
        frameRate = ProjectDefaultFrameRate;
        if (!PlayerPrefs.HasKey(Prefix + "FrameRate")) return;

        Options saved = Current();
        saved.Mode = (FullScreenMode)PlayerPrefs.GetInt(Prefix + "Mode", (int)saved.Mode);
        saved.Width = PlayerPrefs.GetInt(Prefix + "Width", saved.Width);
        saved.Height = PlayerPrefs.GetInt(Prefix + "Height", saved.Height);
        saved.FrameRate = PlayerPrefs.GetInt(Prefix + "FrameRate");
        Apply(saved);
    }

    public static Options Current() => new()
    {
        Width = Screen.width,
        Height = Screen.height,
        Mode = Screen.fullScreenMode,
        FrameRate = frameRate
    };

    public static void Apply(Options options, bool forceDisplay = false)
    {
        if (options.Width > 0 && options.Height > 0 && (forceDisplay || !options.SameDisplay(Current())))
            Screen.SetResolution(options.Width, options.Height, options.Mode);
        frameRate = options.FrameRate;
        bool useProjectDefault = frameRate == ProjectDefaultFrameRate;
        QualitySettings.vSyncCount = useProjectDefault ? defaultVSync : 0;
        Application.targetFrameRate = useProjectDefault ? defaultTargetFrameRate : frameRate;
    }

    public static void Save(Options options)
    {
        PlayerPrefs.SetInt(Prefix + "Mode", (int)options.Mode);
        PlayerPrefs.SetInt(Prefix + "Width", options.Width);
        PlayerPrefs.SetInt(Prefix + "Height", options.Height);
        PlayerPrefs.SetInt(Prefix + "FrameRate", options.FrameRate);
        PlayerPrefs.Save();
    }
}
