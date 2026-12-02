// -----------------------------------------------------------------------------
// 自动生成：PanelScriptGenerator（预制件：Panel_Mail）
// 重新生成会覆盖本文件，请在此模板基础上补充业务逻辑。
// -----------------------------------------------------------------------------
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>
    /// MailPanel：由预制件 Panel_Mail 自动生成的面板脚本。
    /// 说明：在此补充界面用途与业务逻辑概述。
    /// </summary>
    public class MailPanel : UIPanel
    {
        /// <summary>控件：Panel/TitleBar/_txtTitle（Text），用途：待补充。</summary>
        private Text _titleText;
        /// <summary>控件：Panel/Content/_btnClaimAll（Button），用途：待补充。</summary>
        private Button _claimAllButton;

        /// <summary>初始化：获取界面控件引用，绑定基础交互。</summary>
        protected override void Awake()
        {
            base.Awake();

            _titleText = this.FindComponent<Text>("Panel/TitleBar/_txtTitle");
            _claimAllButton = this.FindComponent<Button>("Panel/Content/_btnClaimAll");
        }

        /// <summary>打开界面：刷新数据显示、绑定按钮事件。</summary>
        /// <param name="args">打开参数，可为 null。</param>
        protected override void OnOpen(object args)
        {
        }

        /// <summary>关闭界面：解绑事件、停止协程与计时器。</summary>
        protected override void OnClose()
        {
        }
    }
}
