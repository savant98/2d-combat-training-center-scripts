using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UiButton = UnityEngine.UI.Button;
using Segment = SoloLiftTraining.Segment;

// 전용 화면은 공용 단말기의 상태만 구독한다. 버튼도 기존 확인·취소 절차로 전달한다.
public sealed class SoloLiftHud : MonoBehaviour
{
    public RectTransform card, panel, brief;
    public SoloLiftMap mini, chart;
    public TMP_Text altitude, stage, instruction, report, location, mode, zone, clock, kills, direction, objective;
    public TMP_Text askTitle, askMessage;
    public TMP_Text courseStatus, speed;
    public RectTransform telemetry, countdown;
    public Image[] gauge;
    public TMP_Text[] floors;
    public Image[] bars;
    public UiButton close, restart, leave, deny, accept;
    public CanvasGroup screen;
    public GameObject confirm;
    public SoloLiftTraining Source { get; private set; }
    public DungeonFieldTerminal Terminal { get; private set; }
    int last = -1;
    static readonly Color32 Blue = new(103,236,249,255), Gold = new(255,181,72,255);

    public void Bind(SoloLiftTraining source)
    {
        Source = mini.Source = chart.Source = source;
        brief.gameObject.SetActive(false);
        card.GetComponent<UiButton>().onClick.AddListener(() => { if (Terminal != null && Source.Running) Terminal.TryOpen(); });
        close.onClick.AddListener(() => Terminal.Close());
        restart.onClick.AddListener(() => Terminal.PressRestart());
        leave.onClick.AddListener(() => Terminal.PressGiveUp());
        deny.onClick.AddListener(() => Terminal.PressConfirmNo());
        accept.onClick.AddListener(() => Terminal.PressConfirmYes());
    }

    void OnDisable() => HideScreen();

    void OnDestroy()
    {
        if (brief != null && !brief.IsChildOf(transform)) Destroy(brief.gameObject);
    }

    void HideScreen()
    {
        if (brief == null || !brief.gameObject.activeSelf) return;
        brief.gameObject.SetActive(false);
        if (Terminal != null) Terminal.PresentLift(false);
    }

    void Connect()
    {
        var source = Source.Waves.GetComponent<WaveFieldTerminalHost>();
        if (source == null) return;
        foreach (var item in FindObjectsByType<DungeonFieldTerminal>(FindObjectsInactive.Include,FindObjectsSortMode.None))
        {
            if (!ReferenceEquals(item.WaveSource,source)) continue;
            Terminal = item;
            brief.SetParent(item.LiftScreen,false);
            break;
        }
    }

    void LateUpdate()
    {
        var s = Source;
        if (s == null || !s.Running)
        {
            HideScreen();
            card.gameObject.SetActive(false);
            panel.gameObject.SetActive(false);
            telemetry.gameObject.SetActive(false);
            return;
        }
        if (Terminal == null) Connect();
        bool terminal = Terminal != null && (Terminal.IsActive || Terminal.IsClosing);
        bool fork = s.State == Segment.Fork;
        bool message = fork || s.Stage == 0 || s.AtTop || s.State == Segment.Diagonal || s.State == Segment.Express;
        card.gameObject.SetActive(!terminal);
        panel.gameObject.SetActive(!terminal && message);
        telemetry.gameObject.SetActive(!terminal && s.Stage>0 && !s.AtTop);
        countdown.gameObject.SetActive(fork);
        if (fork) countdown.localScale = new Vector3(s.RemainingSeconds/s.course.selectionSeconds,1,1);
        if (terminal) PresentScreen();
        else HideScreen();
        int stamp = System.HashCode.Combine((int)s.Altitude,s.Stage,s.Lever,s.State,s.Defeated,terminal,
            fork ? (int)(s.RemainingSeconds*10) : 0,(int)s.Elapsed);
        if (last == stamp) return;
        last = stamp;
        altitude.text = $"+{(int)s.Altitude:N0} m";
        if (!terminal && s.Stage>0 && !s.AtTop)
        {
            bool express=s.State==Segment.Express;
            float velocity=s.Speed/Mathf.Cos(s.Heading);
            speed.text = $"{velocity:000}<size=44%> m/s</size>";
            int lit = Mathf.RoundToInt(velocity/(express?8:4));
            for(int i=0;i<gauge.Length;i++) gauge[i].color=i<lit?Gold:new Color32(147,173,193,75);
            string state=express ? $"{s.Stage:00} → {s.Stage+1:00}" : $"{s.Stage:00} / {s.course.stages.Length:00}";
            string goal=s.State==Segment.Fight && s.Encounter!=null
                ? $"격파   {s.Encounter.RequiredTotal-s.Encounter.RequiredRemaining:00} / {s.Encounter.RequiredTotal:00}"
                : fork ? "경로 선택" : s.State==Segment.Brake ? "정상 진입" : "고속 상승";
            courseStatus.text=$"<color=#FFD096>STAGE  {state}</color>\n{goal}";
        }
        mini.SetVerticesDirty();
        if (terminal) Status(s);
        if (fork)
        {
            var next = s.course.stages[s.Stage];
            string a = next.left.name, b = next.right.name;
            string first = s.Lever<0 ? "<color=#7CFCCB>" + a + "</color>" : a;
            string second = s.Lever>0 ? "<color=#7CFCCB>" + b + "</color>" : b;
            string title=next.boss ? $"{s.Stage+1:00}단계 보스 선택" : "레버로 방향 선택";
            instruction.text = $"<size=68%><color=#FFCF95>분기점까지   {s.RemainingSeconds:0.0}초</color></size>\n{title}\n<size=65%>좌  {first}     |     {second}  우</size>";
        }
        else if (message)
            instruction.text = s.Stage == 0 ? "오른쪽으로 이동하여 승강기 탑승" : s.AtTop ? "<size=70%>10 / 10   ·   전 구간 격파</size>\n각개전투 훈련 완료" :
                s.State == Segment.Express ? Express(s.Stage) : (s.Lever<0?"왼쪽 외벽":"오른쪽 개방")+" 레일로 상승";
    }

    static string Express(int stage) => stage == 5 ? "구름층으로 고속 상승 중" : "구름층 상단을 돌파하는 중";

    void PresentScreen()
    {
        Terminal.PresentLift(true);
        brief.gameObject.SetActive(true);
        var size = Terminal.LiftScreen.rect.size;
        float k = Mathf.Min(.96f*size.x/1440,.94f*size.y/852);
        float progress = Mathf.SmoothStep(0,1,Terminal.Progress);
        brief.localScale = new Vector3(.94f+.06f*progress,.8f+.2f*progress,1)*k;
        screen.alpha = progress;
        screen.blocksRaycasts = Terminal.AcceptsPointer && !Terminal.IsTransitioning;
        bool asking = Terminal.IsConfirmOpen;
        confirm.SetActive(asking);
        close.interactable = !asking;
        restart.interactable = !asking && Terminal.CanRestart;
        leave.interactable = !asking && Terminal.CanGiveUp;
        void Focus(UiButton button,bool selected)
        {
            var plate = (SoloLiftPanel)button.targetGraphic;
            var color = selected ? new Color32(16,54,65,255) : new Color32(8,26,37,255);
            if (plate.color == (Color)color) return;
            plate.edge = selected ? Blue : new Color32(39,87,98,255);
            plate.color = color;
        }
        Focus(restart,!asking && Terminal.SelectedAction == DungeonFieldTerminal.ActionChoice.Restart);
        Focus(leave,!asking && Terminal.SelectedAction == DungeonFieldTerminal.ActionChoice.GiveUp);
        if (!asking) return;
        bool retry = Terminal.PendingConfirm == DungeonFieldTerminal.ConfirmTarget.Restart;
        askTitle.text = retry ? "WAVE 재시작" : "훈련 포기";
        askMessage.text = retry ? "현재 기록을 지우고 1단계부터 다시 시작할까요?" : "현재 기록을 지우고 훈련 입구로 돌아갈까요?";
        Focus(deny,!Terminal.ConfirmSelectedYes);
        Focus(accept,Terminal.ConfirmSelectedYes);
    }

    void Status(SoloLiftTraining s)
    {
        chart.SetVerticesDirty();
        location.text = altitude.text;
        int n=s.Stage, total=s.course.stages.Length, seconds=(int)s.Elapsed;
        stage.text = $"{n:00} / {total:00}";
        zone.text = s.AtTop ? "마천루 정상" : s.Zone==2 ? "야간 상공" : s.Zone==1 ? "구름층" : "훈련소 외벽";
        mode.text = s.State switch {
            Segment.Entry => "외곽 연결로", Segment.Fork => "경로 선택", Segment.Diagonal => "대각선 상승",
            Segment.Brake => "정상 진입", Segment.Summit => "마천루 정상", _ => "고속 상승"
        };
        clock.text = $"{seconds/60:00}:{seconds%60:00}";
        kills.text = $"{s.Defeated}기";
        direction.text = s.Lever<0 ? "왼쪽 · 외벽" : "오른쪽 · 개방";
        for(int i=0;i<bars.Length;i++)
            bars[i].color = i>=n ? new Color32(26,58,68,255) : i==n-1 && s.State==Segment.Fight ? Gold : Blue;
        for(int i=0;i<floors.Length;i++)
            floors[i].color = i==(s.AtTop?total:Mathf.Max(0,n-1)) ? Gold : new Color32(120,175,187,255);
        switch(s.State)
        {
            case Segment.Entry:
                objective.text = "현재 목표";
                report.text = "오른쪽 승강기에 탑승";
                break;
            case Segment.Fight:
                var row = s.course.stages[n-1];
                objective.text = row.boss ? "보스 격파" : "구간 내 적 격파";
                report.text = row.boss ? Unit(row.Route(s.ArrivalDirection),true)
                    : $"{s.Encounter.RequiredTotal-s.Encounter.RequiredRemaining} / {s.Encounter.RequiredTotal}기";
                break;
            case Segment.Fork:
            case Segment.Diagonal:
                var next = s.course.stages[n];
                string left = s.State==Segment.Fork ? $"  ·  {s.RemainingSeconds:0.0}초 남음" : "";
                objective.text = $"{n+1:00}단계 {(next.boss?"보스":"증원")}{left}";
                report.text = Unit(next.Route(s.Lever),next.boss);
                break;
            case Segment.Express:
                objective.text = $"{n+1:00}단계 진입";
                report.text = Express(n);
                break;
            default:
                objective.text = "전 구간 격파";
                report.text = s.AtTop ? "마천루 정상 도착" : "정상에 접근 중";
                break;
        }
    }

    static string Unit(EnemyController enemy,bool boss) => boss && enemy.name!=enemy.DisplayName
        ? enemy.name+" · "+enemy.DisplayName : enemy.DisplayName;
}
