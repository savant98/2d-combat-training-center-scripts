using TMPro;
using UnityEngine;

/// <summary>점검표에서 외형만 복제한다. 로비의 잠금, 선택, 카메라 동작은 가져오지 않는다.</summary>
public sealed class MissionChecklistView : MonoBehaviour
{
    private Transform model, left, right, iris, scan;
    private TMP_Text status;
    private readonly Renderer[] lamps = new Renderer[3];
    private readonly Transform[] lines = new Transform[2];
    private MaterialPropertyBlock lightProperties;
    private float start, checkedAt;
    private int marks;
    private static readonly int Emission = Shader.PropertyToID("_EmissionColor");
    private static readonly int Intensity = Shader.PropertyToID("_Intensity");

    private void Awake()
    {
        lightProperties = new MaterialPropertyBlock();
        model = Instantiate(ExpeditionArtSO.Shared.checklist, transform, false);
        model.localScale = Vector3.one * .78f;
        var body = model.Find("Housing");
        body.Find("Title").GetComponent<TMP_Text>().text = "추가 임무";
        body.Find("Subtitle").GetComponent<TMP_Text>().text = "EXTRA MISSION";
        left = body.Find("GearL");
        right = body.Find("GearR");
        iris = model.Find("Console/Lens/Iris");
        scan = body.Find("ScanBar");
        for (int i = 0; i < lamps.Length; i++)
            lamps[i] = body.Find("Lamp"+i).GetComponentInChildren<Renderer>();
        for (int i = 0; i < lines.Length; i++)
        {
            var row = new GameObject("Check"+i).transform;
            row.SetParent(body, false);
            row.localPosition = Vector3.down * (.4f + .46f*i);
            var ink = new Color32(36,154,255,255);
            RecoveryPadView.Strip(row,"Bar",i == 0 ? -.1f : -.21f,0,i == 0 ? 2.375f : 2.16f,.05f,-26,ink);
            RecoveryPadView.Strip(row,"Tick",1.56f,-.04f,.13f,.04f,-25,ink,-48);
            RecoveryPadView.Strip(row,"Tick",1.66f,0,.22f,.04f,-25,ink,54);
            row.gameObject.SetActive(false);
            lines[i] = row;
        }
        status = RecoveryPadView.Caption(transform,"방 정리",372f/80f).GetComponentInChildren<TMP_Text>();
        start = Time.time;
        Update();
    }

    public void Mark(bool complete)
    {
        status.text = complete ? "메달 획득" : "추가 교전";
        scan.gameObject.SetActive(false);
        marks = complete ? 2 : 1;
        checkedAt = Time.time;
        for (int i = 0; i < marks; i++) lines[i].gameObject.SetActive(true);
    }

    private void Update()
    {
        float t = Time.time - start;
        model.localPosition = Vector3.up * (2.025f + .829f * Mathf.Pow(1f - Mathf.Clamp01(t/.7f),2));
        left.localRotation = Quaternion.Euler(0,0,-t*360/7);
        right.localRotation = Quaternion.Euler(0,0,15+t*360/7);
        iris.localRotation = Quaternion.Euler(0,0,-t*120);
        scan.localPosition = Vector3.up * (.5f - Mathf.Repeat(t/4,1)*1.775f);
        for (int i = 0; i < lamps.Length; i++)
        {
            lightProperties.SetColor(Emission, marks == 2 ? new Color32(103,172,187,255) : new Color32(36,154,255,255));
            lightProperties.SetFloat(Intensity,1.8f+.9f*Mathf.Cos((t-.35f*i)*Mathf.PI*2/2.1f));
            lamps[i].SetPropertyBlock(lightProperties);
        }
        if (marks > 0)
            lines[marks-1].localScale = new Vector3(Mathf.Clamp01((Time.time-checkedAt)/.3f),1,1);
    }
}
