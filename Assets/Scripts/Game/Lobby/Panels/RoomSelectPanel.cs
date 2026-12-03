using ChangPai.Core;
using ChangPai.Net;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>
    /// 选场界面：左侧玩法选择，右侧场次选择，底部快速开始。
    /// 控件运行时按层级查找；场景数据集中在 Rooms 中，选中后由 LobbyReq 发起创建房间请求。
    /// </summary>
    public sealed class RoomSelectPanel : UIPanel
    {
        private sealed class RoomInfo
        {
            public readonly string Name;
            public readonly int BaseScore;
            public readonly string Players;
            public readonly string Range;
            public readonly Color CardColor;

            public RoomInfo(string name, int baseScore, string players, string range, Color cardColor)
            {
                Name = name;
                BaseScore = baseScore;
                Players = players;
                Range = range;
                CardColor = cardColor;
            }

            public Color HighlightColor => Color.Lerp(CardColor, Color.white, 0.18f);
        }

        private static readonly string[] ModeNames = { "常德跑胡子", "十三张", "抓二游", "天地大贰" };

        private static readonly RoomInfo[] Rooms =
        {
            new RoomInfo("初级场", 200, "39200", "1千~2万", new Color32(0x6C, 0xC7, 0xDC, 0xFF)),
            new RoomInfo("中级场", 500, "15402", "5千~5万", new Color32(0x77, 0xC0, 0x6F, 0xFF)),
            new RoomInfo("高级场", 1000, "11202", "2万~20万", new Color32(0x6F, 0x9F, 0xDE, 0xFF)),
            new RoomInfo("专家场", 2000, "8032", "5万~50万", new Color32(0x9B, 0x8C, 0xE0, 0xFF)),
        };

        private static readonly Color ModeSelectedColor = new Color32(0x57, 0xC2, 0xB4, 0xFF);
        private static readonly Color ModeNormalColor = new Color32(0xF8, 0xF0, 0xDD, 0xFF);
        private static readonly Color ModeSelectedText = new Color32(0xFF, 0xFF, 0xFF, 0xFF);
        private static readonly Color ModeNormalText = new Color32(0x2F, 0x6E, 0x63, 0xFF);

        private readonly Button[] _modeButtons = new Button[ModeNames.Length];
        private readonly Text[] _modeLabels = new Text[ModeNames.Length];
        private readonly Button[] _roomButtons = new Button[Rooms.Length];
        private readonly Text[] _roomNameTexts = new Text[Rooms.Length];
        private readonly Text[] _roomScoreTexts = new Text[Rooms.Length];
        private readonly Text[] _roomPlayerTexts = new Text[Rooms.Length];
        private readonly Text[] _roomRangeTexts = new Text[Rooms.Length];
        private readonly Text[] _chosenTexts = new Text[Rooms.Length];

        private Text _tipText;
        private Text _startLabel;
        private int _modeIndex;
        private int _roomIndex;

        private int SelectedScore => Rooms[_roomIndex].BaseScore;

        protected override void Awake()
        {
            base.Awake();

            for (int i = 0; i < _modeButtons.Length; i++)
            {
                _modeButtons[i] = this.FindComponent<Button>($"Panel/Content/ModeRail/_btnMode{i}");
                _modeLabels[i] = this.FindComponent<Text>($"Panel/Content/ModeRail/_btnMode{i}/Label");
                if (_modeButtons[i] == null) continue;

                int index = i;
                _modeButtons[i].onClick.AddListener(() => SelectMode(index));
            }

            for (int i = 0; i < _roomButtons.Length; i++)
            {
                string path = $"Panel/Content/RoomList/_btnRoom{i}";
                _roomButtons[i] = this.FindComponent<Button>(path);
                _roomNameTexts[i] = this.FindComponent<Text>(path + "/_txtName");
                _roomScoreTexts[i] = this.FindComponent<Text>(path + "/_txtScore");
                _roomPlayerTexts[i] = this.FindComponent<Text>(path + "/_txtPlayers");
                _roomRangeTexts[i] = this.FindComponent<Text>(path + "/_txtRange");
                _chosenTexts[i] = this.FindComponent<Text>(path + "/_txtChosen");

                if (_roomButtons[i] == null) continue;

                int index = i;
                _roomButtons[i].onClick.AddListener(() => SelectRoom(index));
            }

            _tipText = this.FindComponent<Text>("Panel/Content/_txtTip");

            var startButton = this.FindComponent<Button>("Panel/Content/_btnStart");
            if (startButton != null)
            {
                _startLabel = startButton.FindButtonLabel();
                startButton.onClick.AddListener(OnStartClicked);
            }
        }

        protected override void OnOpen(object args)
        {
            int mode = args is int index ? index : 0;
            SelectMode(Mathf.Clamp(mode, 0, ModeNames.Length - 1));
            SelectRoom(0);
        }

        private void SelectMode(int index)
        {
            _modeIndex = index;

            for (int i = 0; i < _modeButtons.Length; i++)
            {
                if (_modeButtons[i] == null) continue;

                var image = _modeButtons[i].GetComponent<Image>();
                if (image != null)
                    image.color = i == index ? ModeSelectedColor : ModeNormalColor;

                var label = _modeLabels[i];
                if (label != null)
                    label.color = i == index ? ModeSelectedText : ModeNormalText;
            }

            RefreshTip();
        }

        private void SelectRoom(int index)
        {
            _roomIndex = index;

            for (int i = 0; i < _roomButtons.Length; i++)
            {
                var room = Rooms[i];

                if (_roomButtons[i] != null)
                {
                    var image = _roomButtons[i].GetComponent<Image>();
                    if (image != null)
                        image.color = i == index ? room.HighlightColor : room.CardColor;
                }

                if (_roomNameTexts[i] != null) _roomNameTexts[i].text = room.Name;
                if (_roomScoreTexts[i] != null) _roomScoreTexts[i].text = room.BaseScore.ToString();
                if (_roomPlayerTexts[i] != null) _roomPlayerTexts[i].text = $"人数 {room.Players}";
                if (_roomRangeTexts[i] != null) _roomRangeTexts[i].text = room.Range;
                if (_chosenTexts[i] != null) _chosenTexts[i].gameObject.SetActive(i == index);
            }

            RefreshTip();
        }

        private void RefreshTip()
        {
            string mode = ModeNames[_modeIndex];
            var room = Rooms[_roomIndex];

            if (_tipText != null)
                _tipText.text = $"当前选择：{mode} · {room.Name}    底分 {room.BaseScore}";

            if (_startLabel != null)
                _startLabel.text = $"快速开始\n{mode} · {room.Name}";
        }

        private void OnStartClicked()
        {
            LobbyReq.CreateRoom(SelectedScore, onError: AppBootstrap.ShowToast);
            Close();
        }
    }
}
