using System.Collections.Generic;
using UnityEngine;
public class UIManager : MonoBehaviour
{
    private class UIInputEntry
    {
        public IUIInputReceiver receiver;
        public UIInputLayer layer;

        public UIInputEntry(IUIInputReceiver receiver, UIInputLayer layer)
        {
            this.receiver = receiver;
            this.layer = layer;
        }
    }

    public static UIManager Instance { get; private set; }

    [Header("HUD")]
    [SerializeField] private PlayerHUD hud;
    [SerializeField] private StageHUD stageHud;
    [SerializeField] private TrainingScoreboardUI trainingScoreboardUI;
    [SerializeField] private TrainingCompleteBoardUI completeScoreBoardUI;

    [Header("PauseUI")]
    [SerializeField] private PauseMenuController pauseMenuController;

    [Header("Screen Effect")]
    [SerializeField] private ScreenEffect screenEffect;

    [Header("UI Input")]
    [SerializeField] private float inputLockDuration = 0.12f;
    [SerializeField] private float moveRepeatStartDelay = 0.35f;
    [SerializeField] private float moveRepeatInterval = 0.12f;
    public bool IsUIInputBlocked { get; set; }
    // Lobby 안내가 단말기 여는 키만 남기고 입력을 막아 둔 동안에는 일시정지 메뉴도 열지 않는다.
    public bool PauseInputBlocked { get; set; }
    internal Transform CourseDialogParent => completeScoreBoardUI.transform.parent;
    public bool IsCompleteBoardOpen => completeScoreBoardUI != null && completeScoreBoardUI.IsOpen;
    public bool IsDeathUIOpen => completeScoreBoardUI != null && completeScoreBoardUI.IsDefeatOpen;

    private readonly List<UIInputEntry> inputStack = new();
    private Vector2 lastMoveInput;
    private Vector2 heldMoveDir;
    private float nextMoveRepeatTime;
    private float inputLockedUntil;
    private float gamePlayerInputLockedUntil;
    private int gameplayBlockCount;
    public bool HasActiveInputUI => GetCurrentEntry() != null;
    public bool BlocksGameplayInput
    {
        get
        {
            if (gameplayBlockCount > 0)
                return true;

            if (Time.unscaledTime < gamePlayerInputLockedUntil)
                return true;

            CleanupInvalidEntries();

            for (int i = 0; i < inputStack.Count; i++)
            {
                UIInputLayer layer = inputStack[i].layer;

                if (layer == UIInputLayer.Gameplay ||
                    layer == UIInputLayer.Pause ||
                    layer == UIInputLayer.System)
                    return true;
            }

            return false;
        }
    }
    private void Awake()
    {
        Instance = this;
    }
    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }
    public void Update()
    {
        // UI 입력 차단
        if (IsUIInputBlocked || InputManager.Instance == null)
            return;

        if (!HandleEscapeInput()) HandleUIInput();
    }

    private bool HandleEscapeInput()
    {
        var current = GetCurrentEntry();
        if (current == null && CoopSession.Instance is { Voting:true } vote && InputManager.Pressed(Button.Escape))
        {
            vote.VoteLocal(false);
            return true;
        }
        if (current == null && CoopSession.Instance != null && CoopSession.Instance.Guest)
        {
            if (InputManager.Pressed(Button.Escape)) CoopSession.Instance.Open();
            return true;
        }
        if (current == null && (PauseInputBlocked || pauseMenuController == null)) return false;
        // Esc는 메뉴 취소(UI.Cancel)에도 고정 키로 묶여 있다(2026-12-04). InputManager가 Escape와 그 메뉴 취소를 한 입력으로 함께 소비하므로
        // 여기서 받은 Esc는 잠금 중에 삼켜도, 잠금이 풀린 뒤에도 HandleUIInput에서 OnCancel로 다시 처리되지 않는다.
        if (!InputManager.Pressed(Button.Escape)) return false;
        if (IsInputLocked()) return true;

        // Esc는 현재 최상단 UI 한 곳에만 전달하고, 같은 프레임에 아래 UI로 넘어가지 않는다.
        if (current != null)
        {
            current.receiver.OnCancel();
            LockInput();
        }
        else
        {
            pauseMenuController.Show();
            LockInput();
        }
        return true;
    }
    private void HandleUIInput()
    {
        UIInputEntry current = GetCurrentEntry();

        if (current == null)
            return;

        IUIInputReceiver receiver = current.receiver;

        Vector2 move = InputManager.Instance.MenuMove;

        bool hasMoveInput = move.sqrMagnitude > 0.1f;
        bool hadMoveInput = lastMoveInput.sqrMagnitude > 0.1f;

        if (!IsInputLocked())
        {
            if (InputManager.MenuCancelPressed())
            {
                receiver.OnCancel();
                LockInput();
                lastMoveInput = move;
                return;
            }
            if (InputManager.MenuConfirmPressed())
            {
                receiver.OnConfirm();
                LockInput();
                lastMoveInput = move;
                return;
            }
            if (hasMoveInput)
            {
                Vector2 moveDir = GetDominantMoveDir(move);

                bool isNewMoveInput = !hadMoveInput || moveDir != heldMoveDir;
                bool canRepeat = Time.unscaledTime >= nextMoveRepeatTime;

                if (isNewMoveInput || canRepeat)
                {
                    receiver.OnMove(moveDir);
                    LockInput();

                    heldMoveDir = moveDir;

                    nextMoveRepeatTime = Time.unscaledTime +
                        (isNewMoveInput ? moveRepeatStartDelay : moveRepeatInterval);
                }
            }
            else
            {
                heldMoveDir = Vector2.zero;
            }
        }
        else
        {
            // Lock 중에도 입력이 풀렸는지 기록
            if (!hasMoveInput)
                heldMoveDir = Vector2.zero;
        }

        // 매 프레임 마지막 입력 상태 갱신
        lastMoveInput = move;
    }
    private Vector2 GetDominantMoveDir(Vector2 move)
    {
        if (Mathf.Abs(move.x) >= Mathf.Abs(move.y))
            return new Vector2(Mathf.Sign(move.x), 0f);

        return new Vector2(0f, Mathf.Sign(move.y));
    }
    private void LockGameplayInputBriefly()
    {
        gamePlayerInputLockedUntil = Time.unscaledTime + inputLockDuration;
    }

    private UIInputEntry GetCurrentEntry()
    {
        CleanupInvalidEntries();

        if (inputStack.Count <= 0)
            return null;

        return inputStack[inputStack.Count - 1];
    }

    private void CleanupInvalidEntries()
    {
        for (int i = inputStack.Count - 1; i >= 0; i--)
        {
            IUIInputReceiver receiver = inputStack[i].receiver;

            if (receiver == null || !receiver.IsActive)
                inputStack.RemoveAt(i);
        }
    }
    private bool IsInputLocked()
    {
        return Time.unscaledTime < inputLockedUntil;
    }

    private void LockInput()
    {
        inputLockedUntil = Time.unscaledTime + inputLockDuration;
    }
    /// <summary>
    /// UI 연출용 입력 제한 (true: 모든 UI 입력 차단, false: 해제)
    /// </summary>
    public void SetUIInputBlock(bool block)
    {
        IsUIInputBlocked = block;

        // 입력을 해제하는 순간 혹시 남아있을지 모를 가상 입력 값을 초기화.
        if (!block)
        {
            lastMoveInput = Vector2.zero;
            heldMoveDir = Vector2.zero;
        }
    }
    public void PushGameplayBlock()
    {
        gameplayBlockCount++;
    }

    public void PopGameplayBlock()
    {
        gameplayBlockCount = Mathf.Max(0, gameplayBlockCount - 1);
    }

    public void ClearGameplayBlocks()
    {
        gameplayBlockCount = 0;
    }
    // 포인터와 직접 호출도 실제 최상단 입력 수신자만 처리하게 한다. 스택 순서는 바꾸지 않는다.
    public bool IsCurrentInputTarget(IUIInputReceiver receiver)
    {
        var current = GetCurrentEntry();
        return current != null && object.ReferenceEquals(current.receiver, receiver);
    }

    public void SetInputTarget(IUIInputReceiver ui)
    {
        PushInputTarget(ui, UIInputLayer.Gameplay);
    }
    public void SetInputTarget(IUIInputReceiver ui, UIInputLayer layer)
    {
        PushInputTarget(ui, layer);
    }
    public void ClearInputTarget(IUIInputReceiver ui)
    {
        RemoveInputTarget(ui);
    }
    public void PushInputTarget(IUIInputReceiver ui, UIInputLayer layer)
    {
        if (ui == null)
            return;

        RemoveInputTarget(ui);
        inputStack.Add(new UIInputEntry(ui, layer));

        LockInput();
    }

    public void RemoveInputTarget(IUIInputReceiver ui)
    {
        if (ui == null)
            return;

        for (int i = inputStack.Count - 1; i >= 0; i--)
        {
            if (inputStack[i].receiver == ui)
                inputStack.RemoveAt(i);
        }

        LockInput();
        LockGameplayInputBriefly();
    }
    public void HUDVisible(bool isVisible)
    {
        hud.HUDVisible(isVisible);
    }
    public void UpdateHP(float currentHP, float maxHP)
    {
        hud.SetHP(currentHP, maxHP);
    }
    public void SetGearStageColors(Color stage1, Color stage2, Color stage3)
    {
        hud.SetGearStageColors(stage1, stage2, stage3);
    }

    public void UpdateBossHP(float normalized)
    {
        stageHud.UpdateBossHP(normalized);
    }
    public void UpdateBossShield(float normalized)
    {
        stageHud.UpdateBossShield(normalized);
    }
    public void UpdateSkillGauge(float gauge, float maxGauge, WeaponSet weaponSet)
    {
        hud.SetSkillGauge(gauge, maxGauge);
        hud.UpdateWeaponSetImage(weaponSet, gauge);
    }
    public void UpdateWeaponCooldowns(
    float normalRemaining,
    float normalDuration,
    float gear1Remaining,
    float gear1Duration,
    float gear2Remaining,
    float gear2Duration,
    float gear3Remaining,
    float gear3Duration,
    float secondaryRemaining,
    float secondaryDuration)
    {
        hud.UpdateWeaponCooldowns(
            normalRemaining,
            normalDuration,
            gear1Remaining,
            gear1Duration,
            gear2Remaining,
            gear2Duration,
            gear3Remaining,
            gear3Duration,
            secondaryRemaining,
            secondaryDuration);
    }
    public void StartShieldBreakEffect()
    {
        screenEffect.OnShieldBreakTextEffect();
    }
    public void StartBreakEffect()
    {
        screenEffect.OnBreakTextEffect();
    }
    public void StartScreenFade(float value, float duration)
    {
        screenEffect.OnScreenFadeEffect(value, duration);
    }
    public void StartWireframeEffect(float fadeValue, Color colorValue, float duration)
    {
        screenEffect.OnWireframeEffect(fadeValue, colorValue, duration);
    }
    // Wave 전환 패널: TrainingScoreboard Prefab 안의 패널(2026-11-10 리메이크). 옛 ScreenEffect 패널은 2026-11-11에 지웠다.
    public void StartWavePanelEffect(int value)
    {
        if (trainingScoreboardUI != null)
            trainingScoreboardUI.PlayWaveTransition(value);
    }
    // 모든 Wave 클리어 패널: TrainingCompleteBoard Prefab 안의 패널. 옛 ScreenEffect 패널은 2026-11-11에 지웠다.
    public void StartTrainingCompletePanelEffect()
    {
        if (completeScoreBoardUI != null)
            completeScoreBoardUI.PlayClearPanel();
    }
    public void StartWeaponSwap(WeaponSet weaponSet, float value, bool animate = false)
    {
        hud.SwapWeaponSetImage(weaponSet, value, animate);
    }
    internal EnemyController DisplayedBoss { get; private set; }
    internal void SetRemoteBossLabel(string label, bool shield) => stageHud.SetRemoteBossLabel(label,shield);

    public void ShowBossHP(bool value) => ShowBossHP(value, null);
    // boss를 넘기면 보스 체력바가 그 보스의 표준 이름과 쉴드 상태(브레이크 가능·브레이크)를 함께 보여 준다.
    public void ShowBossHP(bool value, EnemyController boss)
    {
        DisplayedBoss = value ? boss : null;
        if (value)
        {
            stageHud.ShowBossHP(boss);
        }
        else
        {
            stageHud.HideBossHP();
        }  
        // 훈련 코너 상황판이 보스 HP 바와 겹치는 화면비(16:9 등)에서는 바 아래로 비켜 준다.
        if (trainingScoreboardUI != null)
            trainingScoreboardUI.SetBossBarArea(value ? stageHud.BossBarRect : null);
    }
    /// <summary>보스 등장 경고와 화살표를 즉시 정리한다.</summary>
    public void HideWarningLine() => stageHud?.HideWarningLine();

    public void ShowWarningLine()
    {
        stageHud.ShowWarningLine();
        // 보스 등장 경고는 훈련 한도 경고와 같은 자리에 뜬다. 그동안 한도 경고를 흐리게 한다.
        if (trainingScoreboardUI != null)
            trainingScoreboardUI.NotifyBossWarning();
    }
    // 사망 UI: TrainingCompleteBoard Prefab 안의 패배 화면(2026-11-10 개편). 옛 PlayerDeathMenu는 2026-11-11에 지웠다.
    public void ShowDeathUI(bool value)
    {
        if (completeScoreBoardUI == null || !completeScoreBoardUI.HasDefeatScreen)
            return;
        if (value) completeScoreBoardUI.ShowDefeat();
        else completeScoreBoardUI.HideDefeat();
    }
    public void ShowTrainingScoreBoard(bool value, TrainingRunTracker tracker)
    {
        if (value)
        {
            trainingScoreboardUI.ShowTrainingScoreboard(tracker);
        }
        else
        {
            trainingScoreboardUI.HideTrainingScoreboard();
        }
    }
    public void ShowCompleteScoreBoard(bool value, RunResult result = default)
    {
        if (value)
        {
            completeScoreBoardUI.ShowResult(result);
        }
        else
        {
            completeScoreBoardUI.Hide();
        }
    }
}
