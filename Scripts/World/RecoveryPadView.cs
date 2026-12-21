using TMPro;
using UnityEngine;

/// <summary>방 이동의 판정과 도착점에는 관여하지 않는 공용 회수 발판.</summary>
public sealed class RecoveryPadView : MonoBehaviour
{
    private static readonly Color Blue = new Color32(41, 159, 255, 255);
    private static readonly Color Green = new Color32(66, 247, 152, 255);
    private static Sprite pixel;
    private Transform shuttle, iris;
    private SpriteRenderer beam, ring;
    private readonly SpriteRenderer[] arrows = new SpriteRenderer[3];
    private readonly SpriteRenderer[] sparks = new SpriteRenderer[20];
    private readonly SpriteRenderer[] columns = new SpriteRenderer[6];
    private Color lamp, core;
    private bool entry, focused;
    private SpriteRenderer sign;
    private float charging = -1;
    private float start, height;

    internal static RecoveryPadView Create(Transform root, Vector3 floor, bool entry, bool secret = false)
    {
        var view = new GameObject("RecoveryPad").AddComponent<RecoveryPadView>();
        view.transform.SetParent(root, false);
        view.transform.localPosition = floor;
        view.Build(ExpeditionArtSO.Shared, entry, secret);
        return view;
    }

    internal void Focus(bool value)
    {
        focused = value;
        sign.color = value ? new Color32(143,244,255,255) : new Color32(56,123,149,255);
    }

    internal void Charge() => charging = Time.time;

    internal static SpriteRenderer Caption(Transform parent, string text, float y)
    {
        var frame = Strip(parent,"Caption",0,y,4.375f,.7f,-17,new Color32(56,123,149,255));
        Strip(frame.transform,"Inset",0,0,.989f,.93f,-16,new Color32(3,10,19,230));
        var title = Instantiate(ExpeditionArtSO.Shared.checklist.Find("Housing/Title"), frame.transform, false);
        title.localPosition = Vector3.zero;
        title.localScale = new Vector3(1f/4.375f,1f/.7f,1);
        var label = title.GetComponent<TMP_Text>();
        label.rectTransform.sizeDelta = new Vector2(4.2f,.6f);
        label.text = text;
        label.fontSize = 3.2f;
        label.color = new Color32(223,245,255,255);
        label.GetComponent<Renderer>().sortingOrder = -15;
        return frame;
    }

    internal static SpriteRenderer Layer(Transform owner, string name, Sprite sprite, float x, float y, int order, Color ink)
    {
        var r = new GameObject(name).AddComponent<SpriteRenderer>();
        r.transform.SetParent(owner, false);
        r.transform.localPosition = new Vector3(x, y);
        r.sprite = sprite;
        r.sortingLayerName = "Player";
        r.sortingOrder = order;
        r.color = ink;
        return r;
    }

    internal static SpriteRenderer Strip(Transform owner, string name, float x, float y, float w, float h, int order, Color ink, float angle = 0)
    {
        if (pixel == null)
            pixel = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.one * .5f, 1);
        var r = Layer(owner, name, pixel, x, y, order, ink);
        r.transform.localScale = new Vector3(w, h, 1);
        r.transform.localRotation = Quaternion.Euler(0, 0, angle);
        return r;
    }

    private void Build(ExpeditionArtSO art, bool enter, bool secret)
    {
        entry = enter;
        lamp = entry ? Blue : Green;
        core = entry ? new Color32(213, 242, 255, 255) : new Color32(213, 255, 235, 255);
        height = secret ? 150 : 164;
        sign = Caption(transform, secret ? (entry ? "히든 포탈" : "복귀 포탈") : (entry ? "자율 훈련장" : "로비로 복귀"),
            (secret ? 466f : 372f)/80f);
        // 시안의 기준선은 바닥, 위쪽이 +Y이며 80 단위가 한 칸이다.
        ring = Layer(transform,"FloorGlow",art.aura,0,9f/80,-41,lamp);
        beam = Layer(transform,"Projection",art.beam,0,148f/80,-40,lamp);
        Layer(transform,"Bracket",entry ? art.entryBase : art.returnBase,0,50f/80,-32,Color.white);
        shuttle = Layer(transform,"Slide",entry ? art.entrySlide : art.returnSlide,0,1,-31,Color.white).transform;
        var glow = Layer(transform,"Coil",art.aura,0,27f/80,-30,lamp);
        glow.transform.localScale = new Vector3(.59f,.52f,1);
        for (int i = 0; i < 2; i++)
        {
            int side = i == 0 ? -1 : 1;
            var led = Layer(shuttle,"Lamp",art.aura,side*1.35f,.06f,-30,lamp);
            led.transform.localScale = new Vector3(.21f,.61f,1);
            for (int j = 0; j < 3; j++)
            {
                float x = side * (j == 0 ? 86 : j == 1 ? 73 : 98) / 80f;
                float length = (j == 0 ? 183 : j == 1 ? 151 : 111) / 80f;
                columns[3*i+j] = Strip(transform,"Conduit",x,.35f+length*.5f,.03125f,length,-39,lamp);
            }
        }
        for (int i = 0; i < sparks.Length; i++)
            sparks[i] = Strip(transform,"Spark",(i*97%188-94)/80f,0,.0375f,(4+i%6)/80f,-38,lamp);
        if (secret)
            iris = Layer(transform,"Iris",entry ? art.entryIris : art.returnIris,0,height/80,-37,Color.white).transform;
        for (int i = 0; i < arrows.Length; i++)
        {
            arrows[i] = Layer(transform,"Direction",art.arrow,0,0,-36,lamp);
            arrows[i].flipY = !entry;
        }
        Update();
    }

    private void OnEnable()
    {
        start = Time.time;
        charging = -1;
        if (sign != null) Focus(false);
    }

    private void Update()
    {
        float t = Time.time - start;
        if (t <= .5f || shuttle.localPosition.y < 1)
            shuttle.localPosition = Vector3.up * (1f - .15f * Mathf.Pow(1f - Mathf.Clamp01(t/.45f),2));
        if (iris != null) iris.localRotation = Quaternion.Euler(0,0,-40*t);
        float flash = .5f - .5f * Mathf.Cos(t * Mathf.PI);
        float charge = charging < 0 ? 0 : Mathf.Sin(Mathf.PI*Mathf.Clamp01((Time.time-charging)/1.75f));
        float strength = (focused ? 1.38f : 1) + .8f*charge;
        beam.transform.localPosition = Vector3.up*((148f + charge*18)/80f);
        beam.color = lamp * strength;
        ring.color = lamp * (strength + flash*.3f);
        for (int i = 0; i < arrows.Length; i++)
        {
            float p = .5f - .5f * Mathf.Cos((t + .31f*i) * 2 * Mathf.PI / (focused ? .98f : 1.8f));
            var c = Color.Lerp(lamp,core,p);
            c.a = .68f + .32f*p;
            arrows[i].color = c * strength;
            float y = height + (entry ? 1 : -1) * (30 - i*22 + flash*14);
            arrows[i].transform.localPosition = Vector3.up * (y/80f);
        }
        for (int i = 0; i < columns.Length; i++)
        {
            var ink = lamp;
            ink.a = .49f + .18f*Mathf.Cos(t*5.236f + (entry ? -1 : 1)*(i%3));
            columns[i].color = ink;
        }
        for (int i = 0; i < sparks.Length; i++)
        {
            float p = Mathf.Repeat((t + i*.19f)/(1.1f+.29f*(i%5)),1);
            var pos = sparks[i].transform.localPosition;
            pos.y = (25f + 229*p)/80;
            sparks[i].transform.localPosition = pos;
            var ink = lamp;
            ink.a = .92f * Mathf.Min(p/.3f, (1-p)/.7f);
            sparks[i].color = ink;
        }
    }

    // 승강기 본체와 문 애니메이션은 기존 과정을 따른다.
    internal static void MarkAscent(FieldElevatorCar car, string destination)
    {
        var art = ExpeditionArtSO.Shared;
        Caption(car.transform, destination, 458f/80);
        for (int sign = -1; sign <= 1; sign += 2)
        {
            Strip(car.transform,"Guide",sign*183f/80,53f/80,.05f,.75f,-19,Blue);
            Strip(car.transform,"Guide",sign*185f/80,249f/80,.05f,.425f,-19,Blue);
            Strip(car.transform,"Trim",sign*209f/80,168f/80,.05f,.925f,-20,new Color32(178,186,194,255));
        }
        for (int i = 0; i < 2; i++)
            Layer(car.transform,"Up",art.arrow,0,(342-i*24)/80f,-18,Blue).transform.localScale = Vector3.one*1.1f;
    }
}
