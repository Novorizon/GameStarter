using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Game.Ads;
using Game.Framework;
using UnityEngine;
using GameLog = Game.Framework.Logger;

namespace Game.PlatformServices.Pangle
{
    /// <summary>在 Unity 主线程通过原生穿山甲桥接加载和展示广告。</summary>
    public sealed class AdManager : MonoSingleton<AdManager>
    {
#if ENABLE_PANGLE
        private const string AndroidAppId = "";
        private const string AndroidRewardedUnitId = "";
        private const string AndroidInterstitialUnitId = "";
        private const string IosAppId = "";
        private const string IosRewardedUnitId = "";
        private const string IosInterstitialUnitId = "";

        private sealed class Slot
        {
            public string UnitId;
            public string RequestId;
            public double ExpiresAt;

            public bool IsReady => RequestId != null && Time.realtimeSinceStartupAsDouble < ExpiresAt;
        }

        private const int RewardHistoryLimit = 256;
        private const int CacheSeconds = 60 * 60;
        private static readonly TimeSpan LoadTimeout = TimeSpan.FromSeconds(20);
        private static readonly TimeSpan ShowTimeout = TimeSpan.FromMinutes(3);
        private readonly Slot rewarded = new Slot();
        private readonly Slot interstitial = new Slot();
        private readonly HashSet<string> rewardIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly Queue<string> recentShows = new Queue<string>();
        private string appId;
        private string rewardUserId = "";
        private string receiverName;
        private CancellationTokenSource consentLifetime;
        private PangleCallbackHost host;
        private TaskCompletionSource<AdResult> initialization;
        private string initializationId;
        private TaskCompletionSource<AdResult> pending;
        private string pendingId;
        private string successKind;
        private string failureKind;
        private string activeShowId;
        private bool initialized;
        private bool busy;

        protected override void OnSingletonCreated()
        {
            receiverName = "PangleAds_" + Guid.NewGuid().ToString("N");
            gameObject.name = receiverName;
            host = gameObject.AddComponent<PangleCallbackHost>();
            host.Received = Receive;
        }

        /// <summary>设置当前玩家的广告参数。首次加载时启动穿山甲 SDK。</summary>
        public void Initialize(bool privacyConsent, string rewardUserId = "")
        {
            if (!UnityThread.IsMainThread || IsDestroying || appId != null || !Application.isMobilePlatform)
            {
                return;
            }

            bool android = Application.platform == RuntimePlatform.Android;
            string platformAppId = android ? AndroidAppId : IosAppId;
            string rewardedUnitId = android ? AndroidRewardedUnitId : IosRewardedUnitId;
            string interstitialUnitId = android ? AndroidInterstitialUnitId : IosInterstitialUnitId;
            if (string.IsNullOrWhiteSpace(platformAppId) ||
                (string.IsNullOrWhiteSpace(rewardedUnitId) && string.IsNullOrWhiteSpace(interstitialUnitId)))
            {
                GameLog.Warn("Pangle App ID or ad unit IDs are empty. Fill them in AdManager before requesting ads.");
                return;
            }

            appId = platformAppId;
            this.rewardUserId = rewardUserId ?? "";
            rewarded.UnitId = rewardedUnitId;
            interstitial.UnitId = interstitialUnitId;
            SetPrivacyConsent(privacyConsent);
        }

        /// <summary>更新玩家同意状态。撤回时取消等待并清空广告缓存，本轮保留同一个管理器。</summary>
        public void SetPrivacyConsent(bool consent)
        {
            if (!UnityThread.IsMainThread || IsDestroying)
            {
                return;
            }
            if (consent)
            {
                consentLifetime ??= new CancellationTokenSource();
            }
            else
            {
                SuspendRequests();
            }
        }

        /// <summary>厂商确认的基础奖励。账号发奖由业务服务端处理。</summary>
        public event Action<AdReward> RewardEarned;

        public Task<AdResult> LoadAsync(AdFormat format, CancellationToken token = default) => RunAsync(format, show: false, token);

        public bool IsReady(AdFormat format) => CanRequest && !busy && activeShowId == null && GetSlot(format)?.IsReady == true;

        /// <summary>成功表示广告已关闭。基础奖励通过 RewardEarned 独立通知。</summary>
        public Task<AdResult> ShowAsync(AdFormat format, CancellationToken token = default) => RunAsync(format, show: true, token);

        private bool CanRequest => UnityThread.IsMainThread && !IsDestroying && consentLifetime != null && appId != null &&
            (Application.platform == RuntimePlatform.Android || Application.platform == RuntimePlatform.IPhonePlayer);

        private Slot GetSlot(AdFormat format) => format switch
        {
            AdFormat.Rewarded => rewarded,
            AdFormat.Interstitial => interstitial,
            _ => null
        };

        private async Task<AdResult> RunAsync(AdFormat format, bool show, CancellationToken token)
        {
            var slot = GetSlot(format);
            if (!CanRequest || string.IsNullOrWhiteSpace(slot?.UnitId))
            {
                return AdResult.Unavailable;
            }
            if (token.IsCancellationRequested)
            {
                return AdResult.Cancelled;
            }
            if (busy || activeShowId != null)
            {
                return AdResult.Busy;
            }
            if (show && !slot.IsReady)
            {
                return AdResult.NotReady;
            }
            if (!show && slot.IsReady)
            {
                return AdResult.Succeeded;
            }

            CancellationToken consentToken = consentLifetime.Token;
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(consentToken, token);
            stop.CancelAfter(show ? ShowTimeout : LoadTimeout);
            busy = true;
            try
            {
                if (show)
                {
                    activeShowId = slot.RequestId;
                    slot.RequestId = null;
                    if (format == AdFormat.Rewarded)
                    {
                        RememberReward(activeShowId);
                    }
                    return await RequestAsync("show", activeShowId, "", format, "closed", "display_failed", stop.Token);
                }

                if (!initialized)
                {
                    var result = await StartSdkAsync(stop.Token);
                    if (result != AdResult.Succeeded)
                    {
                        return result;
                    }
                }

                stop.Token.ThrowIfCancellationRequested();
                ReleaseAd(slot.RequestId);
                slot.RequestId = null;
                return await LoadAsync(slot, format, stop.Token);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                if (consentToken.IsCancellationRequested || token.IsCancellationRequested)
                {
                    return AdResult.Cancelled;
                }
                GameLog.Warn($"Pangle ad operation timed out for {format}.");
                return AdResult.TimedOut;
            }
            catch (Exception error)
            {
                GameLog.Warn($"Pangle ad operation failed for {format}: {error.Message}");
                return AdResult.Failed;
            }
            finally
            {
                busy = false;
            }
        }

        private Task<AdResult> StartSdkAsync(CancellationToken token)
        {
            var completion = initialization;
            if (completion == null)
            {
                completion = new TaskCompletionSource<AdResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                initialization = completion;
                initializationId = Guid.NewGuid().ToString("N");
                try
                {
                    Send("initialize", initializationId, appId, AdFormat.Rewarded);
                }
                catch
                {
                    initialization = null;
                    initializationId = null;
                    throw;
                }
            }
            return TaskUtil.WaitAsync(completion.Task, token);
        }

        private async Task<AdResult> LoadAsync(Slot slot, AdFormat format, CancellationToken token)
        {
            string id = Guid.NewGuid().ToString("N");
            double expiresAt = Time.realtimeSinceStartupAsDouble + CacheSeconds;
            try
            {
                var result = await RequestAsync("load", id, slot.UnitId, format, "loaded", "load_failed", token);
                if (result == AdResult.Succeeded)
                {
                    token.ThrowIfCancellationRequested();
                    slot.RequestId = id;
                    slot.ExpiresAt = expiresAt;
                }
                return result;
            }
            finally
            {
                if (slot.RequestId != id)
                {
                    ReleaseAd(id);
                }
            }
        }

        private async Task<AdResult> RequestAsync(
            string operation,
            string id,
            string value,
            AdFormat format,
            string success,
            string failure,
            CancellationToken token)
        {
            pending = new TaskCompletionSource<AdResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            pendingId = id;
            successKind = success;
            failureKind = failure;
            bool sent = false;
            try
            {
                Send(operation, id, value, format);
                sent = true;
                return await TaskUtil.WaitAsync(pending.Task, token);
            }
            finally
            {
                if (!sent && operation == "show")
                {
                    activeShowId = null;
                    rewardIds.Remove(id);
                    ReleaseAd(id);
                }
                pending = null;
                pendingId = null;
            }
        }

        private void Receive(PangleCallbackHost.Response response)
        {
            if (response.requestId == initializationId && (response.kind == "initialized" || response.kind == "init_failed"))
            {
                initialized = response.kind == "initialized";
                if (!initialized)
                {
                    GameLog.Warn("Pangle ad initialization failed.");
                }
                initialization.TrySetResult(initialized ? AdResult.Succeeded : AdResult.Failed);
                initialization = null;
                initializationId = null;
                return;
            }
            if (response.kind == "reward")
            {
                if (consentLifetime != null && !double.IsNaN(response.amount) && !double.IsInfinity(response.amount) && response.amount >= 0 &&
                    rewardIds.Remove(response.requestId))
                {
                    PublishReward(new AdReward(response.requestId, response.label, response.amount));
                }
                return;
            }

            // 调用方停止等待后，仍由穿山甲的原生回调结束这次展示。
            if (response.requestId == activeShowId && (response.kind == "closed" || response.kind == "display_failed"))
            {
                if (response.kind == "display_failed")
                {
                    rewardIds.Remove(response.requestId);
                }
                activeShowId = null;
            }
            if (response.requestId == pendingId)
            {
                if (response.kind == successKind)
                {
                    pending?.TrySetResult(AdResult.Succeeded);
                }
                else if (response.kind == failureKind)
                {
                    GameLog.Warn($"Pangle ad operation failed: {response.kind}.");
                    pending?.TrySetResult(AdResult.Failed);
                }
            }
        }

        private void RememberReward(string id)
        {
            rewardIds.Add(id);
            recentShows.Enqueue(id);
            if (recentShows.Count > RewardHistoryLimit)
            {
                rewardIds.Remove(recentShows.Dequeue());
            }
        }

        private void PublishReward(AdReward reward)
        {
            var handlers = RewardEarned;
            if (handlers == null)
            {
                return;
            }
            foreach (Action<AdReward> handler in handlers.GetInvocationList())
            {
                try
                {
                    handler(reward);
                }
                catch (Exception error)
                {
                    GameLog.Exception(error);
                }
            }
        }

        private void ReleaseAd(string id)
        {
            if (id == null)
            {
                return;
            }
            try
            {
                Send("release", id, "", AdFormat.Rewarded);
            }
            catch (Exception error)
            {
                GameLog.Warn($"Pangle ad release failed: {error.Message}");
            }
        }

        private void Send(string operation, string id, string value, AdFormat format)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using var bridge = new AndroidJavaClass("com.gamestarter.pangle.PangleBridge");
            bridge.CallStatic(operation, receiverName, id, value, (int)format, rewardUserId);
#elif UNITY_IOS && !UNITY_EDITOR
            PangleBridge(receiverName, operation, id, value, (int)format, rewardUserId);
#endif
        }

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void PangleBridge(string receiver, string operation, string request, string value, int format, string userId);
#endif

        private void SuspendRequests()
        {
            var lifetime = consentLifetime;
            if (lifetime == null)
            {
                return;
            }
            consentLifetime = null;
            lifetime.Cancel();
            lifetime.Dispose();
            recentShows.Clear();
            rewardIds.Clear();
            ReleaseAd(rewarded.RequestId);
            ReleaseAd(interstitial.RequestId);
            rewarded.RequestId = null;
            interstitial.RequestId = null;
        }

        protected override void OnExit()
        {
            SuspendRequests();
            RewardEarned = null;
            if (pendingId != activeShowId)
            {
                ReleaseAd(pendingId);
            }
            ReleaseAd(activeShowId);
            if (host != null)
            {
                host.Received = null;
            }
        }
#else
        public void Initialize(bool privacyConsent, string rewardUserId = "")
        {
        }

        public void SetPrivacyConsent(bool consent)
        {
        }

        public event Action<AdReward> RewardEarned
        {
            add
            {
            }
            remove
            {
            }
        }

        public Task<AdResult> LoadAsync(AdFormat format, CancellationToken token = default) => Unavailable(token);

        public bool IsReady(AdFormat format) => false;

        public Task<AdResult> ShowAsync(AdFormat format, CancellationToken token = default) => Unavailable(token);

        private static Task<AdResult> Unavailable(CancellationToken token) =>
            Task.FromResult(token.IsCancellationRequested ? AdResult.Cancelled : AdResult.Unavailable);
#endif
    }
}
