using System.Text;

/// <summary>
/// 던전 UI(미니맵·목표 패널·현장 단말기) 글자 도우미(3차, 2026-11-24).
/// esamanru Medium SDF는 정적 아틀라스라 공백(U+0020) 글자가 없다(ASCII 나머지와 KS X 1001 한글 2,350자는 있음 — 2026-11-24 글꼴 에셋 확인).
/// 그래서 공백은 TMP 여백 태그 &lt;space=…em&gt;로 바꿔 넣는다(방 상태 띠·무장 카드·화상 표시와 같은 방식, richText 필요).
/// 실행 중 쓰는 한글·기호는 <see cref="Glyphs"/>에 모아 두고 생성 도구 Verify가 글꼴에 있는지 확인한다(가운뎃점·낫표·도형 기호는 글꼴에 없어 쓰지 않는다).
/// 4차(2026-11-25): 가운뎃점(·) 대신 마침표를 TMP 세로 이동 태그로 글자 가운데 높이에 올린 <see cref="MidDot"/>를 쓴다(글꼴에 없는 글자를 쓰지 않는 같은 원칙).
///   난이도 단계 이름(입문·하급·중급·상급·특급)·출구 문구 글자를 <see cref="Glyphs"/>에 더했다. ▲·▮ 같은 도형은 글자가 아니라 생성 Mesh로 그린다.
/// 5차(2026-11-25, DESIGN_V5 S8·S9): 방 클리어 문구 '잠금 해제!'(금·해·!)와 큰 지도 범례 '크레인 경로'·'크레인 고정'(크·로·정)의 글자를 더했다.
/// 7차(2026-11-26, DESIGN_V7 §1.4·§1.6): 현장 단말기 계기판형 정보 판('남은 피격'·'남은 시간'·'적 출현 x1.30'·'진행'·미확인 '?' — 은·적·x·진·행·?)과
///   지도 조작 바닥줄('[방향키/드래그] 이동  [휠] 확대/축소' — 축·소·휠·드·래·그)의 글자를 더했다(모두 esamanru 정적 글꼴에 있음 — 2026-11-26 글꼴 문자표 확인).
///   7차 V2로 범례 크레인 2칸은 지웠지만 크·로·정은 다른 문구가 쓸 수 있어 그대로 둔다. '×'·'▸'·'▲'는 글꼴에 없어 'x'·Mesh로 그린다.
/// 연구소(2026-11-30, optical-lab DESIGN §6): 큰 지도 범례 '샘플'·'서버'·'송신기'·'수신기'와 CCTV 머리줄 '서버 홀 CCTV'의 글자(샘·플·서·송·신·홀)를 더했다.
///   서버 HUD·경보·CCTV 화면 글자는 영문 대문자·숫자·':'·'/'·'-'·'x'만 쓴다. 매초 바뀌는 숫자는 <see cref="AppendNumber"/>·<see cref="AppendCountdown"/>로
///   StringBuilder에 직접 써서 TMP SetText(StringBuilder)로 넘긴다(int.ToString 할당 없음).
/// 연구소 2차(2026-12-01, DESIGN_V2 §6): 현장 단말기 서버 상황 위젯 안내 줄('모든 구역 제압 시 서버가 출구로 열림' — 모·든·압·열·림)의 글자를 더했다
///   (KS X 1001 한글 — esamanru 정적 글꼴에 있음, 2026-12-01 글꼴 문자표 확인). 1차 범례 '샘플' 글자(샘·플)는 칸을 지웠지만 다른 문구가 쓸 수 있어 그대로 둔다.
/// 연구소 3차(2026-12-01, DESIGN_V3 §6): 범례 '원격 콘솔', 원격 조종 화면 장치 이름('게틀링'·'레이저포'·'방어막 재생성'·'서버 회복')과
///   키 안내('조준'·'발사'·'종료'·'장치 전환'·'마우스'·'좌클릭'·'미할당'·대신 쓰는 낱말 '공격'·'무기 교체')의 글자(원·콘·솔·게·틀·링·저·류·탄·막·생·성·복·마·스·조·사·종·좌·릭·환·당·공·교·체 — 모두 KS X 1001 한글)를 더했다.
/// 연구소 7차(2026-12-02 사용자 — 전격 수류탄 방어 시설 삭제): 장치 이름 '전격 수류탄'을 지웠다. 그 이름에만 쓰던 류·탄은 다른 문구가 쓸 수 있어 그대로 둔다(크·로·정과 같은 원칙).
/// 연구소 9차(2026-12-03): 원격 조종 화면 장치 이름(IDungeonRemoteDefenseSource.RemoteDeviceLabel — '1층 게틀링'·'2층 레이저포')의 '층'을 더했다
///   (KS X 1001 한글 — esamanru 정적 글꼴에 있음, 2026-12-03 글꼴 문자표 확인). 상태 글자 '재장전'·'과열'(재·장·전·과·열)은 이미 있다.
///   '장치 전환'·'무기 교체' 안내는 지웠지만 환·교·체는 다른 문구가 쓸 수 있어 그대로 둔다.
/// 2026-12-04 사용자('서버실 상태는 숫자 대신 아이콘, 한국어로'·'원격 방어 시설은 CCTV 화면처럼'·'점프 키로 취소'): 서버 상태 판 낱말
///   ('서버실'·'방어막'·'본체'·'습격'·'구역'·'대기'·'다음 습격'·'습격 임박'·'습격 중'·'확보 완료'), CCTV 카메라 이름('CAM-01 서버실'), 키 안내('나가기'·대신 쓰는 낱말 '점프')의
///   글자 중 없던 나·박·보·본·습·임·프를 더했다(KS X 1001 한글 — esamanru 정적 글꼴에 있음, 2026-12-04 글꼴 문자표 확인).
///   서버 HUD·원격 서버 판에서는 숫자 표기(체력 값·m:ss·xN·n/m)를 쓰지 않는다(CCTV 시각·카메라 번호의 숫자만 남는다).
/// 폐광(2026-12-08 광차 P2 3단계): HUD 광차 판 낱말('화물 운송'·'미확인'·'대기'·'운행'·'탑승'·'정차'·'파괴'·'운송 완료')의 글자 중 없던
///   화·물·운·탑·승·차·파·괴를 더했다(KS X 1001 한글 — 생성 도구 Verify가 esamanru 정적 글꼴에 있는지 확인한다). 광차 판도 숫자를 쓰지 않는다.
/// </summary>
public static class DungeonUiText
{
    /// <summary>공백 한 칸의 폭(em).</summary>
    public const string SpaceTag = "<space=0.35em>";

    /// <summary>
    /// 가운뎃점 대용(4차): 마침표를 0.3em 올려 글자 가운데 높이에 둔다. 정적 글꼴에 U+00B7이 없어서다. 앞뒤 여백은 부르는 쪽이 붙인다(<see cref="AppendSeparator"/>).
    /// </summary>
    public const string MidDot = "<voffset=0.3em>.</voffset>";

    /// <summary>현장 단말기·목표 패널이 실행 중 쓰는 모든 고정 글자(숫자·영문 대문자·기호 포함). 생성 도구가 글꼴에 있는지 검사한다.</summary>
    public const string Glyphs =
        "0123456789/:+-()[]%." +
        "ABCDEFGHIJKLMNOPQRSTUVWXYZ" +
        "현장단말기전투구역지도클리어닫방향키이동훈련록없음경과시간제한피격회등급유남" +
        "준하내추가목표완료발견미확인재잠긴출입텔레포트수대위치상황예무결점우통흡버작" +
        "난문중특다계까최고김개" +
        "금해!크로정" +
        "은적x진행?축소휠드래그" +
        "튼선택실" +
        "상세맵메뉴취아니오처부터할요을비돌갈" +
        "샘플서송신홀" +
        "모든압열림" +
        "원콘솔게틀링저류탄막생성복마스조사종좌릭환당공교체" +
        "층" +
        // 최종훈련(2026-12-08): 추격 경보 띠(DungeonChaseAlert — 추적자 활성화·N구역 밖·접근!·문 파괴까지 N초·경직·광폭화 xN)에 없던 글자(KS X 1001 한글).
        "광괴근밖자접직초파폭화활" +
        "나박보본습임프" +
        "암호안" +
        "화물운탑승차파괴" +
        // 폐광 3차 G7c: 광차 판 새 낱말('잔해 정지'·'조립' — esamanru 정적 아틀라스에 있음 확인).
        "잔립칸";

    /// <summary>공백을 여백 태그로 바꾼다(공백이 없으면 같은 문자열을 그대로 돌려준다 — 할당 없음).</summary>
    public static string Static(string text)
    {
        if (string.IsNullOrEmpty(text) || text.IndexOf(' ') < 0) return text;
        return text.Replace(" ", SpaceTag);
    }

    /// <summary>StringBuilder에 글자를 붙이며 공백은 여백 태그로 바꾼다.</summary>
    public static StringBuilder AppendStatic(this StringBuilder builder, string text)
    {
        if (string.IsNullOrEmpty(text)) return builder;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == ' ') builder.Append(SpaceTag);
            else builder.Append(c);
        }
        return builder;
    }

    /// <summary>항목 구분: 여백 + 가운뎃점 대용 + 여백('A · B'처럼 보인다).</summary>
    public static StringBuilder AppendSeparator(this StringBuilder builder)
    {
        return builder.Append(SpaceTag).Append(MidDot).Append(SpaceTag);
    }

    /// <summary>초를 mm:ss로(음수는 0).</summary>
    public static StringBuilder AppendClock(this StringBuilder builder, float seconds)
    {
        int total = UnityEngine.Mathf.Max(0, UnityEngine.Mathf.FloorToInt(seconds));
        int minutes = total / 60, secs = total % 60;
        if (minutes < 10) builder.Append('0');
        builder.Append(minutes).Append(':');
        if (secs < 10) builder.Append('0');
        builder.Append(secs);
        return builder;
    }

    /// <summary>연구소: 0 이상 정수를 할당 없이 붙인다(음수는 0). StringBuilder.Append(int)는 이 런타임에서 문자열을 만들 수 있어 자리 숫자를 직접 쓴다.</summary>
    public static StringBuilder AppendNumber(this StringBuilder builder, int value)
    {
        if (value <= 0) return builder.Append('0');
        int div = 1;
        while (value / div >= 10) div *= 10;
        for (; div > 0; div /= 10) builder.Append((char)('0' + value / div % 10));
        return builder;
    }

    /// <summary>연구소: 두 자리 숫자(0~99, 앞을 0으로 채움 — 시각 '07').</summary>
    public static StringBuilder AppendTwoDigits(this StringBuilder builder, int value)
    {
        value = UnityEngine.Mathf.Clamp(value, 0, 99);
        return builder.Append((char)('0' + value / 10)).Append((char)('0' + value % 10));
    }

    /// <summary>연구소: 남은 시간을 'm:ss'로(올림 — 0.2초 남으면 0:01, 음수는 0:00). 서버 HUD 'NEXT RAID 0:42'·'RAID INCOMING 0:12'.</summary>
    public static StringBuilder AppendCountdown(this StringBuilder builder, float seconds)
    {
        int total = UnityEngine.Mathf.Max(0, UnityEngine.Mathf.CeilToInt(seconds - .0001f));
        return builder.AppendNumber(total / 60).Append(':').AppendTwoDigits(total % 60);
    }

    /// <summary>7차: 배율을 'x1.30'처럼 소수 둘째 자리까지 붙인다(반올림, 음수는 0 — '×'는 정적 글꼴에 없어 소문자 x).</summary>
    public static StringBuilder AppendMultiplier(this StringBuilder builder, float value)
    {
        int hundredths = UnityEngine.Mathf.Max(0, UnityEngine.Mathf.RoundToInt(value * 100f));
        builder.Append('x').Append(hundredths / 100).Append('.');
        int frac = hundredths % 100;
        if (frac < 10) builder.Append('0');
        builder.Append(frac);
        return builder;
    }

    /// <summary>Color32를 TMP 색 태그 값(#RRGGBB)으로.</summary>
    public static StringBuilder AppendColorTag(this StringBuilder builder, UnityEngine.Color color)
    {
        builder.Append("<color=#").Append(UnityEngine.ColorUtility.ToHtmlStringRGB(color)).Append('>');
        return builder;
    }
}
