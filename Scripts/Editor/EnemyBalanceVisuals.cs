#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>원본 Enemy 미리보기와 패턴 의미를 나타내는 편집기 전용 아이콘을 관리한다.</summary>
public static class EnemyBalanceVisuals
{
    private const int Size = 64;
    private static readonly Dictionary<string, Texture2D> patternIcons = new Dictionary<string, Texture2D>();
    private static readonly Dictionary<int, Sprite> fallbackSprites = new Dictionary<int, Sprite>();

    public static Texture2D GetEnemyPreview(EnemyController prefab)
    {
        if (prefab == null) return null;
        // Unity의 에셋 미리보기 캐시를 사용하며 원본 Prefab과 Material은 변경하지 않는다.
        var preview = AssetPreview.GetAssetPreview(prefab.gameObject);
        if (preview != null) return preview;
        int id = prefab.GetInstanceID();
        if (!fallbackSprites.TryGetValue(id, out var sprite))
        {
            float largestArea = 0;
            foreach (var renderer in prefab.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (renderer.sprite == null || !renderer.enabled || renderer.color.a < .01f) continue;
                Vector2 size = renderer.sprite.bounds.size;
                Vector3 scale = renderer.transform.lossyScale;
                float area = Mathf.Abs(size.x * size.y * scale.x * scale.y);
                if (area <= largestArea) continue;
                largestArea = area;
                sprite = renderer.sprite;
            }
            fallbackSprites[id] = sprite;
        }
        if (sprite == null) return null;
        return AssetPreview.GetAssetPreview(sprite) ?? AssetPreview.GetMiniThumbnail(sprite);
    }

    public static bool IsLoadingPreview(EnemyController prefab)
        => prefab != null && AssetPreview.IsLoadingAssetPreview(prefab.gameObject.GetInstanceID());

    public static Texture2D GetPatternIcon(AiAbility ability)
    {
        if (ability == null) return null;
        string key = ability.GetType().Name + "/" + ability.AbilityKey + "/" + (ability.Data != null ? ability.Data.name : string.Empty);
        if (patternIcons.TryGetValue(key, out var cached) && cached != null) return cached;
        uint hash = Hash(key);
        var color = Color.HSVToRGB((hash % 360) / 360f, .44f, .98f);
        var canvas = new IconCanvas();
        string kind = key.ToLowerInvariant();
        canvas.Circle(new Vector2(32, 33), 26f, 1.25f, new Color(color.r, color.g, color.b, .20f));

        // Pioneer: 드릴 분출은 충격파, 슬래그 포격은 폭탄, 땅속 습격은 땅파기, 드릴 찌르기는 드릴 발사 그림을 쓴다(돌진은 기본 돌진 그림).
        // Fencer: 2연타는 'slash'보다, 빠르게 근접·돌진 찌르기·백스텝·간 보기는 일반 돌진·순간이동 판정보다 먼저 본다.
        // HeavyFencer 2연타(cleave)도 같은 2연타 그림을 쓴다.
        // Pursuer(추적자): 톱날 찌르기는 톱날 원반, 천장 낙하는 천장선·아래 화살·턱, 광폭 재덮치기는 두 번 꺾인 돌진선·턱,
        // 잡기 돌진은 표적을 무는 두 턱, 나머지(추격)는 세로 눈과 앞으로 겹친 꺾쇠 그림이다(돌진 찌르기 'lunge'보다 먼저 본다).
        if (kind.Contains("pursuer"))
        {
            if (kind.Contains("sawstab")) DrawPursuerSawStab(canvas, color);
            else if (kind.Contains("ceilingdrop")) DrawPursuerCeilingDrop(canvas, color);
            else if (kind.Contains("repounce")) DrawPursuerRepounce(canvas, color);
            else if (kind.Contains("lunge")) DrawPursuerCatch(canvas, color);
            else DrawPursuerHunt(canvas, color);
        }
        else if (kind.Contains("slashcombo") || kind.Contains("cleave")) DrawSlashCombo(canvas, color);
        else if (kind.Contains("dashin")) DrawDashIn(canvas, color);
        // HeavyFencer 도약 내려꽂기(plunge)는 이름에 'lunge'가 들어 있어 돌진 찌르기보다 먼저 본다.
        else if (kind.Contains("plunge")) DrawLeapSlam(canvas, color);
        else if (kind.Contains("lunge")) DrawLunge(canvas, color);
        else if (kind.Contains("backstep")) DrawBackstep(canvas, color);
        else if (kind.Contains("stalk")) DrawStalk(canvas, color);
        else if (kind.Contains("eruption")) DrawWave(canvas, color);
        else if (kind.Contains("mortar") || kind.Contains("barrage")) DrawBomb(canvas, color);
        else if (kind.Contains("breach")) DrawBurrow(canvas, color);
        // BurrowWheel(굴착 휠): 타입 이름에 'burrow'가 들어 있어 땅파기 외 패턴(순찰·칼날 돌진·도약 강습)을 먼저 가린다.
        else if (kind.Contains("burrowwheel") && !kind.Contains("burrowwheelburrow"))
        {
            if (kind.Contains("leap")) DrawLeapSlam(canvas, color);
            else if (kind.Contains("charge")) DrawDash(canvas, color, false);
            else DrawOrbit(canvas, color, false);
        }
        // Driller: 땅파기는 'jump'·'patrol'보다, 드릴 발사는 'shot'보다 먼저 판정한다.
        else if (kind.Contains("burrow")) DrawBurrow(canvas, color);
        else if (kind.Contains("drillshot") || kind.Contains("drillthrust")) DrawDrillShot(canvas, color);
        else if (kind.Contains("minepreparation"))
        {
            DrawJump(canvas, color);
            canvas.Disc(new Vector2(32, 17), 3, color);
        }
        else if (kind.Contains("mine")) DrawMine(canvas, color);
        else if (kind.Contains("blackhole")) DrawOrbit(canvas, color, true);
        else if (kind.Contains("trilaser")) DrawTriLaser(canvas, color);
        // ClawCrane(집게 크레인): 스크랩 투하는 Bomber 폭탄 투하와 같은 폭탄 그림, 진자 휘두르기는 근접 그림.
        else if (kind.Contains("cubebomb") || kind.Contains("bomb") || kind.Contains("clawcrane.scrap")) DrawBomb(canvas, color);
        else if (kind.Contains("clawcrane.swing")) DrawMelee(canvas, color);
        else if (kind.Contains("cubebounce") || kind.Contains("bounce")) DrawBounce(canvas, color);
        else if (kind.Contains("shockwave") || kind.Contains("groundwave") || kind.Contains("centralarea")) DrawWave(canvas, color);
        else if (kind.Contains("leapslam")) DrawLeapSlam(canvas, color);
        else if (kind.Contains("slam") || kind.Contains("downattack")) DrawSlam(canvas, color);
        else if (kind.Contains("laser")) DrawLaser(canvas, color, kind.Contains("rain") || kind.Contains("storm"));
        else if (kind.Contains("teleport") || kind.Contains("backjump") || kind.Contains("reposition")) DrawTeleport(canvas, color);
        else if (kind.Contains("jump") || kind.Contains("parabolic")) DrawJump(canvas, color);
        else if (kind.Contains("melee") || kind.Contains("slash") || kind.Contains("grab")) DrawMelee(canvas, color);
        else if (kind.Contains("patrol") || kind.Contains("hover") || kind.Contains("spin")) DrawOrbit(canvas, color, false);
        else if (kind.Contains("shoot") || kind.Contains("shot") || kind.Contains("missile") || kind.Contains("burst")) DrawShot(canvas, color);
        else DrawDash(canvas, color, kind.Contains("zigzag"));

        // 같은 동작 계열도 키별 색과 작은 표식으로 구별한다. 텍스트 이름은 카드에서 함께 표시한다.
        for (int i = 0; i < 4; i++)
            canvas.Disc(new Vector2(23 + i * 6, 5), (hash & (1u << i)) != 0 ? 1.6f : .65f, color);
        var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
        {
            name = "EnemyPatternIcon_" + ability.AbilityKey,
            hideFlags = HideFlags.HideAndDontSave,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        texture.SetPixels(canvas.Pixels);
        texture.Apply(false, true);
        patternIcons[key] = texture;
        return texture;
    }

    public static void Clear()
    {
        foreach (var texture in patternIcons.Values)
            if (texture != null) Object.DestroyImmediate(texture);
        patternIcons.Clear();
        fallbackSprites.Clear();
        // AssetPreview가 반환한 텍스처는 Unity 소유이므로 삭제하지 않는다.
    }

    private static uint Hash(string key)
    {
        uint result = 2166136261;
        foreach (char character in key) result = (result ^ character) * 16777619;
        return result;
    }

    private static void Arrow(IconCanvas c, Vector2 from, Vector2 to, Color color, float width = 3f)
    {
        c.Line(from, to, width, color);
        Vector2 back = (from - to).normalized * 8f;
        Vector2 side = new Vector2(-back.y, back.x) * .6f;
        c.Line(to, to + back + side, width, color);
        c.Line(to, to + back - side, width, color);
    }

    private static void DrawDash(IconCanvas c, Color color, bool zigzag)
    {
        if (zigzag)
        {
            c.Line(new Vector2(12, 23), new Vector2(28, 42), 3f, color);
            c.Line(new Vector2(28, 42), new Vector2(34, 24), 3f, color);
            Arrow(c, new Vector2(34, 24), new Vector2(52, 43), color);
        }
        else
        {
            Arrow(c, new Vector2(17, 33), new Vector2(51, 33), color, 4f);
            c.Line(new Vector2(11, 24), new Vector2(25, 24), 2f, color);
            c.Line(new Vector2(11, 42), new Vector2(25, 42), 2f, color);
        }
    }

    private static void DrawLaser(IconCanvas c, Color color, bool multiple)
    {
        for (int n = multiple ? -1 : 0; n <= (multiple ? 1 : 0); n++)
        {
            float x = 32 + n * 13;
            c.Line(new Vector2(x, 15), new Vector2(x, 49), 7f, new Color(color.r, color.g, color.b, .22f));
            c.Line(new Vector2(x, 15), new Vector2(x, 49), 2.5f, color);
            c.Line(new Vector2(x - 4, 49), new Vector2(x + 4, 49), 2f, color);
        }
    }

    private static void DrawBomb(IconCanvas c, Color color)
    {
        c.Circle(new Vector2(30, 28), 13, 3f, color);
        c.Line(new Vector2(35, 40), new Vector2(42, 48), 3f, color);
        c.Line(new Vector2(39, 53), new Vector2(44, 50), 2f, color);
        c.Line(new Vector2(46, 47), new Vector2(51, 47), 2f, color);
        c.Line(new Vector2(44, 53), new Vector2(47, 57), 2f, color);
        c.Line(new Vector2(23, 34), new Vector2(21, 28), 2f, Color.white);
    }

    private static void DrawMine(IconCanvas c, Color color)
    {
        c.Line(new Vector2(12, 19), new Vector2(52, 19), 2f, color);
        c.Arc(new Vector2(32, 20), 14, 0, 180, 3f, color);
        c.Line(new Vector2(32, 34), new Vector2(32, 43), 3f, color);
        c.Line(new Vector2(16, 31), new Vector2(11, 36), 2f, color);
        c.Line(new Vector2(48, 31), new Vector2(53, 36), 2f, color);
        c.Disc(new Vector2(32, 49), 2f, color);
    }

    private static void DrawWave(IconCanvas c, Color color)
    {
        c.Line(new Vector2(11, 18), new Vector2(53, 18), 2f, color);
        c.Arc(new Vector2(32, 18), 9, 0, 180, 2.5f, color);
        c.Arc(new Vector2(32, 18), 18, 0, 180, 2.5f, color);
        c.Arc(new Vector2(32, 18), 27, 20, 160, 2.5f, color);
    }

    private static void DrawBounce(IconCanvas c, Color color)
    {
        c.Line(new Vector2(10, 16), new Vector2(54, 16), 2f, color);
        c.Arc(new Vector2(23, 18), 11, 15, 165, 2.5f, color);
        c.Arc(new Vector2(44, 18), 9, 15, 165, 2.5f, color);
        c.Box(new Rect(16, 39, 14, 14), 2.5f, color);
        c.Line(new Vector2(27, 35), new Vector2(33, 29), 2f, color);
    }

    private static void DrawSlam(IconCanvas c, Color color)
    {
        Arrow(c, new Vector2(32, 51), new Vector2(32, 24), color, 4f);
        c.Line(new Vector2(13, 16), new Vector2(51, 16), 3f, color);
        c.Line(new Vector2(17, 24), new Vector2(12, 29), 2f, color);
        c.Line(new Vector2(47, 24), new Vector2(52, 29), 2f, color);
    }

    // 화면 밖으로 솟았다가 넓은 사각 범위 한가운데로 내려찍는다.
    private static void DrawLeapSlam(IconCanvas c, Color color)
    {
        c.Box(new Rect(11, 14, 42, 26), 2f, new Color(color.r, color.g, color.b, .55f));
        Arrow(c, new Vector2(20, 30), new Vector2(20, 55), color, 2.5f);
        Arrow(c, new Vector2(40, 57), new Vector2(40, 22), color, 4f);
        c.Line(new Vector2(31, 15), new Vector2(26, 20), 2f, color);
        c.Line(new Vector2(49, 15), new Vector2(54, 20), 2f, color);
    }

    private static void DrawJump(IconCanvas c, Color color)
    {
        c.Arc(new Vector2(32, 22), 19, 10, 170, 3f, color);
        Arrow(c, new Vector2(48, 35), new Vector2(51, 23), color, 2.5f);
        c.Line(new Vector2(10, 16), new Vector2(23, 16), 2f, color);
        c.Line(new Vector2(44, 16), new Vector2(55, 16), 2f, color);
    }

    private static void DrawTeleport(IconCanvas c, Color color)
    {
        c.Arc(new Vector2(18, 33), 17, 100, 260, 3f, color);
        c.Arc(new Vector2(46, 33), 17, -80, 80, 3f, color);
        Arrow(c, new Vector2(22, 33), new Vector2(44, 33), color, 2.5f);
        c.Line(new Vector2(31, 47), new Vector2(33, 51), 2f, color);
    }

    private static void DrawTriLaser(IconCanvas c, Color color)
    {
        var center = new Vector2(14, 32);
        for (int i = -1; i <= 1; i++)
        {
            float a = i * Mathf.PI / 6f;
            var direction = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            c.Line(center + direction * 5f, center + direction * 40f, 2.5f, color);
        }
        c.Disc(center, 3f, color);
    }

    private static void DrawMelee(IconCanvas c, Color color)
    {
        c.Line(new Vector2(18, 18), new Vector2(45, 48), 5f, color);
        c.Line(new Vector2(15, 28), new Vector2(29, 15), 3f, color);
        c.Line(new Vector2(43, 47), new Vector2(51, 51), 3f, color);
        c.Arc(new Vector2(24, 35), 25, -30, 70, 2f, new Color(color.r, color.g, color.b, .5f));
    }

    private static void DrawOrbit(IconCanvas c, Color color, bool blackHole)
    {
        c.Arc(new Vector2(32, 33), 19, 30, 325, 3f, color);
        Arrow(c, new Vector2(45, 48), new Vector2(49, 42), color, 2f);
        if (blackHole)
        {
            c.Circle(new Vector2(32, 33), 10, 2.5f, color);
            c.Disc(new Vector2(32, 33), 4, color);
        }
        else c.Box(new Rect(26, 27, 12, 12), 2f, color);
    }

    // 바닥 아래로 이동한 뒤 드릴이 위를 향해 땅을 뚫고 솟는다.
    private static void DrawBurrow(IconCanvas c, Color color)
    {
        var faint = new Color(color.r, color.g, color.b, .55f);
        c.Line(new Vector2(9, 28), new Vector2(55, 28), 2.5f, color);
        for (int i = 0; i < 3; i++) c.Disc(new Vector2(12 + i * 6, 19), 1.4f, faint);
        Arrow(c, new Vector2(30, 19), new Vector2(41, 19), faint, 2f);
        c.Line(new Vector2(38, 30), new Vector2(45, 45), 3f, color);
        c.Line(new Vector2(52, 30), new Vector2(45, 45), 3f, color);
        c.Line(new Vector2(40, 34), new Vector2(49, 37), 1.6f, color);
        c.Line(new Vector2(42, 39), new Vector2(48, 41), 1.6f, color);
        Arrow(c, new Vector2(45, 48), new Vector2(45, 58), color, 2.5f);
    }

    // 누운 몸에서 마디 팔이 뻗어 드릴을 정면으로 쏜다.
    private static void DrawDrillShot(IconCanvas c, Color color)
    {
        c.Box(new Rect(8, 24, 11, 18), 2f, color);
        c.Box(new Rect(19, 28, 8, 10), 1.6f, color);
        c.Box(new Rect(27, 29.5f, 7, 7), 1.6f, color);
        c.Box(new Rect(34, 31, 6, 4), 1.6f, color);
        c.Line(new Vector2(41, 26), new Vector2(56, 33), 3f, color);
        c.Line(new Vector2(41, 40), new Vector2(56, 33), 3f, color);
        c.Line(new Vector2(41, 26), new Vector2(41, 40), 2.5f, color);
        c.Line(new Vector2(45, 29), new Vector2(47, 36), 1.4f, color);
        c.Line(new Vector2(49, 30.5f), new Vector2(51, 35.5f), 1.4f, color);
    }

    // 칼끝을 앞(오른쪽 위)으로 겨눈 검과, 그 아래 앞뒤로 오가는 스텝 화살표(거리를 두고 간을 본다).
    private static void DrawStalk(IconCanvas c, Color color)
    {
        var faint = new Color(color.r, color.g, color.b, .6f);
        c.Line(new Vector2(20, 30), new Vector2(46, 50), 4f, color);
        c.Line(new Vector2(15, 38), new Vector2(25, 23), 3f, color);
        c.Line(new Vector2(20, 30), new Vector2(13, 25), 3f, color);
        Arrow(c, new Vector2(29, 13), new Vector2(13, 13), faint, 2.5f);
        Arrow(c, new Vector2(35, 13), new Vector2(51, 13), faint, 2.5f);
    }

    // 위에서 앞으로 내려베는 큰 호와, 이어서 아래에서 위로 올려베는 작은 호(두 번 벤다).
    private static void DrawSlashCombo(IconCanvas c, Color color)
    {
        var faint = new Color(color.r, color.g, color.b, .6f);
        c.Arc(new Vector2(28, 30), 22, -25, 120, 3f, color);
        c.Arc(new Vector2(34, 30), 13, -60, 75, 2.5f, faint);
        c.Line(new Vector2(24, 26), new Vector2(46, 14), 4f, color);
        c.Line(new Vector2(22, 20), new Vector2(27, 31), 3f, color);
        c.Disc(new Vector2(52, 48), 2.6f, color);
        c.Disc(new Vector2(52, 39), 2.6f, color);
    }

    // 칼끝을 정면으로 눕힌 검과 뒤쪽 속도선(멀리서 돌진해 찌른다).
    private static void DrawLunge(IconCanvas c, Color color)
    {
        var faint = new Color(color.r, color.g, color.b, .55f);
        c.Line(new Vector2(22, 33), new Vector2(54, 33), 4f, color);
        c.Line(new Vector2(22, 24), new Vector2(22, 42), 3f, color);
        c.Line(new Vector2(22, 33), new Vector2(15, 33), 3f, color);
        c.Line(new Vector2(54, 33), new Vector2(47, 38), 2.5f, color);
        c.Line(new Vector2(54, 33), new Vector2(47, 28), 2.5f, color);
        c.Line(new Vector2(5, 23), new Vector2(16, 23), 2f, faint);
        c.Line(new Vector2(3, 43), new Vector2(14, 43), 2f, faint);
        c.Line(new Vector2(7, 33), new Vector2(12, 33), 2f, faint);
    }

    // 앞 위로 겨눈 광선검과 앞으로 겹친 화살 머리 두 개(빠르게 파고든다). 눕힌 검(돌진 찌르기)·뒤 화살표(백스텝)와 구별된다.
    private static void DrawDashIn(IconCanvas c, Color color)
    {
        var faint = new Color(color.r, color.g, color.b, .55f);
        c.Line(new Vector2(13, 22), new Vector2(38, 40), 4f, color);
        c.Line(new Vector2(8, 18.5f), new Vector2(13, 22), 5f, color);
        for (int i = 0; i < 2; i++)
        {
            float x = 36 + i * 9;
            var tone = i == 0 ? faint : color;
            c.Line(new Vector2(x, 27), new Vector2(x + 8, 18), 3f, tone);
            c.Line(new Vector2(x + 8, 18), new Vector2(x, 9), 3f, tone);
        }
    }

    // 앞으로 겨눈 검과 뒤로 향한 화살표, 앞쪽으로 뿜는 역추진(붙으면 빠르게 물러난다).
    private static void DrawBackstep(IconCanvas c, Color color)
    {
        var faint = new Color(color.r, color.g, color.b, .55f);
        c.Line(new Vector2(30, 40), new Vector2(52, 47), 3.5f, color);
        c.Line(new Vector2(27, 46), new Vector2(33, 34), 2.5f, color);
        Arrow(c, new Vector2(36, 19), new Vector2(9, 19), color, 3.5f);
        for (int i = 0; i < 3; i++) c.Disc(new Vector2(42 + i * 5, 17 + (i % 2) * 4), 1.7f, faint);
    }

    // 추적자 추격: 세로로 긴 렌즈형 눈(가운데 슬릿 눈동자)과 앞으로 겹친 꺾쇠 세 개(멈추지 않고 쫓아온다).
    private static void DrawPursuerHunt(IconCanvas c, Color color)
    {
        var faint = new Color(color.r, color.g, color.b, .6f);
        c.Arc(new Vector2(36.4f, 33), 19.4f, 138, 222, 2.5f, color);
        c.Arc(new Vector2(7.6f, 33), 19.4f, -42, 42, 2.5f, color);
        c.Line(new Vector2(22, 27), new Vector2(22, 39), 3f, color);
        for (int i = 0; i < 3; i++)
        {
            float x = 36 + i * 7;
            var tone = i == 0 ? faint : color;
            c.Line(new Vector2(x, 41), new Vector2(x + 6, 33), 3f, tone);
            c.Line(new Vector2(x + 6, 33), new Vector2(x, 25), 3f, tone);
        }
    }

    // 추적자 잡기 돌진: 표적을 위아래에서 무는 두 턱(끝이 안으로 굽은 갈고리·뒤쪽 경첩)과 뒤쪽 속도선(달려들어 붙잡는다).
    private static void DrawPursuerCatch(IconCanvas c, Color color)
    {
        var faint = new Color(color.r, color.g, color.b, .55f);
        c.Arc(new Vector2(40, 33), 13, 35, 160, 4f, color);
        c.Arc(new Vector2(40, 33), 13, 200, 325, 4f, color);
        c.Line(new Vector2(50.6f, 40.5f), new Vector2(47.5f, 36.5f), 3f, color);
        c.Line(new Vector2(50.6f, 25.5f), new Vector2(47.5f, 29.5f), 3f, color);
        c.Disc(new Vector2(26.5f, 33), 2.6f, color);
        c.Disc(new Vector2(42, 33), 4.5f, color);
        c.Line(new Vector2(6, 33), new Vector2(20, 33), 3f, faint);
        c.Line(new Vector2(9, 41), new Vector2(19, 41), 2f, faint);
        c.Line(new Vector2(9, 25), new Vector2(19, 25), 2f, faint);
    }

    // 추적자 톱날 찌르기: 톱니가 달린 톱날 원반(가운데 축)과 앞으로 뻗는 찌름선 세 개(앞다리 톱날로 정면을 연달아 찌른다).
    private static void DrawPursuerSawStab(IconCanvas c, Color color)
    {
        var faint = new Color(color.r, color.g, color.b, .6f);
        var hub = new Vector2(20, 33);
        c.Circle(hub, 10, 3f, color);
        for (int i = 0; i < 8; i++)
        {
            float angle = (i * 45f + 10f) * Mathf.Deg2Rad;
            var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            var side = new Vector2(-dir.y, dir.x);
            c.Line(hub + dir * 10 + side * 3f, hub + dir * 14.5f, 2.4f, color);
        }
        c.Disc(hub, 3f, color);
        c.Line(new Vector2(37, 33), new Vector2(58, 33), 3f, color);
        c.Line(new Vector2(58, 33), new Vector2(53, 37), 2.5f, color);
        c.Line(new Vector2(58, 33), new Vector2(53, 29), 2.5f, color);
        c.Line(new Vector2(37, 43), new Vector2(53, 40), 2.2f, faint);
        c.Line(new Vector2(37, 23), new Vector2(53, 26), 2.2f, faint);
    }

    // 추적자 천장 낙하: 위쪽 천장선(빗금)과 아래로 떨어지는 화살, 아래쪽에서 벌린 두 턱(천장에서 떨어져 덮친다).
    private static void DrawPursuerCeilingDrop(IconCanvas c, Color color)
    {
        var faint = new Color(color.r, color.g, color.b, .55f);
        c.Line(new Vector2(8, 55), new Vector2(56, 55), 3f, color);
        for (int i = 0; i < 5; i++) c.Line(new Vector2(12 + i * 10, 55), new Vector2(8 + i * 10, 60), 1.8f, faint);
        Arrow(c, new Vector2(32, 51), new Vector2(32, 36), color, 3.5f);
        var jaw = new Vector2(32, 24);
        c.Arc(jaw, 11, 115, 245, 3.5f, color);
        c.Arc(jaw, 11, -65, 65, 3.5f, color);
        c.Line(new Vector2(27.4f, 14.1f), new Vector2(30f, 17.5f), 2.5f, color);
        c.Line(new Vector2(36.6f, 14.1f), new Vector2(34f, 17.5f), 2.5f, color);
    }

    // 추적자 광폭 재덮치기: 두 번 꺾인 돌진선(빗나간 뒤 방향을 틀어 다시 덮친다)과 끝에서 무는 두 턱.
    private static void DrawPursuerRepounce(IconCanvas c, Color color)
    {
        var faint = new Color(color.r, color.g, color.b, .55f);
        c.Line(new Vector2(5, 18), new Vector2(17, 46), 3f, faint);
        c.Line(new Vector2(17, 46), new Vector2(27, 18), 3f, color);
        c.Line(new Vector2(27, 18), new Vector2(37, 33), 3f, color);
        var jaw = new Vector2(46, 33);
        c.Arc(jaw, 10, 35, 160, 3.5f, color);
        c.Arc(jaw, 10, 200, 325, 3.5f, color);
        c.Line(new Vector2(54.2f, 38.7f), new Vector2(51.5f, 35.5f), 2.5f, color);
        c.Line(new Vector2(54.2f, 27.3f), new Vector2(51.5f, 30.5f), 2.5f, color);
        c.Disc(new Vector2(47.5f, 33), 3.5f, color);
    }

    private static void DrawShot(IconCanvas c, Color color)
    {
        c.Disc(new Vector2(17, 33), 4, color);
        for (int i = -1; i <= 1; i++)
        {
            var end = new Vector2(48, 33 + i * 16);
            c.Line(new Vector2(25, 33 + i * 3), end - new Vector2(5, 0), 2.5f, color);
            c.Disc(end, 3f, color);
        }
    }

    private sealed class IconCanvas
    {
        public readonly Color[] Pixels = new Color[Size * Size];

        public void Line(Vector2 from, Vector2 to, float width, Color color)
        {
            float radius = width * .5f;
            Vector2 span = to - from;
            float length = span.sqrMagnitude;
            Paint(Mathf.Min(from.x, to.x) - radius - 1, Mathf.Min(from.y, to.y) - radius - 1,
                Mathf.Max(from.x, to.x) + radius + 1, Mathf.Max(from.y, to.y) + radius + 1,
                p => Vector2.Distance(p, from + span * (length > 0 ? Mathf.Clamp01(Vector2.Dot(p - from, span) / length) : 0)), radius, color);
        }

        public void Disc(Vector2 center, float radius, Color color)
            => Paint(center.x - radius - 1, center.y - radius - 1, center.x + radius + 1, center.y + radius + 1,
                p => Vector2.Distance(p, center), radius, color);

        public void Circle(Vector2 center, float radius, float width, Color color)
            => Paint(center.x - radius - width, center.y - radius - width, center.x + radius + width, center.y + radius + width,
                p => Mathf.Abs(Vector2.Distance(p, center) - radius), width * .5f, color);

        public void Arc(Vector2 center, float radius, float from, float to, float width, Color color)
        {
            int steps = Mathf.CeilToInt(Mathf.Abs(to - from) / 9f);
            Vector2 previous = center + Direction(from) * radius;
            for (int i = 1; i <= steps; i++)
            {
                Vector2 next = center + Direction(Mathf.Lerp(from, to, i / (float)steps)) * radius;
                Line(previous, next, width, color);
                previous = next;
            }
        }

        public void Box(Rect rect, float width, Color color)
        {
            Line(new Vector2(rect.xMin, rect.yMin), new Vector2(rect.xMax, rect.yMin), width, color);
            Line(new Vector2(rect.xMax, rect.yMin), new Vector2(rect.xMax, rect.yMax), width, color);
            Line(new Vector2(rect.xMax, rect.yMax), new Vector2(rect.xMin, rect.yMax), width, color);
            Line(new Vector2(rect.xMin, rect.yMax), new Vector2(rect.xMin, rect.yMin), width, color);
        }

        private static Vector2 Direction(float degrees)
            => new Vector2(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad));

        private void Paint(float minX, float minY, float maxX, float maxY, System.Func<Vector2, float> distance, float radius, Color color)
        {
            for (int y = Mathf.Max(0, Mathf.FloorToInt(minY)); y <= Mathf.Min(Size - 1, Mathf.CeilToInt(maxY)); y++)
                for (int x = Mathf.Max(0, Mathf.FloorToInt(minX)); x <= Mathf.Min(Size - 1, Mathf.CeilToInt(maxX)); x++)
                {
                    float alpha = Mathf.Clamp01(radius + .75f - distance(new Vector2(x + .5f, y + .5f))) * color.a;
                    if (alpha <= 0) continue;
                    int index = y * Size + x;
                    Color old = Pixels[index];
                    float combined = alpha + old.a * (1 - alpha);
                    Pixels[index] = new Color((color.r * alpha + old.r * old.a * (1 - alpha)) / combined,
                        (color.g * alpha + old.g * old.a * (1 - alpha)) / combined,
                        (color.b * alpha + old.b * old.a * (1 - alpha)) / combined, combined);
                }
        }
    }
}
#endif
