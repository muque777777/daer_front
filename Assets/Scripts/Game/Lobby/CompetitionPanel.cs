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
    /// 界面骨架与列表行模板由 Panel_Competition 预制件提供。
    /// </summary>
    public sealed class CompetitionPanel : UIPanel
    {
        private static readonly Color TextColor = new Color32(0xF2, 0xF2, 0xE8, 0xFF);
        private static readonly Color MutedColor = new Color32(0x9F, 0xB8, 0xAE, 0xFF);
        private static readonly Color AccentColor = new Color32(0xD8, 0xB8, 0x65, 0xFF);
        private static readonly Color ButtonColor = new Color32(0x1F, 0x6F, 0x5B, 0xFF);

        private RectTransform _headerRoot;
        private RectTransform _actionsRoot;
        private Text _feedback;
        private InputField _joinInput;
        private ScrollRect _scroll;
        private RectTransform _listContent;

        private RectTransform _textLineTemplate;
        private Button _actionButtonTemplate;
        private RectTransform _summaryRowTemplate;
        private RectTransform _memberRowTemplate;
        private RectTransform _rankRowTemplate;

        private string _currentId;
        private Api.CompetitionDetail _detail;

        protected override void Awake()
        {
            base.Awake();

            _headerRoot = this.FindComponent<RectTransform>("Panel/Content/Header");
            _actionsRoot = this.FindComponent<RectTransform>("Panel/Content/Actions");
            _feedback = this.FindComponent<Text>("Panel/Content/Header/_txtFeedback");
            _joinInput = this.FindComponent<InputField>("Panel/Content/Header/_joinInput");
            _scroll = this.FindComponent<ScrollRect>("Panel/Content/CompetitionScroll");
            _listContent = this.FindComponent<RectTransform>("Panel/Content/CompetitionScroll/Viewport/Content");

            _textLineTemplate = this.FindComponent<RectTransform>("Templates/TextLine");
            _actionButtonTemplate = this.FindComponent<Button>("Templates/ActionButton");
            _summaryRowTemplate = this.FindComponent<RectTransform>("Templates/SummaryRow");
            _memberRowTemplate = this.FindComponent<RectTransform>("Templates/MemberRow");
            _rankRowTemplate = this.FindComponent<RectTransform>("Templates/RankRow");

            BindButton("Panel/Content/Header/_btnJoin", OnJoin);
            BindButton("Panel/Content/Header/_btnCreate", OnCreate);
            BindButton("Panel/Content/Header/_btnRefresh", ShowList);

            if (_listContent == null || _scroll == null || _textLineTemplate == null || _actionButtonTemplate == null
                || _summaryRowTemplate == null || _memberRowTemplate == null || _rankRowTemplate == null)
                Debug.LogError("[CompetitionPanel] 未在 Panel_Competition 预制件中找到所需节点，请检查预制件配置");
        }

        private void BindButton(string path, UnityEngine.Events.UnityAction action)
        {
            var button = this.FindComponent<Button>(path);
            if (button != null) button.onClick.AddListener(action);
        }

        protected override void OnOpen(object args)
        {
            _currentId = null;
            _detail = null;
            ShowList();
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
                    AddText("暂无比赛，点击「创建比赛」新建一个", 28, MutedColor, ref y);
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
            var row = InstantiateRow("Comp_" + item.CompetitionId, _summaryRowTemplate, 140f, ref y);

            var title = row.FindComponent<Text>("_txtTitle");
            if (title != null) title.text = $"比赛 {item.CompetitionId}";

            var meta = row.FindComponent<Text>("_txtMeta");
            if (meta != null) meta.text = $"我的身份：{RoleName(item.MyRole)}    成员 {item.MemberCount}";

            var pending = row.FindComponent<Text>("_txtPending");
            if (pending != null)
            {
                pending.gameObject.SetActive(item.PendingCount > 0);
                pending.text = $"待审批 {item.PendingCount}";
            }

            var open = row.FindComponent<Button>("_btnOpen");
            if (open != null) open.onClick.AddListener(() => OpenDetail(item.CompetitionId));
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

            AddText($"比赛 {summary.CompetitionId}", 34, TextColor, ref y);
            AddText($"我的身份：{RoleName(summary.MyRole)}    成员 {summary.MemberCount}    待审批 {summary.PendingCount}",
                26, MutedColor, ref y);

            if (summary.MyRole == "owner")
            {
                AddActionButton("排行榜", new Vector2(-80f, 530f), ShowLeaderboard);
                AddActionButton("结束比赛", new Vector2(130f, 530f), OnEndCompetition, AccentColor);
            }
            else if (summary.MyRole == "member")
            {
                AddActionButton("退出比赛", new Vector2(130f, 530f), OnLeave);
            }

            AddText("成员", 30, AccentColor, ref y);
            foreach (var member in _detail.Members)
                AddMemberRow(member, true, ref y);

            if (_detail.Pending.Count > 0)
            {
                AddText("待审批申请", 30, AccentColor, ref y);
                foreach (var member in _detail.Pending)
                    AddMemberRow(member, false, ref y);
            }

            ResizeList(y);
        }

        private void AddMemberRow(Api.CompetitionMember member, bool inMembers, ref float y)
        {
            var row = InstantiateRow("Member_" + member.UserId, _memberRowTemplate, 120f, ref y);

            var nameLabel = row.FindComponent<Text>("_txtName");
            if (nameLabel != null)
                nameLabel.text = string.IsNullOrEmpty(member.Nickname) ? member.UserId : member.Nickname;

            var statusLabel = row.FindComponent<Text>("_txtStatus");
            if (statusLabel != null)
                statusLabel.text = inMembers ? StatusName(member.Status) : "申请中";

            var approve = row.FindComponent<Button>("_btnApprove");
            var reject = row.FindComponent<Button>("_btnReject");
            var remove = row.FindComponent<Button>("_btnRemove");
            if (approve != null) approve.gameObject.SetActive(false);
            if (reject != null) reject.gameObject.SetActive(false);
            if (remove != null) remove.gameObject.SetActive(false);

            if (_detail == null || _detail.Summary == null || _detail.Summary.MyRole != "owner") return;
            if (inMembers && member.Status != "active") return;
            if (!inMembers)
            {
                if (approve != null)
                {
                    approve.gameObject.SetActive(true);
                    approve.onClick.AddListener(() => Review(member.UserId, true));
                }
                if (reject != null)
                {
                    reject.gameObject.SetActive(true);
                    reject.onClick.AddListener(() => Review(member.UserId, false));
                }
                return;
            }

            if (remove != null)
            {
                remove.gameObject.SetActive(true);
                remove.onClick.AddListener(() => RemoveMember(member.UserId));
            }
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
                AddText($"排行榜 · 比赛 {_currentId}", 32, AccentColor, ref y);

                if (resp.Entries.Count == 0)
                {
                    AddText("暂无排行数据", 28, MutedColor, ref y);
                }
                else
                {
                    foreach (var entry in resp.Entries)
                    {
                        var row = InstantiateRow("Rank_" + entry.Rank, _rankRowTemplate, 96f, ref y);
                        var rankLabel = row.FindComponent<Text>("_txtRank");
                        if (rankLabel != null) rankLabel.text = $"{entry.Rank}. {entry.Nickname}";
                        var metaLabel = row.FindComponent<Text>("_txtMeta");
                        if (metaLabel != null)
                            metaLabel.text = $"局数 {entry.Rounds}  胜 {entry.Wins}  净分 {entry.NetScore}";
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
                Destroy(_listContent.GetChild(i).gameObject);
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

        private RectTransform InstantiateRow(string name, RectTransform template, float height, ref float y)
        {
            var row = Instantiate(template, _listContent, false);
            row.name = name;
            row.gameObject.SetActive(true);
            row.anchorMin = new Vector2(0.5f, 1f);
            row.anchorMax = new Vector2(0.5f, 1f);
            row.pivot = new Vector2(0.5f, 0.5f);
            row.anchoredPosition = new Vector2(0f, y - height * 0.5f);
            y -= height + 8f;
            return row;
        }

        private void AddText(string text, int size, Color color, ref float y)
        {
            // 单行放不下时自动换行，并按行数给足高度，避免长行被遮罩裁掉看不到结尾。
            const float width = 780f;
            float height = EstimateHeight(text, size, width);
            var label = Instantiate(_textLineTemplate, _listContent, false);
            label.name = "Line";
            label.gameObject.SetActive(true);
            label.anchorMin = new Vector2(0.5f, 1f);
            label.anchorMax = new Vector2(0.5f, 1f);
            label.pivot = new Vector2(0.5f, 0.5f);
            label.sizeDelta = new Vector2(width, height);
            label.anchoredPosition = new Vector2(0f, y - height * 0.5f);

            var textComp = label.GetComponent<Text>();
            if (textComp != null)
            {
                textComp.text = text;
                textComp.fontSize = size;
                textComp.color = color;
                textComp.verticalOverflow = VerticalWrapMode.Overflow;
            }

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

        private RectTransform AddActionButton(string label, Vector2 position, System.Action action, Color? color = null)
        {
            // 操作按钮浮在列表之上，避免被滚动区域视口挡住点击。
            if (_actionsRoot != null) _actionsRoot.SetAsLastSibling();
            var button = Instantiate(_actionButtonTemplate, _actionsRoot, false);
            button.name = "Action_" + label;
            button.gameObject.SetActive(true);
            var rect = button.GetComponent<RectTransform>();
            rect.anchoredPosition = position;
            var caption = button.FindButtonLabel();
            if (caption != null) caption.text = label;
            var image = button.GetComponent<Image>();
            if (image != null) image.color = color ?? ButtonColor;
            button.onClick.AddListener(() => action?.Invoke());
            return rect;
        }

        private void ClearActions()
        {
            if (_actionsRoot == null) return;
            for (int i = _actionsRoot.childCount - 1; i >= 0; i--)
                Destroy(_actionsRoot.GetChild(i).gameObject);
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
