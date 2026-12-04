#if UNITY_EDITOR
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class CombatSecretTestButton : MonoBehaviour
{
    private GameObject control;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Register()
    {
        SceneManager.sceneLoaded -= CreateInScene;
        SceneManager.sceneLoaded += CreateInScene;
        // 장면을 다시 읽지 않고 Play를 시작해도 이미 불러온 로비 UI를 연결한다.
        for (int i = 0; i < SceneManager.sceneCount; i++)
            CreateInScene(SceneManager.GetSceneAt(i), LoadSceneMode.Single);
    }

    private static void CreateInScene(Scene scene, LoadSceneMode mode)
    {
        if (!Application.isPlaying) return;
        foreach (var root in scene.GetRootGameObjects())
        {
            var effect = root.GetComponentInChildren<ScreenEffect>(true);
            var overlay = effect != null ? effect.OverlayRoot : null;
            if (overlay == null || !(overlay.parent is RectTransform canvas)) continue;
            if (!canvas.TryGetComponent<CombatSecretTestButton>(out _))
                canvas.gameObject.AddComponent<CombatSecretTestButton>().Build(canvas);
            return;
        }
    }

    private void Build(RectTransform canvas)
    {
        control = new GameObject("StomperClearedTestButton",
            typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button));
        control.layer = canvas.gameObject.layer;
        control.SetActive(false);
        var rect = (RectTransform)control.transform;
        rect.SetParent(canvas, false);
        var fade = canvas.Find("FadePanel");
        if (fade != null) rect.SetSiblingIndex(fade.GetSiblingIndex());
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
        rect.anchoredPosition = new Vector2(-24f, -24f);
        rect.sizeDelta = new Vector2(318f, 46f);

        var background = control.GetComponent<UnityEngine.UI.Image>();
        background.color = TrainingBoardStyle.SlotFill;
        var button = control.GetComponent<UnityEngine.UI.Button>();
        button.targetGraphic = background;
        button.navigation = new UnityEngine.UI.Navigation { mode = UnityEngine.UI.Navigation.Mode.None };
        var colors = button.colors;
        colors.highlightedColor = TrainingBoardStyle.LineBright;
        colors.pressedColor = TrainingBoardStyle.Line;
        button.colors = colors;
        button.onClick.AddListener(Preview);

        var text = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        text.layer = control.layer;
        var label = text.GetComponent<TextMeshProUGUI>();
        label.rectTransform.SetParent(rect, false);
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = new Vector2(12f, 0f);
        label.rectTransform.offsetMax = new Vector2(-12f, 0f);
        var prefab = Resources.Load<GameObject>(DungeonFieldTerminal.ResourcePath);
        if (prefab != null) label.font = prefab.GetComponent<DungeonFieldTerminal>()?.TitleText?.font;
        label.text = DungeonUiText.Static("테스트 · Stomper 처치 직후");
        label.alignment = TextAlignmentOptions.Center;
        label.fontSize = 20f;
        label.color = TrainingBoardStyle.LineBright;
        label.raycastTarget = false;
    }

    private void Update()
    {
        bool visible = CanPreview();
        if (control.activeSelf != visible) control.SetActive(visible);
    }

    private static bool CanPreview()
    {
        var game = GameManager.Instance;
        var ui = UIManager.Instance;
        var transition = RoomTransitionManager.Instance;
        return game != null && game.LobbyRoom != null && RoomManager.Instance?.CurrentRoom == game.LobbyRoom
            && game.Player != null && game.Player.isActiveAndEnabled && game.Player.Health != null && !game.Player.Health.IsDead
            && transition != null && !transition.IsTransitioning && ui != null
            && !ui.HasActiveInputUI && !ui.BlocksGameplayInput && !ui.IsUIInputBlocked
            && GameTimeController.Instance != null && !GameTimeController.Instance.IsPaused;
    }

    private static void Preview()
    {
        if (!CanPreview()) return;
        var host = FindFirstObjectByType<TrainingRoomHost>(FindObjectsInactive.Include);
        var wave = TrainingCatalogSO.Load()?.Find("CombatBasic")?.waveData;
        if (host == null || host.entryPoint == null || !host.TryGetComponent(out Room room) || wave == null)
        {
            Debug.LogError("[전투 훈련 테스트] 훈련장 또는 전투 훈련 데이터를 찾지 못했습니다.");
            return;
        }

        RoomTransitionManager.Instance.RequestTransition(new RoomTransitionRequest
        {
            targetRoom = room,
            teleportPoint = host.entryPoint,
            waveData = wave,
            transitionEffect = ScriptableObject.CreateInstance<CombatSecretTestTransitionSO>(),
        });
    }
}
#endif
