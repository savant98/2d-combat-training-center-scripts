using UnityEngine;

// 헤비 펜서의 막대만 코어를 따라간다. 캔버스를 루트에 두어 몸의 좌우 반전과 기울기를 막대에 적용하지 않는다.
[DefaultExecutionOrder(110)]
public sealed class HeavyFencerHudAnchor : MonoBehaviour
{
    [SerializeField] private FencerRig rig;
    [SerializeField] private RectTransform hp;
    [SerializeField] private RectTransform shield;

    private Vector3 hpRest, shieldRest;

    private void Awake()
    {
        hpRest = hp.localPosition;
        shieldRest = shield.localPosition;
    }

    private void LateUpdate()
    {
        Vector3 coreOffset = rig.CoreWorld - rig.CoreRestWorld;
        hp.position = transform.TransformPoint(hpRest) + coreOffset;
        shield.position = transform.TransformPoint(shieldRest) + coreOffset;
    }
}
