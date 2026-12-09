using System.Collections.Generic;
using ChangPai.Core;
using ChangPai.Net;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;
using Api = Daer.Api;

namespace ChangPai.Game
{
    /// <summary>
    /// 比赛场：列表、创建、申请加入、详情审批、成员管理、结束比赛与排行榜。
    /// 面板没有预制件，全部由运行时 UI 构建。
    /// </summary>
    public sealed class CompetitionPanel : UIPanel
    {
        private RectTransform _content;
        private RectTransform _headerRoot;
        private RectTransform _actionsRoot;
        private Text _feedback;
        private InputField _joinInput;
        private ScrollRect _scroll;
        private RectTransform _listContent;

        private string _currentId;
        private Api.CompetitionDetail _detail;

        protected override void Awake()
        {
            base.Awake();
            RuntimeUi.BuildModal(this, "比赛场", new Vector2(900f, 1420f), out _content);
            BuildHeader();
            BuildScroll();
        }

        protected override void OnOpen(object args)
        {
            _currentId = null;
            _detail = null;
            ShowList();
        }

        private void BuildHeader()
        {
            _headerRoot = CreateFill("Header", _content);
            _actionsRoot = CreateFill("Actions", _content);

            _feedback = RuntimeUi.CreateText("Feedback", _content, string.Empty, 24, RuntimeUi.MutedColor,
                TextAnchor.MiddleCenter, new Vector2(840f, 44f), new Vector2(0f, 600f));

            _joinInput = RuntimeUi.CreateInputField("JoinInput", _headerRoot, "输入 6 位比赛 ID",
                new Vector2(250f, 64f), new Vector2(-285f, 530f));
            _joinInput.characterLimit = 12;

            RuntimeUi.CreateButton("Join", _headerRoot, "加入", 26, new Vector2(150f, 64f),
                new Vector2(-80f, 530f), OnJoin);
            RuntimeUi.CreateButton("Create", _headerRoot, "创建比赛", 26, new Vector2(170f, 64f),
                new Vector2(110f, 530f), OnCreate);
            RuntimeUi.CreateButton("Refresh", _headerRoot, "刷新", 26, new Vector2(150f, 64f),
                new Vector2(290f, 530f), ShowList);
        }

        private static RectTransform CreateFill(string name, Transform parent)
        {
            var rect = RuntimeUi.CreateRect(name, parent, Vector2.zero, Vector2.zero);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return rect;
        }

        private void BuildScroll()
        {
            _scroll = RuntimeUi.CreateScrollView("CompetitionScroll", _content, new Vector2(840f, 1000f),
                new Vector2(0f, -80f), out _listContent);
        }

        // ============================== 列表 ==============================

        private void ShowList()
        {
            _detail = null;
            SetHeaderVisible(true);
            ClearActions();
            SetFeedback(string.Empty);
            CompetitionReq.List(resp =>
            {
                ClearList();
                float y = -20f;
                if (resp.Competitions.Count == 0)
                {
                    AddText("暂无比赛，点击「创建比赛」新建一个", 28, RuntimeUi.MutedColor, ref y);
                }
                else
                {
                    foreach (var item in resp.Competitions)
                        AddSummaryRow(item, ref y);
                }
                ResizeList(y);
            }, OnError);
        }

        private void AddSummaryRow(Api.CompetitionSummary item, ref float y)
        {
            var row = AddRow("Comp_" + item.CompetitionId, 140f, ref y);
            AddTextTo(row, $"比赛 {item.CompetitionId}", 30, RuntimeUi.TextColor,
                TextAnchor.MiddleLeft, new Vector2(460f, 44f), new Vector2(-160f, 34f));
            AddTextTo(row, $"我的身份：{RoleName(item.MyRole)}    成员 {item.MemberCount}", 24, RuntimeUi.MutedColor,
                TextAnchor.MiddleLeft, new Vector2(520f, 38f), new Vector2(-130f, -8f));
            if (item.PendingCount > 0)
            {
                AddTextTo(row, $"待审批 {item.PendingCount}", 24, RuntimeUi.ButtonAccent,
                    TextAnchor.MiddleLeft, new Vector2(300f, 38f), new Vector2(-240f, -48f));
            }

            RuntimeUi.CreateButton("Open", row.transform, "查看", 24, new Vector2(130f, 58f),
                new Vector2(300f, 0f), () => OpenDetail(item.CompetitionId));
        }

        // ============================== 详情 ==============================

        private void OpenDetail(string competitionId)
        {
            if (string.IsNullOrEmpty(competitionId)) return;
            _currentId = competitionId;
            SetHeaderVisible(false);
            ClearActions();
            SetFeedback(string.Empty);

            CompetitionReq.Detail(competitionId, resp =>
            {
                _detail = resp.Detail;
                RenderDetail();
            }, OnError);
        }

        private void RenderDetail()
        {
            if (_detail == null || _detail.Summary == null) return;

            var summary = _detail.Summary;
            ClearList();
            ClearActions();
            float y = -20f;

            AddActionButton("返回", new Vector2(-330f, 530f), ShowList);

            AddText($"比赛 {summary.CompetitionId}", 34, RuntimeUi.TextColor, ref y);
            AddText($"我的身份：{RoleName(summary.MyRole)}    成员 {summary.MemberCount}    待审批 {summary.PendingCount}",
                26, RuntimeUi.MutedColor, ref y);

            if (summary.MyRole == "owner")
            {
                AddActionButton("排行榜", new Vector2(-80f, 530f), ShowLeaderboard);
                AddActionButton("结束比赛", new Vector2(130f, 530f), OnEndCompetition, RuntimeUi.ButtonAccent);
            }
            else if (summary.MyRole == "member")
            {
                AddActionButton("退出比赛", new Vector2(130f, 530f), OnLeave);
            }

            AddText("成员", 30, RuntimeUi.ButtonAccent, ref y);
            foreach (var member in _detail.Members)
                AddMemberRow(member, true, ref y);

            if (_detail.Pending.Count > 0)
            {
                AddText("待审批申请", 30, RuntimeUi.ButtonAccent, ref y);
                foreach (var member in _detail.Pending)
                    AddMemberRow(member, false, ref y);
            }

            ResizeList(y);
        }

        private void AddMemberRow(Api.CompetitionMember member, bool inMembers, ref float y)
        {
            var row = AddRow("Member_" + member.UserId, 120f, ref y);
            AddTextTo(row, string.IsNullOrEmpty(member.Nickname) ? member.UserId : member.Nickname,
                26, RuntimeUi.TextColor, TextAnchor.MiddleLeft, new Vector2(380f, 40f), new Vector2(-200f, 26f));
            AddTextTo(row, inMembers ? StatusName(member.Status) : "申请中", 24, RuntimeUi.MutedColor,
                TextAnchor.MiddleLeft, new Vector2(260f, 34f), new Vector2(-260f, -22f));

            if (_detail == null || _detail.Summary == null || _detail.Summary.MyRole != "owner") return;
            if (inMembers && member.Status != "active") return;
            if (!inMembers)
            {
                RuntimeUi.CreateButton("Approve", row.transform, "同意", 24, new Vector2(110f, 54f),
                    new Vector2(250f, 20f), () => Review(member.UserId, true));
                RuntimeUi.CreateButton("Reject", row.transform, "拒绝", 24, new Vector2(110f, 54f),
                    new Vector2(250f, -40f), () => Review(member.UserId, false));
                return;
            }

            RuntimeUi.CreateButton("Remove", row.transform, "移除", 24, new Vector2(120f, 54f),
                new Vector2(280f, 0f), () => RemoveMember(member.UserId));
        }

        // ============================== 排行榜 ==============================

        private void ShowLeaderboard()
        {
            if (string.IsNullOrEmpty(_currentId)) return;
            SetHeaderVisible(false);
            ClearActions();
            CompetitionReq.Leaderboard(_currentId, resp =>
            {
                ClearList();
                ClearActions();
                float y = -20f;
                AddActionButton("返回", new Vector2(-330f, 530f), () => OpenDetail(_currentId));
                AddText($"排行榜 · 比赛 {_currentId}", 32, RuntimeUi.ButtonAccent, ref y);

                if (resp.Entries.Count == 0)
                {
                    AddText("暂无排行数据", 28, RuntimeUi.MutedColor, ref y);
                }
                else
                {
                    foreach (var entry in resp.Entries)
                    {
                        var row = AddRow("Rank_" + entry.Rank, 96f, ref y);
                        AddTextTo(row, $"{entry.Rank}. {entry.Nickname}", 28, RuntimeUi.TextColor,
                            TextAnchor.MiddleLeft, new Vector2(380f, 40f), new Vector2(-190f, 0f));
                        AddTextTo(row, $"局数 {entry.Rounds}  胜 {entry.Wins}  净分 {entry.NetScore}",
                            24, RuntimeUi.MutedColor, TextAnchor.MiddleRight, new Vector2(380f, 40f),
                            new Vector2(200f, 0f));
                    }
                }

                ResizeList(y);
            }, OnError);
        }

        // ============================== 操作 ==============================

        private void OnCreate()
        {
            CompetitionReq.Create(resp =>
            {
                var id = resp.Competition != null ? resp.Competition.CompetitionId : string.Empty;
                SetFeedback($"创建成功：{id}");
                AppBootstrap.ShowToast($"比赛已创建：{id}");
                ShowList();
            }, OnError);
        }

        private void OnJoin()
        {
            var id = _joinInput != null ? _joinInput.text.Trim() : string.Empty;
            if (string.IsNullOrEmpty(id))
            {
                SetFeedback("请输入比赛 ID");
                return;
            }

            CompetitionReq.Apply(id, resp =>
            {
                SetFeedback(resp.Status == "active" ? "你已经是该比赛成员" : "申请已提交，等待房主审批");
                AppBootstrap.ShowToast(resp.Status == "active" ? "已加入比赛" : "申请已提交");
                ShowList();
            }, OnError);
        }

        private void Review(string userId, bool approve)
        {
            if (string.IsNullOrEmpty(_currentId)) return;
            CompetitionReq.Review(_currentId, userId, approve, resp =>
            {
                SetFeedback(approve ? "已同意申请" : "已拒绝申请");
                OpenDetail(_currentId);
            }, OnError);
        }

        private void RemoveMember(string userId)
        {
            if (string.IsNullOrEmpty(_currentId)) return;
            CompetitionReq.RemoveMember(_currentId, userId, resp =>
            {
                SetFeedback("已移除成员");
                OpenDetail(_currentId);
            }, OnError);
        }

        private void OnLeave()
        {
            if (string.IsNullOrEmpty(_currentId)) return;
            CompetitionReq.Leave(_currentId, resp =>
            {
                SetFeedback("已退出比赛");
                ShowList();
            }, OnError);
        }

        private void OnEndCompetition()
        {
            if (string.IsNullOrEmpty(_currentId)) return;
            CompetitionReq.End(_currentId, resp =>
            {
                SetFeedback("比赛已结束");
                ShowList();
            }, OnError);
        }

        // ============================== 列表构建 ==============================

        private void ClearList()
        {
            if (_listContent == null) return;
            for (int i = _listContent.childCount - 1; i >= 0; i--)
                RuntimeUi.Destroy(_listContent.GetChild(i).gameObject);
        }

        private void ResizeList(float y)
        {
            if (_listContent == null) return;
            // 严格按实际排版高度设置，避免内容下方出现大片空白和可拖动的假区间。
            _listContent.sizeDelta = new Vector2(0f, Mathf.Max(1f, -y + 32f));
            if (_scroll != null)
            {
                _scroll.StopMovement();
                Canvas.ForceUpdateCanvases();
                _scroll.verticalNormalizedPosition = 1f;
            }
        }

        private RectTransform AddRow(string name, float height, ref float y)
        {
            var row = RuntimeUi.CreateImage(name, _listContent, new Color(1f, 1f, 1f, 0.06f),
                new Vector2(800f, height), new Vector2(0f, y - height * 0.5f));
            row.rectTransform.anchorMin = new Vector2(0.5f, 1f);
            row.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            row.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            y -= height + 8f;
            return row.rectTransform;
        }

        private void AddText(string text, int size, Color color, ref float y)
        {
            // 单行放不下时自动换行，并按行数给足高度，避免长行被遮罩裁掉看不到结尾。
            const float width = 780f;
            float height = EstimateHeight(text, size, width);
            var label = RuntimeUi.CreateText("Line", _listContent, text, size, color, TextAnchor.MiddleLeft,
                new Vector2(width, height), new Vector2(0f, y - height * 0.5f), true);

            // 关键：必须锚在内容顶部，否则内容变高时文字会随中心点一起下移，最后几行会漂到内容矩形外、滑不到。
            var rect = label.rectTransform;
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(0f, y - height * 0.5f);

            label.verticalOverflow = VerticalWrapMode.Overflow;
            y -= height + 6f;
        }

        /// <summary>按字符宽度粗估换行后的行数，给文本留出足够高度。</summary>
        private static float EstimateHeight(string text, int size, float width)
        {
            if (string.IsNullOrEmpty(text)) return size + 10f;

            float used = 0f;
            int lines = 1;
            foreach (char c in text)
            {
                float w = c > 0x2E80 ? size : size * 0.56f;
                if (used + w > width)
                {
                    lines++;
                    used = w;
                }
                else
                {
                    used += w;
                }
            }
            return lines * (size + 8f) + 4f;
        }

        private static void AddTextTo(RectTransform row, string text, int size, Color color, TextAnchor anchor,
            Vector2 sizeDelta, Vector2 position)
        {
            var label = RuntimeUi.CreateText("Text", row, text, size, color, anchor, sizeDelta, position);
            // 固定宽度的单行文本用 Best Fit 自动缩字号，避免文字溢出被裁掉。
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 16;
            label.resizeTextMaxSize = size;
        }

        private RectTransform AddActionButton(string label, Vector2 position, System.Action action, Color? color = null)
        {
            return RuntimeUi.CreateButton("Action_" + label, _actionsRoot, label, 26, new Vector2(180f, 60f),
                position, action, color).GetComponent<RectTransform>();
        }

        private void ClearActions()
        {
            if (_actionsRoot == null) return;
            for (int i = _actionsRoot.childCount - 1; i >= 0; i--)
                RuntimeUi.Destroy(_actionsRoot.GetChild(i).gameObject);
        }

        private void SetHeaderVisible(bool visible)
        {
            if (_headerRoot != null) _headerRoot.gameObject.SetActive(visible);
        }

        private void SetFeedback(string message)
        {
            if (_feedback != null) _feedback.text = message ?? string.Empty;
        }

        private void OnError(string message)
        {
            SetFeedback(message);
            AppBootstrap.ShowToast(string.IsNullOrEmpty(message) ? "请求失败" : message);
        }

        private static string RoleName(string role)
        {
            switch (role)
            {
                case "owner": return "拥有者";
                case "member": return "成员";
                case "applicant": return "申请中";
                default: return string.IsNullOrEmpty(role) ? "-" : role;
            }
        }

        private static string StatusName(string status)
        {
            switch (status)
            {
                case "active": return "有效成员";
                case "pending": return "申请中";
                case "left": return "已退出";
                case "removed": return "已移除";
                case "rejected": return "已拒绝";
                default: return string.IsNullOrEmpty(status) ? "-" : status;
            }
        }
    }
}
