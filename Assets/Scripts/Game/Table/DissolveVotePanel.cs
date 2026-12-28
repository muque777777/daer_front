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
    /// 解散投票弹窗：按行展示各玩家头像、昵称与投票状态（同意 / 投票中… / 拒绝）。
    /// 没有关闭按钮，遮罩不可点击关闭：只有全员同意或有人拒绝、收到服务器结果后自动关闭，
    /// 关闭后通过 OnFinished 回调继续后续逻辑（结果提示与房间状态刷新）。
    /// 界面骨架由 Assets/Prefabs/UI/Panel_DissolveVote.prefab 提供。
    /// </summary>
    public sealed class DissolveVotePanel : UIPanel
    {
        /// <summary>打开面板时传入的回调。</summary>
        public sealed class Args
        {
            public Action<Api.DissolveVoteResult> OnFinished;
        }

        private const int RowCount = 3;

        private static readonly Color StatusGreen = new Color32(0x5B, 0xC2, 0xA0, 0xFF);
        private static readonly Color StatusGray = new Color32(0x8A, 0x9C, 0x97, 0xFF);
        private static readonly Color StatusRed = new Color32(0xE0, 0x6C, 0x5B, 0xFF);

        private readonly Image[] _avatars = new Image[RowCount];
        private readonly Text[] _names = new Text[RowCount];
        private readonly Text[] _statuses = new Text[RowCount];

        private Text _subtitleText;
        private Button _agreeButton;
        private Button _rejectButton;

        private Action<Api.DissolveVoteResult> _onFinished;
        private RoomState _room;
        private Coroutine _autoClose;

        /// <summary>已收到投票结果、等待自动关闭期间为 true；外部此时不要关闭面板。</summary>
        public bool AwaitingResult { get; private set; }

        protected override void Awake()
        {
            base.Awake();

            FindControls();
            if (_subtitleText == null)
                Debug.LogError("[DissolveVotePanel] 未在 Panel_DissolveVote 预制件中找到界面节点，请检查预制件配置");

            if (_agreeButton != null) _agreeButton.onClick.AddListener(() => Vote(true));
            if (_rejectButton != null) _rejectButton.onClick.AddListener(() => Vote(false));
        }

        protected override void OnOpen(object args)
        {
            _onFinished = (args as Args)?.OnFinished;
            AwaitingResult = false;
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

        /// <summary>按房间里的投票进度刷新各行状态；自己未表态时显示同意/拒绝按钮。</summary>
        public void Bind(RoomState room)
        {
            if (room == null) return;
            _room = room;

            var vote = room.DissolveVote;
            if (vote == null) return;

            string initiator = SeatName(room, vote.InitiatorSeat);
            int total = vote.AgreeSeats.Count + vote.PendingSeats.Count;
            if (_subtitleText != null)
                _subtitleText.text = $"{initiator} 发起了解散投票，需全员同意（已同意 {vote.AgreeSeats.Count}/{total}）";

            for (int seat = 0; seat < RowCount; seat++)
            {
                var info = room.Seats.Find(s => s.Seat == seat);
                if (_names[seat] != null)
                    _names[seat].text = info != null ? info.Nickname : $"座位 {seat + 1}";
                if (_avatars[seat] != null)
                    AvatarLoader.Load(info != null ? info.AvatarUrl : string.Empty, _avatars[seat]);

                bool agreed = vote.AgreeSeats.Contains(seat);
                SetStatus(seat, agreed ? "同意" : "投票中...", agreed ? StatusGreen : StatusGray);
            }

            bool canVote = vote.PendingSeats.Contains(FindSelfSeat(room));
            if (_agreeButton != null) _agreeButton.gameObject.SetActive(canVote);
            if (_rejectButton != null) _rejectButton.gameObject.SetActive(canVote);
        }

        /// <summary>收到投票结果：展示最终状态，短暂停留后自动关闭并回调 OnFinished。</summary>
        public void ApplyResult(Api.DissolveVoteResult result, RoomState room)
        {
            if (result == null) return;
            _room = room ?? _room;
            AwaitingResult = true;

            if (_agreeButton != null) _agreeButton.gameObject.SetActive(false);
            if (_rejectButton != null) _rejectButton.gameObject.SetActive(false);

            if (result.Passed)
            {
                if (_subtitleText != null) _subtitleText.text = "全员同意解散，房间即将关闭";
                for (int seat = 0; seat < RowCount; seat++)
                    SetStatus(seat, "同意", StatusGreen);
            }
            else
            {
                string rejector = _room != null ? SeatName(_room, result.RejectorSeat) : "有玩家";
                if (_subtitleText != null) _subtitleText.text = $"{rejector} 拒绝了解散投票";

                var vote = _room != null ? _room.DissolveVote : null;
                for (int seat = 0; seat < RowCount; seat++)
                {
                    if (seat == result.RejectorSeat)
                    {
                        SetStatus(seat, "拒绝", StatusRed);
                        continue;
                    }
                    bool agreed = vote != null && vote.AgreeSeats.Contains(seat);
                    SetStatus(seat, agreed ? "同意" : "未表态", agreed ? StatusGreen : StatusGray);
                }
            }

            if (_autoClose != null) StopCoroutine(_autoClose);
            _autoClose = StartCoroutine(AutoClose(result, result.Passed ? 1.2f : 1.6f));
        }

        private IEnumerator AutoClose(Api.DissolveVoteResult result, float delay)
        {
            yield return new WaitForSeconds(delay);

            _autoClose = null;
            Close();

            var finished = _onFinished;
            _onFinished = null;
            finished?.Invoke(result);
        }

        private void Vote(bool agree)
        {
            var room = TableManager.Room ?? _room;
            if (room == null) return;

            // 先收起按钮避免重复提交；服务器推送新状态后会重新 Bind 刷新。
            if (_agreeButton != null) _agreeButton.gameObject.SetActive(false);
            if (_rejectButton != null) _rejectButton.gameObject.SetActive(false);

            TableReq.VoteDissolve(room.RoomId.ToString(), agree, error =>
            {
                AppBootstrap.ShowToast(error);
                Bind(TableManager.Room ?? room);
            });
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
            for (int i = 0; i < RowCount; i++)
            {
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
            return info != null ? info.Nickname : $"座位 {seat + 1}";
        }
    }
}
