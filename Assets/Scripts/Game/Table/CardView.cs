using System;
using System.Collections;
using System.Collections.Generic;
using ChangPai.Proto;
using ChangPai.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ChangPai.Game
{
    /// <summary>
    /// 单张手牌：显示长牌牌面（大字 + 左上角标），支持点击选中与拖拽。
    /// 拖拽逻辑由 HandView 统一处理，本类只负责抛出事件与自身动画。
    /// </summary>
    public sealed class CardView : MonoBehaviour,
        IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        [SerializeField] private RectTransform rectTransform;
        [SerializeField] private Image background;
        [SerializeField] private GameObject faceRoot;
        [SerializeField] private Image backImage;
        //[SerializeField] private Text label;
        //[SerializeField] private Text cornerLabel;
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private Image faceImage;
        [SerializeField] private Text cornerText;
        [SerializeField] private Image winFrame;

        /// <summary>牌面图集档位：自己手牌 Mid、别人手牌 Min、Max 先入库暂不使用。</summary>
        public enum FaceSize
        {
            Mid = 0,
            Min = 1,
            Max = 2,
        }

        [SerializeField] private FaceSize faceSize = FaceSize.Mid;

        private static readonly Dictionary<string, Sprite> FaceSpriteCache = new Dictionary<string, Sprite>();

        private static readonly Color FrameNormal = new Color(1f, 1f, 1f, 0f);
        private static readonly Color FrameSelected = new Color(1f, 0.85f, 0.3f, 1f);
        private static readonly Color FrameRecommended = new Color(0.35f, 0.95f, 0.6f, 1f);

        private bool _recommended;

        private Text _cornerText;
        private Image _cornerTag;
        private RectTransform _recommendMarker;

        private Vector2 _homePosition;
        private float _homeRotation;
        private float _scale = 1f;
        private Coroutine _moveRoutine;
        private bool _dragging;
        private bool _suppressClick;

        public CardInfo Data { get; private set; }

        public bool Selected { get; private set; }

        /// <summary>手牌按槽位宽度缩放时的基础倍率；选中/拖拽放大仍在其基础上叠加。</summary>
        public float BaseScale { get; set; } = 1f;

        public RectTransform Rect =>
            rectTransform != null ? rectTransform : (rectTransform = transform as RectTransform);

        public Vector2 HomePosition => _homePosition;

        public event Action<CardView> Clicked;
        public event Action<CardView, PointerEventData> DragStarted;
        public event Action<CardView, PointerEventData> Dragging;
        public event Action<CardView, PointerEventData> DragEnded;

        private Vector2 SelectionLift => Selected && !_dragging ? new Vector2(0f, 22f) : Vector2.zero;

        private void Awake()
        {
            if (rectTransform == null) rectTransform = transform as RectTransform;
            if (canvasGroup == null) canvasGroup = GetComponent<CanvasGroup>();
            if (canvasGroup == null) canvasGroup = gameObject.AddComponent<CanvasGroup>();
        }

        private void OnDisable()
        {
            StopMove();
        }

        /// <summary>仅改绑同牌面的牌数据（用于服务端快照复用同面牌 Id 时保持现有视图不重建）。</summary>
        public void RebindData(CardInfo card)
        {
            Data = card;
        }

        /// <summary>绑定牌数据并刷新牌面。</summary>
        public void Bind(CardInfo card)
        {
            Data = card;
            Selected = false;
            _recommended = false;
            if (_recommendMarker != null) _recommendMarker.gameObject.SetActive(false);

            if (card != null && ChangPaiCard.TryFrom(card, out var model))
            {
                var sprite = LoadFaceSprite(model, faceSize);
                // 预制件没有牌面 Image 时必须回退到牌框+文字，否则整张牌没有任何可见内容
                bool hasArt = sprite != null && faceImage != null;

                if (faceImage != null)
                {
                    faceImage.sprite = sprite;
                    faceImage.enabled = hasArt;
                }

           

                if (background != null) background.enabled = !hasArt;
            }
            else
            {
                if (faceImage != null) faceImage.enabled = false;
                if (background != null) background.enabled = true;
            }

            if (background != null) background.color = Color.white;

            // 小号牌面配小号牌背，避免牌背被拉伸。
            if (backImage != null)
            {
                var backSprite = LoadBackSprite(faceSize);
                if (backSprite != null) backImage.sprite = backSprite;
            }

            SetFaceUp(true);
            ApplyTransform();
        }

        /// <summary>按点数/写法从 Resources/Cards/Faces 读取牌面图；缺失时返回 null，回退到文字牌面。</summary>
        private static Sprite LoadFaceSprite(ChangPaiCard model, FaceSize size)
        {
            string caseName = model.Case == ChangPaiCase.Large ? "Large" : "Small";
            string path = FaceFolder(size) + "Pai_" + caseName + "_" + (int)model.Rank;

            if (FaceSpriteCache.TryGetValue(path, out var cached)) return cached;

            var sprite = Resources.Load<Sprite>(path);
            FaceSpriteCache[path] = sprite;
            return sprite;
        }

        /// <summary>各档位对应的图集目录：Mid 沿用 Cards/Faces，Min/Max 放在子目录。</summary>
        private static string FaceFolder(FaceSize size)
        {
            switch (size)
            {
                case FaceSize.Min: return "Cards/Faces/Min/";
                case FaceSize.Max: return "Cards/Faces/Max/";
                default: return "Cards/Faces/";
            }
        }

        /// <summary>按档位取牌背图；Mid 返回 null，沿用预制件里配好的牌背。</summary>
        private static Sprite LoadBackSprite(FaceSize size)
        {
            if (size == FaceSize.Mid) return null;

            string path = FaceFolder(size) + "Pai_Back";
            if (FaceSpriteCache.TryGetValue(path, out var cached)) return cached;

            var sprite = Resources.Load<Sprite>(path);
            FaceSpriteCache[path] = sprite;
            return sprite;
        }

        /// <summary>切换牌面图集档位（需在 Bind 之前调用）。</summary>
        public void SetFaceSize(FaceSize size)
        {
            faceSize = size;
        }

        /// <summary>当前档位牌面的高宽比：Min=50×60、Max=114×330（竖长双牌面）、Mid=110×162。</summary>
        public float FaceAspect
        {
            get
            {
                switch (faceSize)
                {
                    case FaceSize.Min: return 60f / 50f;
                    case FaceSize.Max: return 330f / 114f;
                    default: return 162f / 110f;
                }
            }
        }

        public void SetFaceUp(bool faceUp)
        {
            if (faceRoot != null) faceRoot.SetActive(faceUp);
            if (backImage != null) backImage.gameObject.SetActive(!faceUp);
        }

        public void SetSelected(bool selected)
        {
            Selected = selected;
            if (_moveRoutine == null && !_dragging) ApplyTransform();
        }

        /// <summary>
        /// 牌面左上角角标：牌河用「打 / 翻」，副露用「碰 / 吃 / 招 / 垅 / 坎 / 比 / 源」。
        /// 「打 / 翻」用美术小签图（DiscardTagSmall / FlipTagSmall），其余用文字；
        /// 桌面上的牌会整体缩放，角标按屏幕像素大小显示。
        /// </summary>
        public void SetCorner(string text, Color color, float inverseScale = 1f)
        {
            if (string.IsNullOrEmpty(text))
            {
                ClearCorner();
                return;
            }

            string tagArt = CornerTagArt(text);
            if (tagArt != null && ShowCornerTag(tagArt))
            {
                if (_cornerText != null) _cornerText.gameObject.SetActive(false);
                return;
            }
            if (_cornerTag != null) _cornerTag.gameObject.SetActive(false);

            if (_cornerText == null)
            {
                _cornerText = cornerText;
                if (_cornerText == null)
                {
                    var existing = transform.Find("Corner");
                    if (existing != null) _cornerText = existing.GetComponent<Text>();
                }
                if (_cornerText == null)
                {
                    Debug.LogWarning("[CardView] 预制件缺少 Corner 节点");
                    return;
                }
            }

            float scale = Mathf.Max(0.01f, inverseScale);
            var cornerRect = (RectTransform)_cornerText.transform;
            cornerRect.anchoredPosition = new Vector2(1f * scale, -1f * scale);
            cornerRect.sizeDelta = new Vector2(14f * scale, 16f * scale);
            _cornerText.fontSize = Mathf.Max(8, Mathf.RoundToInt(14f * scale));
            _cornerText.text = text;
            _cornerText.color = color;
            _cornerText.gameObject.SetActive(true);
        }

        public void ClearCorner()
        {
            if (_cornerText != null) _cornerText.gameObject.SetActive(false);
            if (_cornerTag != null) _cornerTag.gameObject.SetActive(false);
        }

        /// <summary>小角标用图片的牌河标记：打 / 翻；其余角标继续用文字。</summary>
        private static string CornerTagArt(string text)
        {
            switch (text)
            {
                case "打": return "Deal/DiscardTagSmall";
                case "翻": return "Deal/FlipTagSmall";
                default: return null;
            }
        }

        /// <summary>在左上角显示美术小签（效果图尺寸 43.5×17.4 画布像素），找不到图返回 false 走文字兜底。</summary>
        private bool ShowCornerTag(string art)
        {
            var sprite = GameArt.Load(art);
            if (sprite == null) return false;

            if (_cornerTag == null)
            {
                var go = new GameObject("CornerTag", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(transform, false);
                var rt = (RectTransform)go.transform;
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 1f);
                rt.anchoredPosition = Vector2.zero;
                var img = go.GetComponent<Image>();
                img.raycastTarget = false;
                _cornerTag = img;
            }

            // 牌整体会被缩放，按实际缩放换算，保证小签在屏幕上大小一致。
            float cardScale = Mathf.Max(0.01f, Rect.localScale.x);
            _cornerTag.sprite = sprite;
            _cornerTag.color = Color.white;
            _cornerTag.rectTransform.sizeDelta = new Vector2(43.5f / cardScale, 17.4f / cardScale);
            _cornerTag.gameObject.SetActive(true);
            return true;
        }

        /// <summary>
        /// 胡牌张标记：在牌底垫一张比牌面大一圈的红底，画在牌面图下面，露出一圈红边。
        /// 红底来自 Card 预制件里的 WinFrame 节点，这里只控制显隐。
        /// </summary>
        public void SetWinFrame(bool on)
        {
            if (!on)
            {
                if (winFrame != null) winFrame.gameObject.SetActive(false);
                return;
            }

            if (winFrame == null)
            {
                var existing = transform.Find("WinFrame");
                if (existing != null) winFrame = existing.GetComponent<Image>();
                if (winFrame == null)
                {
                    Debug.LogWarning("[CardView] 预制件缺少 WinFrame 节点");
                    return;
                }
            }

            winFrame.gameObject.SetActive(true);
            winFrame.rectTransform.SetSiblingIndex(0);
        }


        /// <summary>服务端推荐打的牌：牌面右上角挂绿色向下箭头 + 金币标记（视频 29 秒手牌样式）。</summary>
        public void SetRecommended(bool recommended)
        {
            if (_recommended == recommended) return;
            _recommended = recommended;
            RefreshRecommendMarker();
        }

        private void RefreshRecommendMarker()
        {
            if (!_recommended)
            {
                if (_recommendMarker != null) _recommendMarker.gameObject.SetActive(false);
                return;
            }

            EnsureRecommendMarker();
            if (_recommendMarker == null) return;
            _recommendMarker.gameObject.SetActive(true);
            _recommendMarker.SetAsLastSibling();
        }

        /// <summary>
        /// 推荐出牌标记：挂在牌右上角，箭头朝下指向金币。
        /// 尺寸按 Card 预制件坐标系（128×188.5）换算，随牌整体缩放；只占牌面顶部可见区域，叠排时不被下面的牌盖住。
        /// </summary>
        private void EnsureRecommendMarker()
        {
            if (_recommendMarker != null) return;

            var rootGo = new GameObject("RecommendMarker", typeof(RectTransform));
            rootGo.layer = gameObject.layer;
            _recommendMarker = (RectTransform)rootGo.transform;
            _recommendMarker.SetParent(transform, false);
            _recommendMarker.anchorMin = new Vector2(1f, 1f);
            _recommendMarker.anchorMax = new Vector2(1f, 1f);
            _recommendMarker.pivot = new Vector2(1f, 1f);
            _recommendMarker.anchoredPosition = Vector2.zero;
            _recommendMarker.sizeDelta = Vector2.zero;

            var arrowSprite = GameArt.Load("Deal/ArrowRight");
            if (arrowSprite != null)
            {
                var arrow = CreateMarkerImage("Arrow", arrowSprite, new Vector2(-26.7f, -24.1f),
                    new Vector2(37.4f, 37.4f), new Color(0.22f, 0.95f, 0.25f, 1f));
                arrow.localRotation = Quaternion.Euler(0f, 0f, -90f);
            }

            var coinSprite = GameArt.Load("Deal/ScoreIcon");
            if (coinSprite != null)
            {
                CreateMarkerImage("Coin", coinSprite, new Vector2(-32.1f, -74.9f),
                    new Vector2(42.8f, 44.1f), new Color(1f, 0.84f, 0.35f, 1f));
            }
        }

        private RectTransform CreateMarkerImage(string nodeName, Sprite sprite, Vector2 position, Vector2 size, Color color)
        {
            var go = new GameObject(nodeName, typeof(RectTransform), typeof(Image));
            go.layer = gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(_recommendMarker, false);
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            var image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            image.preserveAspect = true;
            return rect;
        }


        public void SetScale(float scale)
        {
            _scale = scale;
            if (Rect != null) Rect.localScale = Vector3.one * (scale * BaseScale);
        }

        public void SetAlpha(float alpha)
        {
            if (canvasGroup != null) canvasGroup.alpha = alpha;
        }

        public void SetLayout(Vector2 position, float rotation = 0f, bool instant = false)
        {
            _homePosition = position;
            _homeRotation = rotation;

            if (instant || !isActiveAndEnabled)
            {
                StopMove();
                ApplyTransform();
                return;
            }

            MoveTo(position, rotation, 0.22f);
        }

        public void MoveTo(Vector2 position, float rotation, float duration)
        {
            _homePosition = position;
            _homeRotation = rotation;
            StopMove();

            if (!isActiveAndEnabled || duration <= 0f)
            {
                ApplyTransform();
                return;
            }

            _moveRoutine = StartCoroutine(MoveRoutine(duration));
        }

        /// <summary>
        /// 拖拽视觉：放大 + 上浮，结束后还原。
        /// </summary>
        public void SetDragVisual(bool dragging, float scale = 1.12f, float liftY = 32f)
        {
            if (dragging)
            {
                _scale = scale;
                if (Rect != null) Rect.localScale = Vector3.one * (_scale * BaseScale);
                if (canvasGroup != null) canvasGroup.alpha = 1f;
            }
            else
            {
                _scale = 1f;
                if (Rect != null) Rect.localScale = Vector3.one * BaseScale;
                if (canvasGroup != null) canvasGroup.alpha = 1f;
            }
        }

        /// <summary>
        /// 拖拽中过了分界线时给牌加红色外框提示。
        /// </summary>
        public void SetAboveLine(bool above)
        {
            if (!_dragging) return;
        }

        // ---- Unity 事件接口 ----

        public void OnPointerClick(PointerEventData eventData)
        {
            if (_suppressClick || _dragging) return;
            Clicked?.Invoke(this);
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            _suppressClick = true;
            _dragging = true;
            StopMove();

            if (canvasGroup != null) canvasGroup.blocksRaycasts = false;
            transform.SetAsLastSibling();
            DragStarted?.Invoke(this, eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            Dragging?.Invoke(this, eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            _dragging = false;
            if (canvasGroup != null) canvasGroup.blocksRaycasts = true;
            DragEnded?.Invoke(this, eventData);
            StartCoroutine(ResetSuppress());
        }

        private IEnumerator ResetSuppress()
        {
            yield return null;
            _suppressClick = false;
        }

        private IEnumerator MoveRoutine(float duration)
        {
            Vector2 from = Rect.anchoredPosition;
            float fromRotation = Rect.localEulerAngles.z;
            if (fromRotation > 180f) fromRotation -= 360f;

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                t = t * t * (3f - 2f * t); // smoothstep

                Vector2 target = _homePosition + SelectionLift;
                Rect.anchoredPosition = Vector2.LerpUnclamped(from, target, t);
                Rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.LerpUnclamped(fromRotation, _homeRotation, t));
                yield return null;
            }

            ApplyTransform();
            _moveRoutine = null;
        }

        private void ApplyTransform()
        {
            if (Rect == null) return;

            if (!_dragging) Rect.anchoredPosition = _homePosition + SelectionLift;
            Rect.localRotation = Quaternion.Euler(0f, 0f, _homeRotation);
            Rect.localScale = Vector3.one * (_scale * BaseScale);
        }

        private void StopMove()
        {
            if (_moveRoutine == null) return;
            StopCoroutine(_moveRoutine);
            _moveRoutine = null;
        }
    }
}
