using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>특급 전사 포상과 부활권을 전투 상태 아이콘 오른쪽에 표시한다.</summary>
[RequireComponent(typeof(CanvasRenderer))]
[DefaultExecutionOrder(170)]
public sealed class TrainingChecklistHud : UnityEngine.UI.MaskableGraphic
{
    private const float ChipHeight = 40f;
    private const float ChipGap = WeaponTraitHud.ChipGap;
    private const float GlyphCenterX = 18f;
    private const float NumberStart = 33f;
    private const float NumberEndInset = 8f;
    private const float RewardFlashTime = .46f;
    private static readonly Color32 Plate = new(8, 17, 29, 234);
    private static readonly Color32 Edge = new(43, 200, 226, 219);
    private static readonly Color32 InnerEdge = new(23, 75, 92, 225);
    private static readonly Color32 Corners = new(143, 244, 255, 248);
    private static readonly Color32 Amber = new(255, 210, 110, 255);
    private static readonly Color32 Number = new(229, 248, 255, 255);
    private static readonly Color32 Spent = new(155, 173, 185, 255);

    private sealed class Chip
    {
        public readonly string id;
        public readonly float width;
        public Rect bounds;
        public TextMeshProUGUI label;

        public Chip(string id, float width)
        {
            this.id = id;
            this.width = width;
        }
    }

    private readonly Chip[] chips =
    {
        new(TrainingChecklistEffects.SpecialWarriorReward, 183f),
        new(TrainingChecklistEffects.ReevaluationRevive, 58f)
    };
    private static readonly Vector2[][] WarriorGlyph =
    {
        new Vector2[] { new(0, 8), new(8, 0), new(0, -8), new(-8, 0), new(0, 8) },
        new Vector2[] { new(-11, 0), new(-4, 0) }, new Vector2[] { new(4, 0), new(11, 0) },
        new Vector2[] { new(0, 4), new(0, -4) }
    };

    private readonly List<Chip> visibleChips = new(2);
    private readonly Vector2[] corners = new Vector2[6];
    private TrainingRunTracker tracker;
    private WeaponTraitHud combatBand;
    private TMP_FontAsset font;
    private PlayerReviveIcon reviveIcon;
    private int warriorDamage;
    private float timeLimitBonus;
    private float rewardFlash;

    internal static void Create(Transform hud, TMP_FontAsset font, TrainingRunTracker tracker, WeaponTraitHud combatBand)
    {
        var root = new GameObject(nameof(TrainingChecklistHud), typeof(RectTransform));
        root.layer = hud.gameObject.layer;
        var rect = (RectTransform)root.transform;
        rect.SetParent(hud, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        var band = root.AddComponent<TrainingChecklistHud>();
        band.raycastTarget = false;
        band.font = font;
        band.tracker = tracker;
        band.combatBand = combatBand;
        if (band.isActiveAndEnabled) band.Subscribe();
    }

    private void LateUpdate()
    {
        if (visibleChips.Count > 0) AlignToCombatBand();
    }

    private void AlignToCombatBand()
    {
        Vector2 position = WeaponTraitHud.BandPosition;
        if (combatBand != null && combatBand.isActiveAndEnabled)
        {
            position = combatBand.rectTransform.anchoredPosition;
            float rightEdge = combatBand.VisibleRightEdge;
            if (rightEdge > 0f) position.x += rightEdge + ChipGap;
        }
        position.y -= (WeaponTraitHud.ChipSize - ChipHeight) * .5f;
        if (rectTransform.anchoredPosition != position) rectTransform.anchoredPosition = position;
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        Subscribe();
    }

    protected override void OnDisable()
    {
        if (tracker != null) tracker.ChecklistStatusChanged -= Refresh;
        base.OnDisable();
    }

    private void Subscribe()
    {
        if (tracker == null) return;
        tracker.ChecklistStatusChanged += Refresh;
        Refresh();
    }

    private void Refresh()
    {
        warriorDamage = tracker.ChecklistWarriorDamage;
        float bonus = tracker.TimeLimitBonus;
        if (bonus > timeLimitBonus) rewardFlash = RewardFlashTime;
        if (bonus == 0f) rewardFlash = 0f;
        timeLimitBonus = bonus;

        visibleChips.Clear();
        float x = 0f;
        foreach (var chip in chips)
        {
            if (!tracker.HasChecklistEffect(chip.id))
            {
                if (chip.label != null) chip.label.gameObject.SetActive(false);
                continue;
            }

            chip.bounds = new Rect(x, -ChipHeight, chip.width, ChipHeight);
            visibleChips.Add(chip);
            RefreshLabel(chip);
            x += chip.width + ChipGap;
        }

        if (reviveIcon != null)
            reviveIcon.SetState(tracker.ReviveState);
        rectTransform.sizeDelta = visibleChips.Count > 0 ? new Vector2(x - ChipGap, ChipHeight) : Vector2.zero;
        AlignToCombatBand();
        SetVerticesDirty();
    }

    private void RefreshLabel(Chip chip)
    {
        bool warrior = chip.id == TrainingChecklistEffects.SpecialWarriorReward;
        if (chip.label == null)
        {
            var node = new GameObject(chip.id, typeof(RectTransform), typeof(TextMeshProUGUI));
            node.layer = gameObject.layer;
            node.transform.SetParent(transform, false);
            chip.label = node.GetComponent<TextMeshProUGUI>();
            if (font != null) chip.label.font = font;
            chip.label.fontSize = warrior ? 19f : 18f;
            chip.label.fontStyle = FontStyles.Bold;
            chip.label.alignment = TextAlignmentOptions.Midline;
            chip.label.textWrappingMode = TextWrappingModes.NoWrap;
            chip.label.raycastTarget = false;

            var rect = chip.label.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, .5f);
            rect.sizeDelta = new Vector2(chip.width - NumberStart - NumberEndInset, 24f);
        }
        var center = chip.bounds.center;
        chip.label.rectTransform.anchoredPosition = new Vector2(chip.bounds.xMin + NumberStart, center.y + (warrior ? 3f : 0f));
        chip.label.color = !warrior && tracker.ReviveState == TrainingReviveState.Spent ? Spent : Number;
        chip.label.gameObject.SetActive(true);

        if (warrior) chip.label.SetText("{0}/{1}", warriorDamage, TrainingChecklistEffects.WarriorDamageThreshold);
        else
        {
            chip.label.text = tracker.ReviveState == TrainingReviveState.Ready ? "1" : "0";
            if (reviveIcon == null)
            {
                var prefab = Resources.Load<GameObject>(PlayerReviveIcon.ResourcePath);
                if (prefab != null && prefab.TryGetComponent(out PlayerReviveIcon icon))
                    reviveIcon = Instantiate(icon, transform);
            }
            if (reviveIcon != null)
            {
                var iconRect = reviveIcon.rectTransform;
                iconRect.anchorMin = iconRect.anchorMax = new Vector2(0f, 1f);
                iconRect.sizeDelta = new Vector2(25f, 24f);
                iconRect.anchoredPosition = new Vector2(chip.bounds.xMin + GlyphCenterX, center.y);
            }
        }
    }

    private void Update()
    {
        if (rewardFlash <= 0f) return;
        rewardFlash = Mathf.Max(0f, rewardFlash - Time.unscaledDeltaTime);
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(UnityEngine.UI.VertexHelper mesh)
    {
        mesh.Clear();
        foreach (var chip in visibleChips)
        {
            Rect bounds = chip.bounds;
            DrawPlate(mesh, bounds);
            if (chip.id != TrainingChecklistEffects.SpecialWarriorReward) continue;
            DrawWarriorGlyph(mesh, new Vector2(bounds.xMin + GlyphCenterX, bounds.center.y));
            DrawWarriorBar(mesh, bounds);
        }
    }

    private void DrawPlate(UnityEngine.UI.VertexHelper mesh, Rect bounds)
    {
        SetCorners(bounds, 1f, 7f);
        int first = mesh.currentVertCount;
        foreach (Vector2 point in corners) mesh.AddVert(point, Plate, Vector2.zero);
        for (int i = 1; i < corners.Length - 1; i++) mesh.AddTriangle(first, first + i, first + i + 1);

        // 안쪽 선은 바탕 위에, 밝은 꺾쇠는 바깥선 위에 놓는다.
        DrawOutline(mesh, 1.25f, Edge);
        var top = corners[2];
        var bottom = corners[5];
        DrawLine(mesh, top + Vector2.down * 5f, top, 1.7f, Corners);
        DrawLine(mesh, top, top + Vector2.right * 7f, 1.7f, Corners);
        DrawLine(mesh, bottom + Vector2.up * 5f, bottom, 1.7f, Corners);
        DrawLine(mesh, bottom, bottom + Vector2.left * 7f, 1.7f, Corners);
        SetCorners(bounds, 4f, 5f);
        DrawOutline(mesh, .65f, InnerEdge);
    }

    private void SetCorners(Rect rect, float inset, float chamfer)
    {
        float left = rect.xMin + inset, right = rect.xMax - inset;
        float bottom = rect.yMin + inset, top = rect.yMax - inset;
        corners[0] = new Vector2(left + chamfer, bottom);
        corners[1] = new Vector2(left, bottom + chamfer);
        corners[2] = new Vector2(left, top);
        corners[3] = new Vector2(right - chamfer, top);
        corners[4] = new Vector2(right, top - chamfer);
        corners[5] = new Vector2(right, bottom);
    }

    private void DrawOutline(UnityEngine.UI.VertexHelper mesh, float width, Color32 tint)
    {
        for (int i = 0; i < corners.Length; i++)
            DrawLine(mesh, corners[i], corners[(i + 1) % corners.Length], width, tint);
    }

    private static void DrawWarriorGlyph(UnityEngine.UI.VertexHelper mesh, Vector2 center)
    {
        Color32 edge = Amber;
        edge.a = 53;
        foreach (var path in WarriorGlyph)
        {
            for (int i = 1; i < path.Length; i++)
                DrawLine(mesh, center + path[i - 1], center + path[i], 3.6f, edge);
            for (int i = 1; i < path.Length; i++)
                DrawLine(mesh, center + path[i - 1], center + path[i], 1.65f, Amber);
        }
    }

    private void DrawWarriorBar(UnityEngine.UI.VertexHelper mesh, Rect bounds)
    {
        var start = new Vector2(bounds.xMin + NumberStart + 2f, bounds.yMin + 8f);
        var end = new Vector2(bounds.xMax - NumberEndInset - 2f, start.y);
        DrawLine(mesh, start, end, 2f, InnerEdge);
        float pulse = rewardFlash / RewardFlashTime;
        float progress = warriorDamage / (float)TrainingChecklistEffects.WarriorDamageThreshold;
        if (pulse > 0f)
        {
            var flash = Amber;
            flash.a = (byte)Mathf.RoundToInt(pulse * 220f);
            DrawLine(mesh, start, end, 3.4f, flash);
        }
        if (progress > 0f)
            DrawLine(mesh, start, Vector2.Lerp(start, end, progress), 2f, Amber);
    }

    private static void DrawLine(UnityEngine.UI.VertexHelper mesh, Vector2 a, Vector2 b, float width, Color32 tint)
    {
        Vector2 side = Vector2.Perpendicular((b - a).normalized) * (width * .5f);
        int first = mesh.currentVertCount;
        mesh.AddVert(a + side, tint, Vector2.zero);
        mesh.AddVert(b + side, tint, Vector2.zero);
        mesh.AddVert(b - side, tint, Vector2.zero);
        mesh.AddVert(a - side, tint, Vector2.zero);
        mesh.AddTriangle(first, first + 1, first + 2);
        mesh.AddTriangle(first, first + 2, first + 3);
    }
}
