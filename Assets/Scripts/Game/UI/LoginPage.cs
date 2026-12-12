using System;
using System.Threading.Tasks;
using TMPro;
using Game.Framework.UI;
using UnityEngine;
using UnityEngine.UI;
using GameLog = Game.Framework.Logger;

namespace Game
{
    /// <summary>PC 登录页。当前不验证账号，任一登录按钮都会进入 Rabbit 展示场景。</summary>
    public sealed class LoginPage : UIPage
    {
        [SerializeField] private Button settingsButton;
        [SerializeField] private Button supportButton;
        [SerializeField] private Button accountButton;
        [SerializeField] private Button googleButton;
        [SerializeField] private Button facebookButton;
        [SerializeField] private Button appleButton;
        [SerializeField] private Button agreementButton;
        [SerializeField] private GameObject checkmark;
        [SerializeField] private TMP_Text status;
        [SerializeField] private TMP_Text version;

        private bool agreementAccepted;
        private bool entering;

        /// <summary>绑定 Prefab 中已经制作好的控件；页面结构和美术均由 Prefab 保存。</summary>
        protected override void OnCreate()
        {
            settingsButton.onClick.AddListener(ShowSettings);
            supportButton.onClick.AddListener(ShowSupport);
            accountButton.onClick.AddListener(EnterGame);
            googleButton.onClick.AddListener(EnterGame);
            facebookButton.onClick.AddListener(EnterGame);
            appleButton.onClick.AddListener(EnterGame);
            agreementButton.onClick.AddListener(ToggleAgreement);
            version.text = "版本 " + Application.version;
            UpdateAgreement();
        }

        /// <summary>每次显示登录页时恢复可交互状态。</summary>
        protected override void OnOpen(object args)
        {
            entering = false;
            status.text = "选择登录方式进入游戏";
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
            checkmark.SetActive(agreementAccepted);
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
            var token = OpenToken;
            entering = true;
            status.text = "正在进入游戏";
            try
            {
                bool ready = await RabbitShowcase.EnterAsync(token);
                if (token.IsCancellationRequested)
                {
                    return;
                }

                if (!ready)
                {
                    status.text = "场景资源不可用，请重试";
                    return;
                }

                // 登录期间可能打开了其他页面，只关闭本次登录页。
                var pages = UIManager.Pages;
                if (pages?.Peek() is UIHandle top && top.View == this)
                {
                    pages.Pop(UICloseReason.Programmatic);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (Exception error)
            {
                GameLog.Exception(error);
                if (!token.IsCancellationRequested)
                {
                    status.text = "无法进入游戏，请重试";
                }
            }
            finally
            {
                if (!token.IsCancellationRequested)
                {
                    entering = false;
                }
            }
        }
    }
}
