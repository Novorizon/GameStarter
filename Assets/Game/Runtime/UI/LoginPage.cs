using System;
using System.Threading.Tasks;
using TMPro;
using UI;
using UnityEngine;
using UnityEngine.UI;

namespace Game
{
    /// <summary>PC 登录页。当前不验证账号，任一登录按钮都会进入 Rabbit 展示场景。</summary>
    public sealed class LoginPage : UIPage
    {
        [SerializeField] private Sprite background;
        [SerializeField] private Sprite bottomScrim;
        [SerializeField] private Sprite ornamentTop;
        [SerializeField] private Sprite ornamentBottom;
        [SerializeField] private Sprite buttonGold;
        [SerializeField] private Sprite buttonWhite;
        [SerializeField] private Sprite buttonFacebook;
        [SerializeField] private Sprite buttonUtility;
        [SerializeField] private Sprite accountIcon;
        [SerializeField] private Sprite googleIcon;
        [SerializeField] private Sprite facebookIcon;
        [SerializeField] private Sprite appleIcon;
        [SerializeField] private Sprite settingsIcon;
        [SerializeField] private Sprite supportIcon;
        [SerializeField] private Sprite checkboxFrame;
        [SerializeField] private Sprite checkmark;

        private TMP_Text status;
        private GameObject checkmarkObject;
        private bool agreementAccepted;
        private bool entering;

        /// <summary>使用序列化美术资源创建一次响应式 PC 登录界面。</summary>
        protected override void OnCreate()
        {
            var root = (RectTransform)transform;
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = Vector2.zero;
            root.offsetMax = Vector2.zero;

            AddImage("Background", root, Vector2.zero, Vector2.one, background, Image.Type.Simple, Color.white);
            AddImage("BottomScrim", root, Vector2.zero, new Vector2(1, .72f), bottomScrim, Image.Type.Simple, Color.white);

            var header = Area("Header", root, new Vector2(.27f, .66f), new Vector2(.73f, .94f));
            AddImage("TopOrnament", header, new Vector2(.18f, .72f), new Vector2(.82f, 1), ornamentTop, Image.Type.Simple, Color.white);
            Text("Title", header, new Vector2(0, .30f), new Vector2(1, .75f), 68, "GameStarter", new Color(.96f, .91f, .74f), FontStyles.Bold);
            AddImage("BottomOrnament", header, new Vector2(.16f, .17f), new Vector2(.84f, .36f), ornamentBottom, Image.Type.Simple, Color.white);

            Button("Settings", root, new Vector2(.78f, .89f), new Vector2(.875f, .95f), "设置", buttonUtility, settingsIcon, Color.white, ShowSettings);
            Button("Support", root, new Vector2(.88f, .89f), new Vector2(.975f, .95f), "客服", buttonUtility, supportIcon, Color.white, ShowSupport);

            Button("Account", root, new Vector2(.245f, .35f), new Vector2(.495f, .425f), "账号登录", buttonGold, accountIcon,
                new Color(.06f, .16f, .12f), EnterGame);
            Button("Google", root, new Vector2(.505f, .35f), new Vector2(.755f, .425f), "Google 登录", buttonWhite, googleIcon,
                new Color(.11f, .11f, .11f), EnterGame);
            Button("Facebook", root, new Vector2(.245f, .26f), new Vector2(.495f, .335f), "Facebook 登录", buttonFacebook, facebookIcon, Color.white,
                EnterGame);
            Button("Apple", root, new Vector2(.505f, .26f), new Vector2(.755f, .335f), "Apple 登录", buttonWhite, appleIcon,
                new Color(.11f, .11f, .11f), EnterGame);

            var agreement = Area("Agreement", root, new Vector2(.31f, .17f), new Vector2(.69f, .225f));
            var checkbox = Area("Checkbox", agreement, new Vector2(0, .16f), new Vector2(.08f, .84f));
            var checkboxImage = AddImage("Frame", checkbox, Vector2.zero, Vector2.one, checkboxFrame, Image.Type.Simple,
                new Color(.95f, .90f, .75f));
            checkboxImage.raycastTarget = true;
            checkmarkObject = AddImage("Checkmark", checkbox, new Vector2(.16f, .16f), new Vector2(.84f, .84f), checkmark, Image.Type.Simple,
                new Color(.95f, .90f, .75f)).gameObject;
            var checkboxButton = checkbox.gameObject.AddComponent<Button>();
            checkboxButton.targetGraphic = checkboxImage;
            checkboxButton.onClick.AddListener(ToggleAgreement);
            Text("AgreementText", agreement, new Vector2(.09f, 0), Vector2.one, 20, "我已阅读并同意《用户协议》和《隐私政策》", new Color(.95f, .91f, .80f),
                FontStyles.Normal, TextAlignmentOptions.MidlineLeft);

            status = Text("Status", root, new Vector2(.31f, .115f), new Vector2(.69f, .165f), 20, "选择登录方式进入游戏", new Color(.95f, .91f, .80f));
            Text("Version", root, new Vector2(.025f, .025f), new Vector2(.25f, .075f), 17, "版本 " + Application.version,
                new Color(.82f, .82f, .76f), FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
            UpdateAgreement();
        }

        /// <summary>每次显示登录页时恢复可交互状态。</summary>
        protected override void OnOpen(object args)
        {
            entering = false;
            if (status != null)
            {
                status.text = "选择登录方式进入游戏";
            }
        }

        /// <summary>切换协议勾选状态；演示版不以此阻断登录。</summary>
        private void ToggleAgreement()
        {
            agreementAccepted = !agreementAccepted;
            UpdateAgreement();
        }

        /// <summary>刷新协议勾选图标。</summary>
        private void UpdateAgreement()
        {
            if (checkmarkObject != null)
            {
                checkmarkObject.SetActive(agreementAccepted);
            }
        }

        /// <summary>设置按钮当前只给出提示，后续可替换为设置弹窗。</summary>
        private void ShowSettings()
        {
            status.text = "设置功能将在正式游戏中开放";
        }

        /// <summary>客服按钮当前只给出提示，后续可替换为客服弹窗。</summary>
        private void ShowSupport()
        {
            status.text = "客服功能将在正式游戏中开放";
        }

        /// <summary>响应任一登录按钮，不发送账号请求，直接进入模型展示场景。</summary>
        private void EnterGame()
        {
            if (!entering)
            {
                _ = EnterGameAsync();
            }
        }

        /// <summary>等待 Rabbit 场景准备完成后关闭登录页。</summary>
        private async Task EnterGameAsync()
        {
            entering = true;
            status.text = "正在进入游戏";
            try
            {
                bool ready = await RabbitShowcase.EnterAsync(OpenToken);
                if (ready)
                {
                    UIManager.Pages?.Pop(UICloseReason.Programmatic);
                    return;
                }

                if (!OpenToken.IsCancellationRequested)
                {
                    status.text = "场景资源不可用，请重试";
                    entering = false;
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                if (!OpenToken.IsCancellationRequested)
                {
                    status.text = "无法进入游戏，请重试";
                    entering = false;
                }
            }
        }

        /// <summary>创建带背景、图标和文字的登录按钮。</summary>
        private static Button Button(string name, Transform parent, Vector2 minimum, Vector2 maximum, string label, Sprite backgroundSprite, Sprite icon,
            Color textColor, UnityEngine.Events.UnityAction action)
        {
            var area = Area(name, parent, minimum, maximum);
            var image = area.gameObject.AddComponent<Image>();
            image.sprite = backgroundSprite;
            image.type = Image.Type.Simple;
            image.preserveAspect = true;
            image.raycastTarget = true;
            var button = area.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.highlightedColor = new Color(1, 1, 1, .92f);
            colors.pressedColor = new Color(.82f, .82f, .82f, 1);
            button.colors = colors;
            button.onClick.AddListener(action);
            AddImage("Icon", area, new Vector2(.07f, .18f), new Vector2(.25f, .82f), icon, Image.Type.Simple, Color.white).preserveAspect = true;
            Text("Label", area, new Vector2(.25f, .08f), new Vector2(.95f, .92f), 24, label, textColor, FontStyles.Bold);
            return button;
        }

        /// <summary>创建图片控件。</summary>
        private static Image AddImage(string name, Transform parent, Vector2 minimum, Vector2 maximum, Sprite sprite, Image.Type type, Color color)
        {
            var image = Area(name, parent, minimum, maximum).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.type = type;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>创建 TMP 文本控件。</summary>
        private static TMP_Text Text(string name, Transform parent, Vector2 minimum, Vector2 maximum, int size, string value, Color color,
            FontStyles style = FontStyles.Normal, TextAlignmentOptions alignment = TextAlignmentOptions.Center)
        {
            var text = Area(name, parent, minimum, maximum).gameObject.AddComponent<TextMeshProUGUI>();
            text.font = Resources.Load<TMP_FontAsset>("Bootstrap/StartupFont") ?? TMP_Settings.defaultFontAsset;
            text.fontSize = size;
            text.enableAutoSizing = true;
            text.fontSizeMin = size * .7f;
            text.fontSizeMax = size;
            text.fontStyle = style;
            text.alignment = alignment;
            text.color = color;
            text.text = value;
            text.raycastTarget = false;
            return text;
        }

        /// <summary>创建归一化锚点矩形。</summary>
        private static RectTransform Area(string name, Transform parent, Vector2 minimum, Vector2 maximum)
        {
            var area = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            area.SetParent(parent, false);
            area.anchorMin = minimum;
            area.anchorMax = maximum;
            area.offsetMin = Vector2.zero;
            area.offsetMax = Vector2.zero;
            return area;
        }
    }
}
