using System;
using System.Collections;
using ChangPai.Core;
using ChangPai.Net;
using ChangPai.Proto;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;
using Api = Daer.Api;

namespace ChangPai.Game
{
    /// <summary>
    /// 投票踢人面板：等待阶段选择目标发起投票，或参与进行中的踢人投票。
    /// 界面完全由 Assets/Prefabs/UI/Panel_KickVote.prefab 提供，脚本只做绑定与刷新。
    /// </summary>
    public sealed class KickVotePanel : UIPanel
    {
        private const int RowCount = 3;

        private static readonly Color StatusGreen = new Color32(0x5B, 0xC2, 0xA0, 0xFF);
        private static readonly Color StatusGray = new Color32(0x8A, 0x9C, 0x97, 0xFF);
        private static readonly Color StatusRed = new Color32(0xE0, 0x6C, 0x5B, 0xFF);

        private readonly Button[] _rows = new Button[RowCount];
        private readonly Image[] _avatars = new Image[RowCount];
        private readonly Text[] _names = new Text[RowCount];
        private readonly Text[] _statuses = new Text[RowCount];

        private Text _subtitleText;
        private Button _agreeButton;
        private Button _rejectButton;
        private Button _cancelButton;

        private RoomState _room;
        private Coroutine _autoClose;

        /// <summary>已收到投票结果、等待自动关闭期间为 true。</summary>
        public bool AwaitingResult { get; private set; }

        /// <summary>当前面板是否展示进行中的踢人投票（false 表示选择目标模式）。</summary>
        public bool IsVoting { get; private set; }

        protected override void Awake()
        {
            base.Awake();
            FindControls();

            if (_agreeButton != null) _agreeButton.onClick.AddListener(() => Vote(true));
            if (_rejectButton != null) _rejectButton.onClick.AddListener(() => Vote(false));
            if (_cancelButton != null) _cancelButton.onClick.AddListener(Close);
            for (int i = 0; i < RowCount; i++)
            {
                int seat = i;
                if (_rows[i] != null) _rows[i].onClick.AddListener(() => OnRowClicked(seat));
            }
        }

        protected override void OnOpen(object args)
        {
            AwaitingResult = false;
            Bind(TableManager.Room);
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (_autoClose != null)
            {
                StopCoroutine(_autoClose);
                _autoClose = null;
            }
        }

        /// <summary>按房间状态刷新：有进行中的投票就展示投票进度，否则展示可选择的目标。</summary>
        public void Bind(RoomState room)
        {
            if (room == null) return;
            _room = room;

            if (room.KickVote != null) BindVoting(room, room.KickVote);
            else BindPicker(room);
        }

        private void BindPicker(RoomState room)
        {
            IsVoting = false;
            AwaitingResult = false;

            SetButtons(agree: false, reject: false, cancel: true);
            if (_subtitleText != null)
                _subtitleText.text = "选择要踢出的玩家，需除目标外所有成员同意。";

            bool enabled = room.State == 1 && !room.Matchmaking && !room.Training
                           && room.Seats.Count >= 3;
            string blocked = null;
            if (room.State != 1) blocked = "仅等待开局时才能发起踢人投票";
            else if (room.Matchmaking || room.Training) blocked = "匹配房/训练房不支持踢人";
            else if (room.Seats.Count < 3) blocked = "至少 3 人才能发起踢人投票";

            if (blocked != null && _subtitleText != null) _subtitleText.text = blocked;

            int selfSeat = FindSelfSeat(room);
            bool hasTarget = false;
            for (int seat = 0; seat < RowCount; seat++)
            {
                var info = room.Seats.Find(s => s.Seat == seat);
                SetRow(seat, info);

                bool selectable = enabled && info != null
                                  && seat != selfSeat
                                  && info.UserId != room.OwnerId
                                  && !string.IsNullOrEmpty(info.UserId);
                if (selectable) hasTarget = true;

                if (_rows[seat] != null) _rows[seat].interactable = selectable;

                if (!selectable)
                {
                    string status = info == null ? "空位"
                        : seat == selfSeat ? "自己"
                        : info.UserId == room.OwnerId ? "房主"
                        : "不可选";
                    SetStatus(seat, status, StatusGray);
                }
                else
                {
                    SetStatus(seat, "点击发起投票", StatusGreen);
                }
            }

            if (!hasTarget && blocked == null && _subtitleText != null)
                _subtitleText.text = "没有可踢出的玩家（房主不能被踢出）。";
        }

        private void BindVoting(RoomState room, KickVoteInfo vote)
        {
            IsVoting = true;
            AwaitingResult = false;

            string initiator = SeatName(room, vote.InitiatorSeat);
            string target = SeatName(room, vote.TargetSeat);
            int selfSeat = FindSelfSeat(room);
            bool isTarget = selfSeat == vote.TargetSeat;

            var agreedNames = new System.Collections.Generic.List<string>();
            foreach (int seat in vote.AgreeSeats) agreedNames.Add(SeatName(room, seat));

            if (_subtitleText != null)
            {
                string text = $"{initiator} 发起踢人投票，将 {target} 请出房间。\n" +
                              "需除目标外所有成员同意。\n" +
                              $"已同意：{(agreedNames.Count > 0 ? string.Join("、", agreedNames) : "—")}";
                if (isTarget) text += "\n你正在被投票，等待其他成员表决…";
                else if (vote.PendingSeats.Contains(selfSeat)) text += "\n请选择同意或拒绝。";
                else if (vote.AgreeSeats.Contains(selfSeat)) text += "\n你已同意，等待其他成员表决…";
                _subtitleText.text = text;
            }

            for (int seat = 0; seat < RowCount; seat++)
            {
                var info = room.Seats.Find(s => s.Seat == seat);
                SetRow(seat, info);
                if (_rows[seat] != null) _rows[seat].interactable = false;

                if (vote.AgreeSeats.Contains(seat)) SetStatus(seat, "已同意", StatusGreen);
                else if (seat == vote.TargetSeat) SetStatus(seat, "被投票", StatusRed);
                else if (vote.PendingSeats.Contains(seat)) SetStatus(seat, "待表决", StatusGray);
                else SetStatus(seat, "—", StatusGray);
            }

            bool canVote = !isTarget && vote.PendingSeats.Contains(selfSeat);
            SetButtons(agree: canVote, reject: canVote, cancel: false);
        }

        /// <summary>收到投票结果：展示最终状态，短暂停留后自动关闭。</summary>
        public void ApplyResult(Api.KickVoteResult result, RoomState room)
        {
            if (result == null) return;
            _room = room ?? _room;
            AwaitingResult = true;
            SetButtons(agree: false, reject: false, cancel: false);

            string target = _room != null ? SeatName(_room, result.TargetSeat) : "目标玩家";
            if (_subtitleText != null)
            {
                if (result.Passed)
                {
                    _subtitleText.text = $"{target} 已被请出房间";
                }
                else
                {
                    string rejector = _room != null && result.RejectorSeat >= 0
                        ? SeatName(_room, result.RejectorSeat)
                        : "有玩家";
                    _subtitleText.text = $"{rejector} 拒绝了踢出 {target} 的投票";
                }
            }

            for (int seat = 0; seat < RowCount; seat++)
            {
                if (seat == result.TargetSeat && result.Passed) SetStatus(seat, "已踢出", StatusRed);
                else if (seat == result.RejectorSeat) SetStatus(seat, "拒绝", StatusRed);
                else if (result.AgreeSeats.Contains(seat)) SetStatus(seat, "同意", StatusGreen);
            }

            if (_autoClose != null) StopCoroutine(_autoClose);
            _autoClose = StartCoroutine(AutoClose(result.Passed ? 1.2f : 1.6f));
        }

        private IEnumerator AutoClose(float delay)
        {
            yield return new WaitForSeconds(delay);
            _autoClose = null;
            Close();
        }

        private void OnRowClicked(int seat)
        {
            var room = _room ?? TableManager.Room;
            if (room == null || room.KickVote != null) return;

            var info = room.Seats.Find(s => s.Seat == seat);
            if (info == null || string.IsNullOrEmpty(info.UserId)) return;
            if (seat == FindSelfSeat(room) || info.UserId == room.OwnerId) return;
            if (room.State != 1 || room.Matchmaking || room.Training || room.Seats.Count < 3)
            {
                Bind(room);
                return;
            }

            Close();
            TableReq.VoteKick(room.RoomId.ToString(), info.UserId, true, OnRequestFailed);
        }

        private void Vote(bool agree)
        {
            var room = _room ?? TableManager.Room;
            if (room == null || room.RoomId <= 0) return;

            SetButtons(agree: false, reject: false, cancel: false);
            TableReq.VoteKick(room.RoomId.ToString(), string.Empty, agree, error =>
            {
                OnRequestFailed(error);
                if (IsOpen) Bind(TableManager.Room ?? room);
            });
        }

        private static void OnRequestFailed(string error)
        {
            if (!string.IsNullOrEmpty(error)) AppBootstrap.ShowToast(error);
        }

        private void SetButtons(bool agree, bool reject, bool cancel)
        {
            if (_agreeButton != null) _agreeButton.gameObject.SetActive(agree);
            if (_rejectButton != null) _rejectButton.gameObject.SetActive(reject);
            if (_cancelButton != null) _cancelButton.gameObject.SetActive(cancel);
        }

        private void SetRow(int seat, SeatInfo info)
        {
            if (_names[seat] != null)
                _names[seat].text = info != null ? info.Nickname : $"座位 {seat + 1}";
            if (_avatars[seat] != null)
                AvatarLoader.Load(info != null ? info.AvatarUrl : string.Empty, _avatars[seat]);
        }

        private void SetStatus(int seat, string text, Color color)
        {
            if (_statuses[seat] == null) return;
            _statuses[seat].text = text;
            _statuses[seat].color = color;
        }

        private void FindControls()
        {
            _subtitleText = this.FindComponent<Text>("Panel/Content/_txtSubtitle");
            _agreeButton = this.FindComponent<Button>("Panel/Content/_btnAgree");
            _rejectButton = this.FindComponent<Button>("Panel/Content/_btnReject");
            _cancelButton = this.FindComponent<Button>("Panel/Content/_btnCancel");
            for (int i = 0; i < RowCount; i++)
            {
                _rows[i] = this.FindComponent<Button>($"Panel/Content/_row{i}");
                _avatars[i] = this.FindComponent<Image>($"Panel/Content/_row{i}/_imgAvatar");
                _names[i] = this.FindComponent<Text>($"Panel/Content/_row{i}/_txtName");
                _statuses[i] = this.FindComponent<Text>($"Panel/Content/_row{i}/_txtStatus");
            }
        }

        private static int FindSelfSeat(RoomState room)
        {
            long myId = PlayerData.Info != null ? PlayerData.Info.PlayerId : 0;
            if (myId != 0)
            {
                var self = room.Seats.Find(s => s.PlayerId == myId);
                if (self != null) return self.Seat;
            }
            return 0;
        }

        private static string SeatName(RoomState room, int seat)
        {
            var info = room.Seats.Find(s => s.Seat == seat);
            return info != null && !string.IsNullOrEmpty(info.Nickname) ? info.Nickname : $"座位 {seat + 1}";
        }
    }
}
