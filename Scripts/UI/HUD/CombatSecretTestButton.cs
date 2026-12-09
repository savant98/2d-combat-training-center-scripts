#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

// Lobby HUD 오른쪽 위의 Editor 전용 테스트 버튼(빌드에는 들어가지 않는다). Lobby에서 조작할 수 있을 때만 보인다.
// - 테스트 · Stomper 처치 직후: 전투 훈련을 Stomper 처치 직후 상태로 연다.
// - 테스트 · 관리자 카드키 획득(2026-12-09 사용자 요청): 구 로비로 가는 SECTOR 02 문의 관리자 권한 카드키를 지금 세이브에 기록한다.
//   카드키 획득 경로는 나중에 정한다(사용자 결정). 이미 가지고 있으면 숨기고, 누른 직후에는 획득 완료를 잠깐 보여 준다.
public sealed class CombatSecretTestButton : MonoBehaviour
{
    private const float ButtonHeight = 46f, ButtonGap = 8f;
    private const float KeycardNoticeSeconds = 1.5f;
    private const string KeycardText = "테스트 · 관리자 카드키 획득";
    private const string KeycardGrantedText = "관리자 카드키 획득 완료";

    private readonly List<(GameObject control, Func<bool> visible)> controls = new();
    private TextMeshProUGUI keycardLabel;
    private float keycardNoticeUntil = -1f;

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
        AddButton(canvas, "StomperClearedTestButton", "테스트 · Stomper 처치 직후", 0, Preview, CanPreview);
        keycardLabel = AddButton(canvas, "AdminKeycardTestButton", KeycardText, 1, GrantKeycard,
            () => CanPreview() && (!OldLobbyFlags.HasAdminKeycard || keycardNoticeUntil >= 0f));
    }

    // 오른쪽 위에서 row번째 줄에 버튼을 만든다. 처음에는 꺼 두고 Update가 보일 조건에 맞춰 켠다.
    private TextMeshProUGUI AddButton(RectTransform canvas, string name, string text, int row, UnityAction onClick, Func<bool> visible)
    {
        var control = new GameObject(name,
            typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button));
        control.layer = canvas.gameObject.layer;
        control.SetActive(false);
        var rect = (RectTransform)control.transform;
        rect.SetParent(canvas, false);
        var fade = canvas.Find("FadePanel");
        if (fade != null) rect.SetSiblingIndex(fade.GetSiblingIndex());
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
        rect.anchoredPosition = new Vector2(-24f, -24f - row * (ButtonHeight + ButtonGap));
        rect.sizeDelta = new Vector2(318f, ButtonHeight);

        var background = control.GetComponent<UnityEngine.UI.Image>();
        background.color = TrainingBoardStyle.SlotFill;
        var button = control.GetComponent<UnityEngine.UI.Button>();
        button.targetGraphic = background;
        button.navigation = new UnityEngine.UI.Navigation { mode = UnityEngine.UI.Navigation.Mode.None };
        var colors = button.colors;
        colors.highlightedColor = TrainingBoardStyle.LineBright;
        colors.pressedColor = TrainingBoardStyle.Line;
        button.colors = colors;
        button.onClick.AddListener(onClick);

        var labelObject = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        labelObject.layer = control.layer;
        var label = labelObject.GetComponent<TextMeshProUGUI>();
        label.rectTransform.SetParent(rect, false);
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = new Vector2(12f, 0f);
        label.rectTransform.offsetMax = new Vector2(-12f, 0f);
        var prefab = Resources.Load<GameObject>(DungeonFieldTerminal.ResourcePath);
        if (prefab != null) label.font = prefab.GetComponent<DungeonFieldTerminal>()?.TitleText?.font;
        label.text = DungeonUiText.Static(text);
        label.alignment = TextAlignmentOptions.Center;
        label.fontSize = 20f;
        label.color = TrainingBoardStyle.LineBright;
        label.raycastTarget = false;

        controls.Add((control, visible));
        return label;
    }

    private void Update()
    {
        // 획득 완료 알림이 끝나면 원래 문구로 돌린다(Tools/OldLobby 메뉴로 회수하면 다시 누를 수 있다).
        if (keycardNoticeUntil >= 0f && Time.unscaledTime >= keycardNoticeUntil)
        {
            keycardNoticeUntil = -1f;
            keycardLabel.text = DungeonUiText.Static(KeycardText);
        }
        foreach (var (control, visible) in controls)
        {
            bool show = visible();
            if (control.activeSelf != show) control.SetActive(show);
        }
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

    // 지금 세이브에 관리자 카드키 기록을 남기고 바로 저장한다(OldLobbyFlags.DebugSet — Tools/OldLobby 메뉴와 같은 경로).
    private void GrantKeycard()
    {
        if (!CanPreview() || OldLobbyFlags.HasAdminKeycard) return;
        Debug.Log("[구 로비 테스트] " + OldLobbyFlags.DebugSet(OldLobbyFlags.AdminKeycard, true));
        if (!OldLobbyFlags.Has(OldLobbyFlags.AdminKeycard)) return;
        keycardNoticeUntil = Time.unscaledTime + KeycardNoticeSeconds;
        keycardLabel.text = DungeonUiText.Static(KeycardGrantedText);
    }
}
#endif
