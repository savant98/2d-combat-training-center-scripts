using System;
using System.Collections.Generic;
using UnityEngine;
using TMPro;
using UIButton = UnityEngine.UI.Button;

public sealed class CoopPanel : MonoBehaviour
{
    public GameObject window;
    public TextMeshProUGUI notice, heading, hint, travel;
    public TextMeshProUGUI[] badges;
    public UIButton[] buttons;
    public UnityEngine.UI.RawImage cinema;
    public bool Visible => window.activeSelf;
    internal static float Opacity => OptionSettingsService.Instance?.Current?.allyOpacity ?? .65f;
    CoopSession session;
    int row;
    float hide;
#if !CTC_LOCAL_TEST
    int page;
    readonly List<(ulong id,string name)> rooms = new();
#endif
    bool previousPause;
    public void Bind(CoopSession owner)
    {
        session = owner;
        window.SetActive(false);
        foreach (var badge in badges) badge.gameObject.SetActive(false);
    }

    public void Notify(string message)
    {
        notice.text = message;
        hide = Time.unscaledTime + 5;
    }

    public void Open()
    {
        if (Visible) { Close(); return; }
        previousPause = UIManager.Instance.PauseInputBlocked;
        UIManager.Instance.PauseInputBlocked = true;
        UIManager.Instance.PushGameplayBlock();
        window.SetActive(true);
#if !CTC_LOCAL_TEST
        page = 0;
        rooms.Clear();
#endif
        Refresh();
    }

    void Refresh()
    {
        foreach (var b in buttons) { b.onClick.RemoveAllListeners(); b.gameObject.SetActive(false); }
        row = 0;
#if CTC_LOCAL_TEST
        heading.text = session.Hosting ? $"로컬 협동    {session.Party.Count} / 4" : $"로컬 협동    {LocalCoopLab.Seat}P";
        if (session.Hosting || session.Guest || session.Busy)
            Add(session.Hosting ? "방 해산" : "방 나가기", () => session.Leave());
        else if (LocalCoopLab.Seat == 1) Add("로컬 방 만들기", session.Create);
        else Add("1P 방에 다시 참가", () => session.Join(1));
#else
        heading.text = session.Hosting ? $"친구 방    {session.Party.Count} / 4" :
            session.Guest ? $"훈련 참가 중    {session.LocalIndex+1}P" : "협동 훈련   /   통신실";
        if (session.Hosting)
        {
            if (rooms.Count == 0)
            {
                Add("Steam 오버레이 초대", session.Invite);
                Add("온라인 친구 목록", () =>
                {
                    rooms.AddRange(session.Online());
                    if (rooms.Count == 0) Notify("온라인 친구가 없습니다.");
                    Refresh();
                });
            }
            else
            {
                for (int i = page; i < Mathf.Min(rooms.Count,page+3); i++)
                {
                    var entry = rooms[i];
                    Add("초대   /   " + entry.name, () => session.InviteFriend(entry.id));
                }
                if (rooms.Count > 3) Add("다음 목록", () => { page = page+3 < rooms.Count ? page+3 : 0; Refresh(); });
                Add("뒤로", () => { rooms.Clear(); page=0; Refresh(); });
            }
        }
        if (session.Guest || session.Hosting || session.Busy)
        {
            Add(session.Hosting ? "방 해산" : "방 나가기", () => session.Leave());
        }
        else
        {
            Add("친구 방 만들기", session.Create);
            Add("참가할 친구 방 찾기", () =>
            {
                rooms.Clear();
                rooms.AddRange(session.Friends());
                page = 0;
                if (rooms.Count == 0) Notify("참가할 친구 방이 없습니다.");
                Refresh();
            });
            for (int i = page; i < Mathf.Min(rooms.Count,page+3); i++)
            {
                var entry = rooms[i];
                Add("참가   /   " + entry.name, () => session.Join(entry.id));
            }
            if (rooms.Count > 3) Add("다음 목록", () => { page = page+3 < rooms.Count ? page+3 : 0; Refresh(); });
        }
#endif
        Add("닫기", Close);
    }

    void Add(string title, Action action)
    {
        var b = buttons[row++];
        b.gameObject.SetActive(true);
        b.GetComponentInChildren<TextMeshProUGUI>().text = title;
        b.onClick.AddListener(() => action());
    }

    public void Close()
    {
        if (!Visible) return;
        window.SetActive(false);
        UIManager.Instance.PopGameplayBlock();
        UIManager.Instance.PauseInputBlocked = previousPause;
    }

    internal void Draw(CoopSession owner, CoopView view)
    {
        if (Visible && !owner.Guest && InputManager.Pressed(Button.Escape)) Close();
        notice.gameObject.SetActive(Time.unscaledTime < hide);
        if (travel != null)
        {
            travel.transform.parent.gameObject.SetActive(owner.Voting);
            if (owner.Voting) travel.text = owner.VoteLabel();
        }
        view?.Present();
        bool spectating = owner.Hosting && owner.Party[0].Down || view != null && !view.active[owner.LocalIndex];
        hint.text = view?.Defeated == true ? "훈련 실패   /   호스트의 선택을 기다립니다" :
            view?.Warning == true ? "경고   /   보스 등장" : spectating ? "관전 중   /   다음 방에서 부활" : view != null ? (view.Progress ?? $"ESC   통신실    ·    {view.Difficulty}") : "";
        var camera = Camera.main;
        for (int i = 0; i < badges.Length; i++)
        {
            var badge = badges[i];
            var body = owner.bodies[i];
            bool show = !owner.SharedFocus && camera != null && (view != null ? view.active[i] : owner.Hosting && body != null && body.isActiveAndEnabled);
            badge.gameObject.SetActive(show);
            if (!show) continue;
            Vector3 pos = view != null ? (Vector3)view.DisplayPosition(i) : body.transform.position;
            int stack = 0;
            for (int j=0; j<i; j++)
            {
                if (!badges[j].gameObject.activeSelf) continue;
                Vector3 other = view != null ? (Vector3)view.DisplayPosition(j) : owner.bodies[j].transform.position;
                if ((pos-other).sqrMagnitude < 1.1f) stack++;
            }
            badge.transform.position = camera.WorldToScreenPoint(pos + new Vector3(.86f,1.05f)) + Vector3.up * (stack * 32 * badge.canvas.scaleFactor);
        }
    }
}
