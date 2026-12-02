using ChangPai.UI;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>公告弹窗。控件运行时按层级查找。</summary>
    public sealed class NoticePanel : UIPanel
    {
        private Text _contentText;

        protected override void Awake()
        {
            base.Awake();
            _contentText = this.FindComponent<Text>("Panel/Content/_txtBody");
        }

        public void SetContent(string content)
        {
            if (_contentText != null)
                _contentText.text = string.IsNullOrEmpty(content) ? "暂无公告" : content;
        }

        protected override void OnOpen(object args)
        {
            SetContent(args as string);
        }
    }
}
