using System;
using System.Text.RegularExpressions;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

/// <summary>조작 안내가 실제 키보드 바인딩과 같은 표기를 사용하게 한다.</summary>
public static class InputBindingDisplay
{
    public const string InventoryPath = "<Keyboard>/tab";

    private const string KeyboardPath = "<Keyboard>/";
    private static readonly Regex PromptToken = new Regex(@"\{(\w+)\}");

    // 기어 충전 중의 저장 키와 저장해 둔 스킬의 사용 조합을 구분한다. 전용 키는 둘 다 담당한다.
    public static string StoreDuringChargeAction => InputManager.Instance != null && InputManager.Instance.HasStoreSkillBinding ? "StoreSkill" : "Attack";
    public static string StoreDuringCharge => Get(StoreDuringChargeAction);
    public static string StoreSkill => FindLabel("Player/StoreSkill", null) ?? Get("Move", "down") + " + " + Get("Gear");
    // Enter·Esc는 메뉴 확인·취소의 고정 키다(2026-12-04 사용자 요청, InputManager.MenuConfirmKeys 참고).
    // 바꿀 수 없는 키라 바꿀 수 있는 메뉴 키 뒤에 붙여 'Z / Enter'·'X / Esc'로 보여 준다.
    public const string FixedConfirmKey = "Enter";
    public const string FixedCancelKey = "Esc";
    public static string Confirm => WithFixedKey(Get("UI/Submit"), FixedConfirmKey);
    public static string Cancel => WithFixedKey(Get("UI/Cancel"), FixedCancelKey);

    private static string WithFixedKey(string key, string fixedKey) =>
        string.IsNullOrEmpty(key) || key == "미할당" || string.Equals(key, fixedKey, StringComparison.OrdinalIgnoreCase)
            ? fixedKey : key + " / " + fixedKey;

    public static string Get(string action, string part = null)
    {
        if (string.IsNullOrEmpty(action)) return string.Empty;
        string qualified = action.Contains("/") ? action : "Player/" + action;
        if (qualified == "Player/StoreSkill") return StoreSkill;
        if (qualified == "Player/Inventory") return DisplayKey(InventoryPath, "Tab");
        // Esc는 Escape 조작의 고정 키라(InputManager가 실행 중에 따로 묶는다) 저장된 옛 키 설정과 상관없이 Esc로 보여 준다.
        if (qualified == "Player/Escape") return FixedCancelKey;
        if (qualified == "Player/Move" && string.IsNullOrEmpty(part)) return Get(action, "left") + " / " + Get(action, "right");

        string label = FindLabel(qualified, part);
        if (label != null) return label;
        if (InputManager.Instance != null && InputManager.Instance.Actions.FindAction(qualified) != null) return "미할당";
        return DefaultLabel(qualified, part);
    }

    public static string Title(string action) => action switch
    {
        "Move" => "이동",
        "Jump" => "점프",
        "Dash" => "대시",
        "Attack" => "공격",
        "Gear" => "기어",
        "SecondaryWeapon" => "보조 무기",
        "SwapWeapon" => "무장 전환",
        "Interact" => "상호작용",
        "StoreSkill" => "스킬 저장",
        "ToggleAutoAim" => "자동 조준 전환",
        "Escape" => "취소",
        "Inventory" => "휴대용 단말기",
        _ => action
    };

    public static string Format(string template)
    {
        if (string.IsNullOrEmpty(template)) return template;
        return PromptToken.Replace(template, token => token.Groups[1].Value switch
        {
            "Confirm" => Confirm,
            "Cancel" => Cancel,
            "Escape" => Get("Escape"),
            "MenuUp" => Get("UI/Navigate", "up"),
            "MenuDown" => Get("UI/Navigate", "down"),
            "MenuLeft" => Get("UI/Navigate", "left"),
            "MenuRight" => Get("UI/Navigate", "right"),
            "MenuVertical" => Get("UI/Navigate", "up") + " " + Get("UI/Navigate", "down"),
            "MenuHorizontal" => Get("UI/Navigate", "left") + " " + Get("UI/Navigate", "right"),
            "MenuDirections" => Get("UI/Navigate", "left") + " " + Get("UI/Navigate", "right") + " " + Get("UI/Navigate", "up") + " " + Get("UI/Navigate", "down"),
            "Move" => Get("Move"),
            "Attack" => Get("Attack"),
            "Dash" => Get("Dash"),
            "Gear" => Get("Gear"),
            "Interact" => Get("Interact"),
            "Inventory" => Get("Inventory"),
            "StoreSkill" => StoreSkill,
            "ToggleAutoAim" => Get("ToggleAutoAim"),
            _ => token.Value
        });
    }

    public static ButtonControl KeyboardButton(string qualified, string part)
    {
        var keyboard = Keyboard.current;
        var action = FindAction(qualified);
        int index = FindKeyboardBinding(action, qualified, part);
        if (keyboard == null || index < 0) return null;
        return InputControlPath.TryFindControl(keyboard, action.bindings[index].effectivePath) as ButtonControl;
    }

    private static InputAction FindAction(string qualified)
    {
        var manager = InputManager.Instance;
        return manager != null ? manager.Actions.FindAction(qualified) : null;
    }

    private static string FindLabel(string qualified, string part)
    {
        var action = FindAction(qualified);
        int index = FindKeyboardBinding(action, qualified, part);
        return index < 0 ? null : DisplayKey(action.bindings[index].effectivePath, action.GetBindingDisplayString(index, InputBinding.DisplayStringOptions.DontIncludeInteractions));
    }

    private static int FindKeyboardBinding(InputAction action, string qualified, string part)
    {
        if (action == null) return -1;

        int candidate = -1;
        for (int i = 0; i < action.bindings.Count; i++)
        {
            var binding = action.bindings[i];
            string effective = binding.effectivePath;
            if (binding.isComposite || string.IsNullOrEmpty(effective)
                || (!effective.StartsWith(KeyboardPath, StringComparison.OrdinalIgnoreCase)
                    && !(qualified.StartsWith("Player/", StringComparison.Ordinal)
                        && effective.StartsWith("<Mouse>/", StringComparison.OrdinalIgnoreCase)))
                || (!string.IsNullOrEmpty(part) && !string.Equals(binding.name, part, StringComparison.OrdinalIgnoreCase))) continue;

            if (candidate < 0) candidate = i;
            if (qualified == "UI/Navigate" && binding.path?.EndsWith("Arrow", StringComparison.OrdinalIgnoreCase) == true)
            {
                candidate = i;
                break;
            }
        }

        return candidate;
    }

    public static string DisplayKey(string path, string label) => path.ToLowerInvariant() switch
    {
        "<keyboard>/uparrow" => "↑",
        "<keyboard>/downarrow" => "↓",
        "<keyboard>/leftarrow" => "←",
        "<keyboard>/rightarrow" => "→",
        "<keyboard>/escape" => "Esc",
        "<keyboard>/shift" => "Shift",
        "<mouse>/leftbutton" => "좌클릭",
        "<mouse>/rightbutton" => "우클릭",
        "<mouse>/middlebutton" => "휠 클릭",
        "<keyboard>/leftshift" => "LShift",
        "<keyboard>/rightshift" => "RShift",
        "<keyboard>/leftctrl" => "LCtrl",
        "<keyboard>/rightctrl" => "RCtrl",
        "<keyboard>/leftalt" => "LAlt",
        "<keyboard>/rightalt" => "RAlt",
        _ => label
    };

    private static string DefaultLabel(string qualified, string part) => qualified switch
    {
        "Player/Move" or "UI/Navigate" => part switch { "up" => "↑", "down" => "↓", "left" => "←", "right" => "→", _ => "← → ↑ ↓" },
        "Player/Attack" or "UI/Cancel" => "X",
        "Player/Jump" or "UI/Submit" => "Z",
        "Player/Dash" => "C",
        "Player/Gear" => "Space",
        "Player/SecondaryWeapon" => "A",
        "Player/SwapWeapon" => "S",
        "Player/Interact" => "Shift",
        "Player/Escape" => "Esc",
        "Player/ToggleAutoAim" => "V",
        _ => "미할당"
    };
}
