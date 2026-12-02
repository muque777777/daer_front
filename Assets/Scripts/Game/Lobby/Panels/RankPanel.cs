using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>排行榜弹窗（占位数据）。控件运行时按层级查找。</summary>
    public sealed class RankPanel : UIPanel
    {
        private Text _myRankText;

        protected override void Awake()
        {
            base.Awake();
            _myRankText = this.FindComponent<Text>("Panel/Content/_txtMyRank");
        }

        protected override void OnOpen(object args)
        {
            if (_myRankText == null) return;

            var info = PlayerData.Info;
            _myRankText.text = info == null ? "我的排名：--" : $"我的排名：第 128 名   胜场 {info.WinCount}";
        }
    }
}
