using System;
using System.Globalization;
using UnityEngine;
using TMPro;

namespace Game.Framework.Localization.UGUI
{
    /// <summary>提供已本地化文本的实现。</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(TextMeshProUGUI))]
    public sealed class LocalizedText : MonoBehaviour
    {
        /// <summary>表示已本地化文本中的语言字体。</summary>
        [Serializable]
        public sealed class LanguageFont
        {
            public string language;
            public TMP_FontAsset font;
        }

        [SerializeField] private string key;
        [SerializeField] private LanguageFont[] fonts = Array.Empty<LanguageFont>();
        private LocalizationManager manager;
        private TMP_Text target;
        private TMP_FontAsset originalFont;
        private bool capturedFont, subscribed;
        private object[] arguments;

        /// <summary>绑定已本地化文本。</summary>
        public void Bind(LocalizationManager service, string translationKey, params object[] formatArguments)
        {
            if (service == null)
            {
                Debug.LogWarning("LocalizedText needs a localization service.");
                return;
            }

            Unsubscribe();
            manager = service;
            key = translationKey;
            arguments = formatArguments == null || formatArguments.Length == 0 ? null : (object[])formatArguments.Clone();
            Subscribe();
            Refresh();
        }

        /// <summary>刷新已本地化文本。</summary>
        public void Refresh()
        {
            if (manager == null || !manager.IsInitialized || string.IsNullOrEmpty(key))
            {
                return;
            }

            if (target == null)
            {
                target = GetComponent<TMP_Text>();
                if (target == null)
                {
                    Debug.LogWarning("LocalizedText requires a TMP text component.");
                    return;
                }
            }

            if (!capturedFont)
            {
                originalFont = target.font;
                capturedFont = true;
            }

            TMP_FontAsset selected = originalFont;
            bool matched = false;
            var culture = CultureInfo.GetCultureInfo(manager.Language);
            while (culture.Name.Length != 0)
            {
                foreach (var entry in fonts)
                {
                    if (entry != null && entry.font != null && string.Equals(entry.language, culture.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        selected = entry.font;
                        matched = true;
                        break;
                    }
                }

                if (matched)
                {
                    break;
                }

                culture = culture.Parent;
            }

            string text;
            try
            {
                text = arguments == null ? manager.Get(key) : manager.Format(key, arguments);
            }
            catch (FormatException error)
            {
                // 一个翻译模板损坏时仍可显示文本，并继续刷新其他组件。
                Debug.LogException(error);
                text = manager.Get(key);
            }

            target.font = selected;
            target.text = text;
        }

        /// <summary>响应 Unity 组件启用。</summary>
        private void OnEnable()
        {
            if (manager == null || !manager.IsInitialized)
            {
                LocalizationManager.TryGetInstance(out manager);
            }

            Subscribe();
            Refresh();
        }

        /// <summary>订阅已本地化文本。</summary>
        private void Subscribe()
        {
            if (!subscribed && isActiveAndEnabled && manager != null && manager.IsInitialized)
            {
                manager.LanguageChanged += OnLanguageChanged;
                subscribed = true;
            }
        }

        /// <summary>响应语言变化。</summary>
        private void OnLanguageChanged(string language) => Refresh();
        /// <summary>响应 Unity 组件停用。</summary>
        private void OnDisable() => Unsubscribe();
        /// <summary>Unity 销毁对象时执行本对象的清理逻辑。</summary>
        private void OnDestroy()
        {
            Unsubscribe();
            manager = null;
            arguments = null;
        }

        /// <summary>取消订阅已本地化文本。</summary>
        private void Unsubscribe()
        {
            if (subscribed && manager != null)
            {
                manager.LanguageChanged -= OnLanguageChanged;
            }

            subscribed = false;
        }
    }
}
