using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>장비 안내 목록의 공개 상태를 그대로 읽는 전시 전용 군장.</summary>
public sealed class CombatKitView : MonoBehaviour
{
    [System.Serializable]
    public struct Mount
    {
        public GameObject guide;
        public Image art;
        public Shadow shadow;
    }

    [SerializeField] private Mount[] mounts;
    [SerializeField] private TextMeshProUGUI count;
    [SerializeField] private TextMeshProUGUI certificates, passes, medals;
    [SerializeField] private RectTransform left, right, rotor;
    [SerializeField] private Image[] flames;
    [SerializeField] private CanvasGroup contents;
    private DataManager data;
    private Vector2 rest;
    private float opened;
    private int lastCertificates = -1, lastPasses = -1, lastMedals = -1;

    public void Refresh(DataManager source)
    {
        data = source;
        int issued = 0;
        foreach (var mount in mounts)
        {
            bool unlocked = mount.guide.activeSelf;
            if (unlocked) issued++;
            mount.art.color = unlocked ? Color.white : Color.black;
            mount.shadow.effectColor = unlocked ? new Color(0, 0, 0, .64f) : new Color32(83, 117, 137, 150);
            mount.shadow.effectDistance = new Vector2(0, unlocked ? -4 : -1);
        }
        count.richText = true;
        count.text = $"장비<space=1em>{issued} / {mounts.Length}";
        RefreshSupplies();
    }

    private void RefreshSupplies()
    {
        SetCount(certificates, data != null ? data.TrainingCertificates : 0, ref lastCertificates);
        SetCount(passes, data != null ? data.CombatPasses : 0, ref lastPasses);
        SetCount(medals, data != null ? data.TrainingMedals : 0, ref lastMedals);
    }

    private static void SetCount(TextMeshProUGUI label, int value, ref int previous)
    {
        if (value == previous) return;
        previous = value;
        label.text = $"×{value}";
    }

    private void Awake() => rest = ((RectTransform)contents.transform).anchoredPosition;

    private void OnEnable()
    {
        opened = Time.unscaledTime;
        Update();
    }

    private void Update()
    {
        RefreshSupplies();
        float t = Time.unscaledTime - opened;
        if (t < .5f || contents.alpha < 1f)
        {
            float wing = 1f - .55f * Mathf.Pow(1f - Mathf.Clamp01(t / .44f), 4f);
            left.localScale = new Vector3(wing, 1, 1);
            right.localScale = new Vector3(-wing, 1, 1);
            float seat = Mathf.Pow(1f - Mathf.Clamp01(t / .49f), 2f);
            contents.alpha = 1f - .9f * seat;
            ((RectTransform)contents.transform).anchoredPosition = rest + Vector2.up * (12f * seat);
        }
        rotor.localRotation = Quaternion.Euler(0, 0, t * (-360f / 14f));
        var flame = new Color(1, 1, 1, .55f - .45f * Mathf.Cos(t * 2f * Mathf.PI));
        foreach (var jet in flames) jet.color = flame;
    }
}
