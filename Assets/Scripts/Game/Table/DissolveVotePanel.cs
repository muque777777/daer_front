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
    /// 界面预制件位于 Assets/Prefabs/UI/Panel_DissolveVote.prefab；预制件缺失时由 BuildUi 运行时兜底搭建。
    /// </summary>
    public sealed class DissolveVotePanel : UIPanel
    {
        /// <summary>打开面板时传入的回调。</summary>
        public sealed class Args
        {
            public Action<Api.DissolveVoteResult> OnFinished;
        }

        private const int RowCount = 3;

        private static readonly Color PanelBg = new Color32(0x1B, 0x3A, 0x37, 0xFF);
        private static readonly Color TitleBarColor = new Color32(0xF2, 0xC1, 0x4C, 0xFF);
        private static readonly Color TitleTextColor = new Color32(0x3A, 0x2A, 0x10, 0xFF);
        private static readonly Color White = new Color32(0xF5, 0xF7, 0xF6, 0xFF);
        private static readonly Color AvatarBg = new Color32(0xE8, 0xEC, 0xEA, 0xFF);
        private static readonly Color AgreeColor = new Color32(0x4C, 0xA9, 0x8B, 0xFF);
        private static readonly Color RejectColor = new Color32(0xD2, 0x5B, 0x4B, 0xFF);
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
            if (_subtitleText == null) BuildUi(); // 无预制件时运行时搭建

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

        // ============================== 界面搭建 ==============================

        /// <summary>搭建界面；运行时缺预制件与编辑器生成预制件共用一套结构。</summary>
        public void BuildUi()
        {
            var root = (RectTransform)transform;
            root.anchorMin = new Vector2(0.5f, 0.5f);
            root.anchorMax = new Vector2(0.5f, 0.5f);
            root.pivot = new Vector2(0.5f, 0.5f);
            root.sizeDelta = new Vector2(1080f, 1920f);

            // 遮罩：挡住底层点击，但没有 Button —— 点击不能关闭。
            var maskRect = CreateRect(root, "Mask");
            Stretch(maskRect);
            var maskImage = maskRect.gameObject.AddComponent<Image>();
            maskImage.color = new Color(0f, 0f, 0f, 0.74f);

            var panelRect = CreateRect(root, "Panel");
            Place(panelRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(880f, 1150f));
            var panelImage = panelRect.gameObject.AddComponent<Image>();
            panelImage.color = PanelBg;

            // 标题栏：没有关闭按钮。
            var titleRect = CreateRect(panelRect, "TitleBar");
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.pivot = new Vector2(0.5f, 1f);
            titleRect.sizeDelta = new Vector2(0f, 110f);
            var titleImage = titleRect.gameObject.AddComponent<Image>();
            titleImage.color = TitleBarColor;

            var titleText = CreateText(titleRect, "Title", "解散投票", 44, TitleTextColor, TextAnchor.MiddleCenter);
            Stretch((RectTransform)titleText.transform);

            var content = CreateRect(panelRect, "Content");
            Stretch(content, 36f, 36f, 36f, 130f);

            _subtitleText = CreateText(content, "_txtSubtitle", "解散投票进行中", 30, White, TextAnchor.MiddleLeft);
            Place((RectTransform)_subtitleText.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -6f), new Vector2(800f, 92f));

            // 三个玩家行：头像 + 昵称（上行）+ 投票状态（下行）。
            for (int i = 0; i < RowCount; i++)
            {
                var row = CreateRect(content, "_row" + i);
                Place(row, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(0f, -118f - i * 182f), new Vector2(800f, 164f));

                var avatarRect = CreateRect(row, "_imgAvatar");
                Place(avatarRect, new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(74f, 0f), new Vector2(132f, 132f));
                var avatarImage = avatarRect.gameObject.AddComponent<Image>();
                avatarImage.color = AvatarBg;
                _avatars[i] = avatarImage;

                _names[i] = CreateText(row, "_txtName", "玩家", 32, White, TextAnchor.MiddleLeft);
                Place((RectTransform)_names[i].transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(156f, -4f), new Vector2(600f, 66f));

                _statuses[i] = CreateText(row, "_txtStatus", "投票中...", 28, StatusGray, TextAnchor.MiddleLeft);
                Place((RectTransform)_statuses[i].transform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                    new Vector2(156f, 8f), new Vector2(600f, 60f));
            }

            // 自己未表态时才出现的操作按钮。
            _agreeButton = CreateButton(content, "_btnAgree", "同意解散", AgreeColor);
            Place((RectTransform)_agreeButton.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f),
                new Vector2(-160f, 100f), new Vector2(280f, 104f));

            _rejectButton = CreateButton(content, "_btnReject", "拒绝", RejectColor);
            Place((RectTransform)_rejectButton.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f),
                new Vector2(160f, 100f), new Vector2(280f, 104f));
        }

        private static RectTransform CreateRect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        private static void Stretch(RectTransform rect, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        private static void Place(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;
        }

        private static Text CreateText(Transform parent, string name, string content, int size, Color color,
            TextAnchor alignment)
        {
            var text = new GameObject(name, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            ((RectTransform)text.transform).SetParent(parent, false);
            text.font = UiFont.Default;
            text.text = content;
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        private static Button CreateButton(Transform parent, string name, string label, Color background)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);

            var image = go.GetComponent<Image>();
            image.color = background;

            var button = go.GetComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.ColorTint;

            var text = CreateText(rect, "Label", label, 34, Color.white, TextAnchor.MiddleCenter);
            Stretch((RectTransform)text.transform, 8f, 4f, 8f, 4f);
            text.fontStyle = FontStyle.Bold;
            return button;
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
