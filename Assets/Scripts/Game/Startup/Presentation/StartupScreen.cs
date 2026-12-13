using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using GameLog = Game.Framework.Logger;

namespace Game
{
    /// <summary>AOT 启动展示；在资源系统和热更 DLL 就绪前工作。</summary>
    public sealed class StartupScreen : MonoBehaviour, IDisposable
    {
        private const float ProgressSmoothTime = .18f;
        private const float ProgressMaxSpeed = 2.2f;

        private TMP_Text message;
        private TMP_Text percent;
        private Image progress;
        private CanvasGroup group;
        private RectTransform safeArea;
        private bool disposed;
        private HotUpdateResult? completedResult;
        private float openedAt;
        private float completeAt = -1;
        private float displayedProgress;
        private float progressTarget;
        private float progressVelocity;
        private Rect previousSafeArea;

        /// <summary>创建直接读取热更单例进度的启动画面。无法创建时记录警告并返回空值。</summary>
        public static StartupScreen Open()
        {
            var font = Resources.Load<TMP_FontAsset>("Bootstrap/StartupFont") ?? TMP_Settings.defaultFontAsset;
            if (font == null)
            {
                GameLog.Warn("No startup font is available. Continuing without the startup screen.");
                return null;
            }

            var root = new GameObject("StartupScreen", typeof(RectTransform));
            DontDestroyOnLoad(root);
            var screen = root.AddComponent<StartupScreen>();
            try
            {
                screen.CreateInterface(font);
            }
            catch (Exception error)
            {
                screen.Dispose();
                GameLog.Warn("Could not open the startup screen: " + error.Message);
                return null;
            }
            return screen;
        }

        /// <summary>创建启动画面的背景、文字和进度条，应用布局后渲染初始状态。</summary>
        private void CreateInterface(TMP_FontAsset font)
        {
            openedAt = Time.unscaledTime;
            var backdropCamera = new GameObject("StartupBackdropCamera").AddComponent<Camera>();
            backdropCamera.transform.SetParent(transform, false);
            backdropCamera.clearFlags = CameraClearFlags.SolidColor;
            backdropCamera.backgroundColor = new Color(.035f, .075f, .105f);
            backdropCamera.cullingMask = 0;
            backdropCamera.depth = -100;
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = .5f;
            gameObject.AddComponent<GraphicRaycaster>();
            group = gameObject.AddComponent<CanvasGroup>();
            var back = Artwork("Background", transform, Vector2.zero, Vector2.one, "Bootstrap/PC/bg_pc");
            back.color = back.sprite == null ? new Color(.035f, .075f, .105f) : Color.white;
            var shade = Artwork("Shade", transform, Vector2.zero, new Vector2(1, .72f), "Bootstrap/PC/bottom_scrim");
            shade.color = shade.sprite == null ? new Color(.02f, .05f, .075f, .4f) : Color.white;
            safeArea = Area("SafeArea", transform, Vector2.zero, Vector2.one);
            Artwork("TitleOrnamentTop", safeArea, new Vector2(.34f, .74f), new Vector2(.66f, .83f), "Bootstrap/PC/title_ornament_top");
            Text("Title", .25f, .61f, .75f, .76f, 72, "GameStarter", font, new Color(.96f, .91f, .74f));
            Artwork("TitleOrnamentBottom", safeArea, new Vector2(.34f, .59f), new Vector2(.66f, .63f), "Bootstrap/PC/title_ornament_bottom");
            Text("Subtitle", .25f, .52f, .75f, .58f, 24, "正在检查并准备游戏内容", font, new Color(.95f, .91f, .80f));
            var track = Artwork("ProgressTrack", safeArea, new Vector2(.25f, .25f), new Vector2(.75f, .278f), "Bootstrap/PC/progress_track");
            track.type = Image.Type.Sliced;
            track.color = track.sprite == null ? new Color(.015f, .035f, .055f, .8f) : Color.white;
            progress = Area("Progress", track.transform, Vector2.zero, Vector2.one).gameObject.AddComponent<Image>();
            progress.sprite = LoadSprite("Bootstrap/PC/progress_fill");
            // 用九宫格改变宽度，完整保留左右圆角；Filled 会裁断右端圆角，形成尖角或直切口。
            progress.type = Image.Type.Sliced;
            progress.rectTransform.anchorMax = new Vector2(0, 1);
            progress.color = progress.sprite == null ? new Color(.90f, .72f, .35f) : Color.white;
            message = Text("Message", .25f, .28f, .68f, .34f, 23, "正在准备游戏", font, Color.white);
            percent = Text("Percent", .68f, .28f, .75f, .34f, 23, "0%", font, new Color(.96f, .84f, .52f));
            Text("Hint", .25f, .16f, .75f, .22f, 19, "更新完成后自动进入登录界面", font, new Color(.90f, .87f, .76f));
            ApplyLayout();
            Refresh();
        }

        /// <summary>按名称匹配已创建的控件，应用布局配置中的锚点和文字样式。</summary>
        private void ApplyLayout()
        {
            foreach (var widget in StartupArtwork.LoadLayout().widgets)
            {
                var target = safeArea.Find(widget.name) as RectTransform;
                if (target == null)
                {
                    continue;
                }

                target.anchorMin = new Vector2(widget.left, widget.bottom);
                target.anchorMax = new Vector2(widget.right, widget.top);
                var text = target.GetComponent<TMP_Text>();
                if (text == null)
                {
                    continue;
                }

                if (widget.size > 0)
                {
                    text.fontSize = widget.size;
                    text.fontSizeMax = widget.size;
                    text.fontSizeMin = widget.size * .65f;
                }

                if (!string.IsNullOrEmpty(widget.text))
                {
                    text.text = widget.text;
                }

                if (!string.IsNullOrEmpty(widget.color) && ColorUtility.TryParseHtmlString(widget.color, out var color))
                {
                    text.color = color;
                }
            }
        }

        /// <summary>每帧刷新启动状态和成功后的淡出动画。</summary>
        private void Update()
        {
            Refresh();
        }

        /// <summary>接收 GameEntry 的最终启动结果；成功时淡出，失败时显示原因，取消时直接关闭。</summary>
        public void Complete(HotUpdateResult result)
        {
            if (disposed)
            {
                return;
            }

            if (result == HotUpdateResult.Cancelled)
            {
                Dispose();
                return;
            }

            completedResult = result;
            Refresh();
        }

        /// <summary>读取管理器快照，显示步骤、下载或失败提示，并在成功淡出后关闭画面。</summary>
        private void Refresh()
        {
            if (disposed)
            {
                return;
            }

            if (previousSafeArea != Screen.safeArea && Screen.width > 0 && Screen.height > 0)
            {
                previousSafeArea = Screen.safeArea;
                safeArea.anchorMin = new Vector2(previousSafeArea.xMin / Screen.width, previousSafeArea.yMin / Screen.height);
                safeArea.anchorMax = new Vector2(previousSafeArea.xMax / Screen.width, previousSafeArea.yMax / Screen.height);
            }

            var state = HotUpdateManager.ReadStartup();
            bool ready = completedResult == HotUpdateResult.Ready;
            bool failed = completedResult == HotUpdateResult.ResourcesUnavailable || completedResult == HotUpdateResult.GameCodeUnavailable;
            bool downloading = !completedResult.HasValue && state.Downloading;
            float actualProgress = downloading && state.TotalBytes > 0
                ? (float)state.CompletedBytes / state.TotalBytes : state.Fraction;
            progressTarget = Mathf.Max(progressTarget, Mathf.Clamp01(ready ? 1 : actualProgress));
            displayedProgress = Mathf.SmoothDamp(displayedProgress, progressTarget, ref progressVelocity, ProgressSmoothTime, ProgressMaxSpeed,
                Time.unscaledDeltaTime);
            if (ready && displayedProgress >= .999f)
            {
                displayedProgress = 1;
                progressVelocity = 0;
            }

            progress.rectTransform.anchorMax = new Vector2(displayedProgress, 1);
            percent.text = Mathf.RoundToInt(displayedProgress * 100) + "%";
            message.text = downloading
                ? "更新资源  " + (state.CompletedBytes / 1048576f).ToString("0.0") + " / " + (state.TotalBytes / 1048576f).ToString("0.0") + " MB"
                : state.Message ?? "正在准备游戏";
            if (failed)
            {
                message.text = completedResult == HotUpdateResult.ResourcesUnavailable
                    ? "游戏资源不可用，请检查安装后重新启动。"
                    : "游戏代码启动失败，请重新启动。";
                percent.text = "";
                return;
            }

            if (ready && displayedProgress >= 1 && Time.unscaledTime - openedAt >= .45f)
            {
                if (completeAt < 0)
                {
                    completeAt = Time.unscaledTime;
                }

                group.alpha = 1 - Mathf.Clamp01((Time.unscaledTime - completeAt) / .25f);
                if (group.alpha <= 0)
                {
                    Dispose();
                }
            }
        }

        /// <summary>创建位于安全区内的自适应 TMP 文字控件。</summary>
        private TMP_Text Text(string label, float left, float bottom, float right, float top, int size, string value, TMP_FontAsset font, Color color)
        {
            var area = Area(label, safeArea, new Vector2(left, bottom), new Vector2(right, top));
            area.gameObject.SetActive(false);
            var text = area.gameObject.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.fontSize = size;
            text.enableAutoSizing = true;
            text.fontSizeMin = size * .65f;
            text.fontSizeMax = size;
            text.color = color;
            text.text = value;
            text.raycastTarget = false;
            area.gameObject.SetActive(true);
            return text;
        }

        /// <summary>从内置 Resources 创建启动图片；资源缺失时保留可由调用方着色的空 Image。</summary>
        private static Image Artwork(string label, Transform parent, Vector2 minimum, Vector2 maximum, string resourcePath)
        {
            var image = Area(label, parent, minimum, maximum).gameObject.AddComponent<Image>();
            image.sprite = LoadSprite(resourcePath);
            image.raycastTarget = false;
            return image;
        }

        /// <summary>兼容单 Sprite 和裁剪为单个子 Sprite 的启动图片导入方式。</summary>
        private static Sprite LoadSprite(string resourcePath)
        {
            var sprite = Resources.Load<Sprite>(resourcePath);
            if (sprite != null)
            {
                return sprite;
            }

            var sprites = Resources.LoadAll<Sprite>(resourcePath);
            return sprites.Length > 0 ? sprites[0] : null;
        }

        /// <summary>在父节点内按归一化锚点创建零偏移矩形。</summary>
        private static RectTransform Area(string label, Transform parent, Vector2 minimum, Vector2 maximum)
        {
            var area = new GameObject(label, typeof(RectTransform)).GetComponent<RectTransform>();
            area.SetParent(parent, false);
            area.anchorMin = minimum;
            area.anchorMax = maximum;
            area.offsetMin = Vector2.zero;
            area.offsetMax = Vector2.zero;
            return area;
        }

        /// <summary>关闭启动画面，销毁由画面持有的运行时背景和根对象。</summary>
        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        /// <summary>当 Unity 直接销毁画面时补释放仍由它持有的背景纹理。</summary>
        private void OnDestroy()
        {
            disposed = true;
        }
    }
}
