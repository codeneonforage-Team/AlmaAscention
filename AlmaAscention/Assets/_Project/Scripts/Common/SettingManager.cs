using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.EventSystems;

[DefaultExecutionOrder(-100)]
public sealed class SettingManager : MonoBehaviour
{
    private const string TitleSceneName = "TitleScene";
    private const string BattleSceneName = "BattleScene";
    private const string TerminalSceneName = "TerminalScene";
    private static SettingManager instance;
    private SettingsWindow window;
    private GameObject temporaryEventSystem;
    private GameObject previousSelection;
    private float previousTimeScale;
    private InputAction menuAction;
    public static bool IsOpen => instance != null && instance.window != null && instance.window.gameObject.activeSelf;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Create()
    {
        var host = new GameObject(nameof(SettingManager));
        DontDestroyOnLoad(host);
        instance = host.AddComponent<SettingManager>();
    }

    public static void Open() => instance?.OpenWindow();

    private void OnEnable()
    {
        SceneManager.activeSceneChanged += HandleSceneChanged;
        KeyBindingPreferences.Changed += ApplyKeyBindings;
    }

    private void Start()
    {
        menuAction = InputSystem.actions?.FindAction(KeyBindingPreferences.MenuAction)?.Clone();
        ApplyKeyBindings();
        menuAction?.Enable();
    }

    private void ApplyKeyBindings()
    {
        if (menuAction != null) KeyBindingPreferences.Apply(menuAction);
    }

    private void OnDisable()
    {
        SceneManager.activeSceneChanged -= HandleSceneChanged;
        KeyBindingPreferences.Changed -= ApplyKeyBindings;
        menuAction?.Disable();
        CloseWindow();
    }

    private void OnDestroy() => menuAction?.Dispose();

    private void HandleSceneChanged(Scene previous, Scene current) => CloseWindow();

    private void Update()
    {
        if (KeySettingsPage.SuppressMenuShortcut || menuAction?.WasPressedThisFrame() != true) return;
        if (IsOpen)
        {
            CloseWindow();
            return;
        }

        string scene = SceneManager.GetActiveScene().name;
        if (scene == TerminalSceneName || scene == BattleSceneName) OpenWindow();
    }

    private void OpenWindow()
    {
        if (IsOpen || SceneFadeTransition.IsTransitioning) return;
        if (window == null)
        {
            var reference = Resources.Load<SettingsWindowReference>("UI/SettingsWindowReference");
            if (reference == null || reference.Prefab == null)
            {
                Debug.LogError("SettingsWindowReference is missing its prefab.");
                return;
            }
            window = Instantiate(reference.Prefab, transform);
            window.Initialize(CloseWindow, ReturnToTitleFromWindow);
        }

        if (EventSystem.current == null)
        {
            temporaryEventSystem = new GameObject("SettingsEventSystem");
            temporaryEventSystem.transform.SetParent(transform, false);
            temporaryEventSystem.AddComponent<EventSystem>();
            temporaryEventSystem.AddComponent<InputSystemUIInputModule>();
        }
        previousSelection = EventSystem.current?.currentSelectedGameObject;
        var battle = FindActiveBattle();
        battle?.CancelCardDrag();
        previousTimeScale = Time.timeScale;
        Time.timeScale = 0f;
        window.Show(battle != null && battle.CanSaveAndReturnToTitle,
            SceneManager.GetActiveScene().name == TerminalSceneName);
        EventSystem.current?.SetSelectedGameObject(window.CloseButton.gameObject);
    }

    private void CloseWindow()
    {
        if (window == null || !window.gameObject.activeSelf) return;
        window.gameObject.SetActive(false);
        Time.timeScale = previousTimeScale;
        EventSystem.current?.SetSelectedGameObject(previousSelection != null && previousSelection.activeInHierarchy
            ? previousSelection : null);
        previousSelection = null;
        if (temporaryEventSystem != null)
        {
            temporaryEventSystem.SetActive(false);
            Destroy(temporaryEventSystem);
            temporaryEventSystem = null;
        }
    }

    private void ReturnToTitleFromWindow()
    {
        if (SceneManager.GetActiveScene().name == TerminalSceneName)
        {
            if (!SceneFadeTransition.IsTransitioning && Application.CanStreamedLevelBeLoaded(TitleSceneName))
            {
                SceneFadeTransition.Go(TitleSceneName);
                CloseWindow();
            }
            return;
        }

        if (TrySaveAndReturnToTitle()) CloseWindow();
        else window.ShowSaveFailure();
    }

    public static bool CanSaveAndReturnToTitle =>
        FindActiveBattle() is BattleScene battle && battle.CanSaveAndReturnToTitle;

    public static bool TrySaveAndReturnToTitle()
    {
        var battle = FindActiveBattle();
        if (battle == null || !battle.CanSaveAndReturnToTitle || SceneFadeTransition.IsTransitioning)
            return false;

        if (!Application.CanStreamedLevelBeLoaded(TitleSceneName))
        {
            Debug.LogError($"Scene not registered: {TitleSceneName}");
            return false;
        }

        if (!battle.TrySaveBeforeLeaving()) return false;
        SceneManager.LoadScene(TitleSceneName);
        return true;
    }

    private static BattleScene FindActiveBattle()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.name != BattleSceneName) return null;

        var battle = Object.FindAnyObjectByType<BattleScene>();
        return battle != null && battle.gameObject.scene == scene ? battle : null;
    }
}
