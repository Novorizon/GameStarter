using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Game.Ads;
using Game.Framework;
using UnityEngine;
using GameLog = Game.Framework.Logger;

namespace Game.PlatformServices.AppLovin
{
    public readonly struct AdRevenue
    {
        public AdFormat Format { get; }
        public string UnitId { get; }
        public string ShowId { get; }
        public string Network { get; }
        public double AmountUsd { get; }
        public string Precision { get; }

        public AdRevenue(AdFormat format, string unitId, string showId, string network, double amountUsd, string precision)
        {
            Format = format;
            UnitId = unitId;
            ShowId = showId;
            Network = network;
            AmountUsd = amountUsd;
            Precision = precision;
        }
    }

    /// <summary>在 Unity 主线程直接管理 AppLovin MAX 的激励广告和插屏。</summary>
    public sealed class AdManager : Singleton<AdManager>
    {
#if ENABLE_APPLOVIN
        private const string AndroidRewardedUnitId = "";
        private const string AndroidInterstitialUnitId = "";
        private const string IosRewardedUnitId = "";
        private const string IosInterstitialUnitId = "";

        private static readonly TimeSpan InitializationTimeout = TimeSpan.FromSeconds(60);
        private static readonly TimeSpan LoadTimeout = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan ShowTimeout = TimeSpan.FromMinutes(2);
        private const int LoadRetries = 3;
        private const int ShowHistoryLimit = 256;

        // 单例释放后，正在展示的广告仍需由原持有者接收 MAX 的结束回调。
        private static AdManager sdkOwner;
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private readonly CancellationToken stopping;
        private readonly Dictionary<string, Load> loads = new Dictionary<string, Load>(StringComparer.Ordinal);
        private readonly Dictionary<string, Show> shows = new Dictionary<string, Show>(StringComparer.Ordinal);
        private readonly Queue<string> history = new Queue<string>();
        private TaskCompletionSource<AdResult> initialization;
        private Show activeShow;
        private bool? previousCallbackThreadSetting;
        private bool configured;
        private bool? privacyConsent;
        private bool? doNotSell;
        private string userId;
        private Slot rewarded;
        private Slot interstitial;
        private bool initialized;
        private bool disposed;

        public bool IsBusy => !disposed && activeShow != null;
        public event Action<AdReward> RewardEarned;
        public event Action<AdRevenue> RevenuePaid;

        public AdManager()
        {
            stopping = lifetime.Token;
        }

        /// <summary>设置当前玩家的广告参数。使用 MAX 托管的同意流程时，privacyConsent 传 null。</summary>
        public void Configure(bool? privacyConsent, string rewardUserId = "", bool? doNotSell = null)
        {
            if (!UnityThread.IsMainThread || disposed || configured || !Application.isMobilePlatform ||
                !TryGetInstance(out var manager) || !ReferenceEquals(manager, this))
            {
                return;
            }

            bool android = Application.platform == RuntimePlatform.Android;
            string rewardedUnitId = android ? AndroidRewardedUnitId : IosRewardedUnitId;
            string interstitialUnitId = android ? AndroidInterstitialUnitId : IosInterstitialUnitId;
            if (string.IsNullOrWhiteSpace(rewardedUnitId) && string.IsNullOrWhiteSpace(interstitialUnitId))
            {
                GameLog.Warn("AppLovin ad unit IDs are empty. Fill them in AdManager before requesting ads.");
                return;
            }

            configured = true;
            this.privacyConsent = privacyConsent;
            this.doNotSell = doNotSell;
            userId = rewardUserId ?? "";
            rewarded = new Slot(rewardedUnitId, AdFormat.Rewarded);
            interstitial = new Slot(interstitialUnitId, AdFormat.Interstitial);
        }

        private bool CanRequest => UnityThread.IsMainThread && !disposed && configured && privacyConsent != false &&
            (Application.platform == RuntimePlatform.Android || Application.platform == RuntimePlatform.IPhonePlayer);

        private Slot GetSlot(AdFormat format) => format switch
        {
            AdFormat.Rewarded => rewarded,
            AdFormat.Interstitial => interstitial,
            _ => null
        };

        public Task<AdResult> InitializeAsync(CancellationToken token = default)
        {
            if (token.IsCancellationRequested)
            {
                return Task.FromResult(AdResult.Cancelled);
            }

            if (!CanRequest)
            {
                return Task.FromResult(AdResult.Unavailable);
            }

            if (sdkOwner != null && sdkOwner != this)
            {
                return Task.FromResult(AdResult.Busy);
            }

            if (initialized)
            {
                return Task.FromResult(AdResult.Succeeded);
            }

            bool startInitialization = initialization == null;
            var pending = initialization ?? Signal();
            initialization = pending;
            try
            {
                if (sdkOwner == null)
                {
                    previousCallbackThreadSetting = MaxSdk.InvokeEventsOnUnityMainThread;
                    sdkOwner = this;
                    MaxSdk.InvokeEventsOnUnityMainThread = true;
                    Subscribe();
                }

                if (startInitialization)
                {
                    if (privacyConsent.HasValue)
                    {
                        MaxSdk.SetHasUserConsent(privacyConsent.Value);
                    }

                    if (doNotSell.HasValue)
                    {
                        MaxSdk.SetDoNotSell(doNotSell.Value);
                    }

                    MaxSdk.SetUserId(userId);
                }

                if (MaxSdk.IsInitialized())
                {
                    OnInitialized(MaxSdk.GetSdkConfiguration());
                }
                else if (startInitialization)
                {
                    MaxSdk.InitializeSdk();
                }
            }
            catch (Exception error)
            {
                GameLog.Exception(error);
                CompleteInitialization(AdResult.Failed);
            }

            return WaitAsync(pending.Task, InitializationTimeout, token);
        }

        private void OnInitialized(MaxSdkBase.SdkConfiguration config) =>
            CompleteInitialization(config?.IsSuccessfullyInitialized == true ? AdResult.Succeeded : AdResult.Failed);

        private void CompleteInitialization(AdResult result)
        {
            var pending = initialization;
            initialization = null;
            initialized = result == AdResult.Succeeded;
            pending?.TrySetResult(result);
        }

        public async Task<AdResult> LoadAsync(AdFormat format, CancellationToken token = default)
        {
            var slot = GetSlot(format);
            if (string.IsNullOrWhiteSpace(slot?.UnitId))
            {
                return AdResult.Unavailable;
            }

            var result = await InitializeAsync(token);
            if (result != AdResult.Succeeded)
            {
                return result;
            }

            if (disposed || token.IsCancellationRequested)
            {
                return AdResult.Cancelled;
            }

            var loading = Preload(slot);
            if (token.CanBeCanceled)
            {
                return await WaitAsync(loading, Timeout.InfiniteTimeSpan, token);
            }

            return await loading;
        }

        public bool IsReady(AdFormat format)
        {
            var slot = GetSlot(format);
            return CanRequest && initialized && activeShow == null && !string.IsNullOrWhiteSpace(slot?.UnitId) && IsSdkReady(slot);
        }

        private static bool IsSdkReady(Slot placement)
        {
            try
            {
                return placement.Format == AdFormat.Rewarded ? MaxSdk.IsRewardedAdReady(placement.UnitId) : MaxSdk.IsInterstitialReady(placement.UnitId);
            }
            catch (Exception error)
            {
                GameLog.Exception(error);
                return false;
            }
        }

        /// <summary>等待原生广告关闭或展示失败。奖励由 RewardEarned 通知。</summary>
        public Task<AdResult> ShowAsync(AdFormat format, CancellationToken token = default)
        {
            if (token.IsCancellationRequested)
            {
                return Task.FromResult(AdResult.Cancelled);
            }

            var placement = GetSlot(format);
            if (!CanRequest || string.IsNullOrWhiteSpace(placement?.UnitId))
            {
                return Task.FromResult(AdResult.Unavailable);
            }

            if (sdkOwner != this || !initialized)
            {
                return Task.FromResult(AdResult.NotReady);
            }

            if (activeShow != null)
            {
                return Task.FromResult(AdResult.Busy);
            }

            if (!IsSdkReady(placement))
            {
                _ = Preload(placement);
                return Task.FromResult(AdResult.NotReady);
            }

            var show = new Show(placement);
            activeShow = show;
            shows.Add(show.Id, show);
            history.Enqueue(show.Id);
            if (history.Count > ShowHistoryLimit)
            {
                shows.Remove(history.Dequeue());
            }

            try
            {
                // MAX AdInfo 回传 placement。用它关联关闭、收入和可能迟到的奖励。
                if (placement.Format == AdFormat.Rewarded)
                {
                    MaxSdk.ShowRewardedAd(placement.UnitId, show.Id, show.Id);
                }
                else
                {
                    MaxSdk.ShowInterstitial(placement.UnitId, show.Id, show.Id);
                }
            }
            catch (Exception error)
            {
                GameLog.Exception(error);
                shows.Remove(show.Id);
                activeShow = null;
                return Task.FromResult(AdResult.Failed);
            }

            // 等待超时或取消时，仍由原生关闭或展示失败回调释放全屏展示位。
            return WaitAsync(show.Completion.Task, ShowTimeout, token);
        }

        private Task<AdResult> Preload(Slot placement)
        {
            if (IsSdkReady(placement))
            {
                return Task.FromResult(AdResult.Succeeded);
            }

            if (loads.TryGetValue(placement.UnitId, out var existing))
            {
                return existing.FirstAttempt.Task;
            }

            var load = new Load();
            loads.Add(placement.UnitId, load);
            _ = LoadWithRetryAsync(placement, load);
            return load.FirstAttempt.Task;
        }

        private async Task LoadWithRetryAsync(Slot placement, Load load)
        {
            try
            {
                for (int retry = 0; retry <= LoadRetries && !stopping.IsCancellationRequested; retry++)
                {
                    var result = await LoadOnceAsync(placement, load);
                    load.FirstAttempt.TrySetResult(result);
                    if (result == AdResult.Succeeded || result == AdResult.Cancelled || retry == LoadRetries)
                    {
                        break;
                    }

                    await Task.Delay(TimeSpan.FromSeconds(2 << retry), stopping);
                    if (IsSdkReady(placement))
                    {
                        break;
                    }
                }
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
            }
            catch (Exception error)
            {
                GameLog.Exception(error);
                load.FirstAttempt.TrySetResult(AdResult.Failed);
            }
            finally
            {
                load.FirstAttempt.TrySetResult(AdResult.Cancelled);
                loads.Remove(placement.UnitId);
            }
        }

        private async Task<AdResult> LoadOnceAsync(Slot placement, Load load)
        {
            var pending = Signal();
            load.Attempt = pending;
            try
            {
                if (placement.Format == AdFormat.Rewarded)
                {
                    MaxSdk.LoadRewardedAd(placement.UnitId);
                }
                else
                {
                    MaxSdk.LoadInterstitial(placement.UnitId);
                }

                var result = await WaitAsync(pending.Task, LoadTimeout, default);
                if (result == AdResult.TimedOut)
                {
                    GameLog.Warn("MAX load timed out for " + placement.UnitId);
                }

                return result;
            }
            finally
            {
                load.Attempt = null;
            }
        }

        private void OnLoaded(string unit, MaxSdkBase.AdInfo _) => ResolveLoad(unit, AdResult.Succeeded);

        private void OnLoadFailed(string unit, MaxSdkBase.ErrorInfo error)
        {
            GameLog.Warn("MAX load failed for " + unit + ": " + error.Code);
            ResolveLoad(unit, error.Code == MaxSdkBase.ErrorCode.NoFill ? AdResult.NoFill : AdResult.Failed);
        }

        private void ResolveLoad(string unit, AdResult result)
        {
            if (loads.TryGetValue(unit, out var load))
            {
                load.Attempt?.TrySetResult(result);
            }
        }

        private void OnHidden(string unit, MaxSdkBase.AdInfo info)
        {
            var show = activeShow;
            if (show != null && show.Placement.UnitId == unit && show.Id == info?.Placement)
            {
                FinishShow(AdResult.Succeeded);
            }
        }

        private void OnDisplayFailed(string unit, MaxSdkBase.ErrorInfo error, MaxSdkBase.AdInfo info)
        {
            var show = activeShow;
            if (show == null || show.Placement.UnitId != unit || (!string.IsNullOrEmpty(info?.Placement) && show.Id != info.Placement))
            {
                return;
            }

            GameLog.Warn("MAX display failed for " + show.Placement.UnitId + ": " + error.Code);
            shows.Remove(show.Id);
            FinishShow(error.Code == MaxSdkBase.ErrorCode.FullscreenAdNotReady ? AdResult.NotReady : AdResult.Failed);
        }

        private void FinishShow(AdResult result)
        {
            var show = activeShow;
            activeShow = null;
            show.Completion.TrySetResult(result);
            if (disposed)
            {
                ReleaseSdk();
            }
            else
            {
                _ = Preload(show.Placement);
            }
        }

        private void OnReward(string unit, MaxSdkBase.Reward reward, MaxSdkBase.AdInfo info)
        {
            var show = FindShow(unit, info);
            if (show == null || show.Rewarded || show.Placement.Format != AdFormat.Rewarded || reward.Amount < 0)
            {
                return;
            }

            show.Rewarded = true;
            Notify(RewardEarned, new AdReward(show.Id, reward.Label, reward.Amount));
        }

        private void OnRevenue(string unit, MaxSdkBase.AdInfo info)
        {
            var show = FindShow(unit, info);
            if (show != null && info.Revenue >= 0)
            {
                var revenue = new AdRevenue(show.Placement.Format, show.Placement.UnitId, show.Id, info.NetworkName, info.Revenue, info.RevenuePrecision);
                Notify(RevenuePaid, revenue);
            }
        }

        private Show FindShow(string unit, MaxSdkBase.AdInfo info)
        {
            return !disposed && !string.IsNullOrEmpty(info?.Placement) &&
                shows.TryGetValue(info.Placement, out var show) && show.Placement.UnitId == unit
                ? show : null;
        }

        private static void Notify<T>(Action<T> handlers, T value)
        {
            if (handlers == null)
            {
                return;
            }

            foreach (Action<T> handler in handlers.GetInvocationList())
            {
                try
                {
                    handler(value);
                }
                catch (Exception error)
                {
                    GameLog.Exception(error);
                }
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public void ShowMediationDebugger()
        {
            if (CanRequest && initialized)
            {
                MaxSdk.ShowMediationDebugger();
            }
        }
#endif

        private async Task<AdResult> WaitAsync(Task<AdResult> work, TimeSpan timeout, CancellationToken token)
        {
            if (work.IsCompleted)
            {
                return await work;
            }

            using var stop = CancellationTokenSource.CreateLinkedTokenSource(stopping, token);
            var delay = Task.Delay(timeout, stop.Token);
            if (await Task.WhenAny(work, delay) == work)
            {
                stop.Cancel();
                return await work;
            }

            return stop.IsCancellationRequested ? AdResult.Cancelled : AdResult.TimedOut;
        }

        private static TaskCompletionSource<AdResult> Signal() => new TaskCompletionSource<AdResult>(TaskCreationOptions.RunContinuationsAsynchronously);

        private void Subscribe()
        {
            MaxSdkCallbacks.OnSdkInitializedEvent += OnInitialized;
            MaxSdkCallbacks.Rewarded.OnAdLoadedEvent += OnLoaded;
            MaxSdkCallbacks.Rewarded.OnAdLoadFailedEvent += OnLoadFailed;
            MaxSdkCallbacks.Rewarded.OnAdHiddenEvent += OnHidden;
            MaxSdkCallbacks.Rewarded.OnAdDisplayFailedEvent += OnDisplayFailed;
            MaxSdkCallbacks.Rewarded.OnAdReceivedRewardEvent += OnReward;
            MaxSdkCallbacks.Rewarded.OnAdRevenuePaidEvent += OnRevenue;
            MaxSdkCallbacks.Interstitial.OnAdLoadedEvent += OnLoaded;
            MaxSdkCallbacks.Interstitial.OnAdLoadFailedEvent += OnLoadFailed;
            MaxSdkCallbacks.Interstitial.OnAdHiddenEvent += OnHidden;
            MaxSdkCallbacks.Interstitial.OnAdDisplayFailedEvent += OnDisplayFailed;
            MaxSdkCallbacks.Interstitial.OnAdRevenuePaidEvent += OnRevenue;
        }

        public override void Dispose()
        {
            if (disposed || !UnityThread.IsMainThread)
            {
                return;
            }

            disposed = true;
            lifetime.Cancel();
            lifetime.Dispose();
            shows.Clear();
            history.Clear();
            RewardEarned = null;
            RevenuePaid = null;

            if (activeShow == null)
            {
                ReleaseSdk();
            }
        }

        private void ReleaseSdk()
        {
            if (sdkOwner != this)
            {
                return;
            }

            MaxSdkCallbacks.OnSdkInitializedEvent -= OnInitialized;
            MaxSdkCallbacks.Rewarded.OnAdLoadedEvent -= OnLoaded;
            MaxSdkCallbacks.Rewarded.OnAdLoadFailedEvent -= OnLoadFailed;
            MaxSdkCallbacks.Rewarded.OnAdHiddenEvent -= OnHidden;
            MaxSdkCallbacks.Rewarded.OnAdDisplayFailedEvent -= OnDisplayFailed;
            MaxSdkCallbacks.Rewarded.OnAdReceivedRewardEvent -= OnReward;
            MaxSdkCallbacks.Rewarded.OnAdRevenuePaidEvent -= OnRevenue;
            MaxSdkCallbacks.Interstitial.OnAdLoadedEvent -= OnLoaded;
            MaxSdkCallbacks.Interstitial.OnAdLoadFailedEvent -= OnLoadFailed;
            MaxSdkCallbacks.Interstitial.OnAdHiddenEvent -= OnHidden;
            MaxSdkCallbacks.Interstitial.OnAdDisplayFailedEvent -= OnDisplayFailed;
            MaxSdkCallbacks.Interstitial.OnAdRevenuePaidEvent -= OnRevenue;
            MaxSdk.InvokeEventsOnUnityMainThread = previousCallbackThreadSetting;
            sdkOwner = null;
        }

#if UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForEditorPlay()
        {
            Release();
            sdkOwner?.ReleaseSdk();
        }
#endif

        private sealed class Slot
        {
            public string UnitId { get; }
            public AdFormat Format { get; }

            public Slot(string unitId, AdFormat format)
            {
                UnitId = unitId;
                Format = format;
            }
        }

        private sealed class Load
        {
            public readonly TaskCompletionSource<AdResult> FirstAttempt = Signal();
            public TaskCompletionSource<AdResult> Attempt;
        }

        private sealed class Show
        {
            public readonly string Id = Guid.NewGuid().ToString("N");
            public readonly TaskCompletionSource<AdResult> Completion = Signal();
            public readonly Slot Placement;
            public bool Rewarded;

            public Show(Slot placement)
            {
                Placement = placement;
            }
        }
#else
        public bool IsBusy => false;

        public event Action<AdReward> RewardEarned
        {
            add
            {
            }
            remove
            {
            }
        }

        public event Action<AdRevenue> RevenuePaid
        {
            add
            {
            }
            remove
            {
            }
        }

        public void Configure(bool? privacyConsent, string rewardUserId = "", bool? doNotSell = null)
        {
        }

        public Task<AdResult> InitializeAsync(CancellationToken token = default) => Unavailable(token);

        public Task<AdResult> LoadAsync(AdFormat format, CancellationToken token = default) => Unavailable(token);

        public bool IsReady(AdFormat format) => false;

        public Task<AdResult> ShowAsync(AdFormat format, CancellationToken token = default) => Unavailable(token);

        private static Task<AdResult> Unavailable(CancellationToken token) =>
            Task.FromResult(token.IsCancellationRequested ? AdResult.Cancelled : AdResult.Unavailable);

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public void ShowMediationDebugger()
        {
        }
#endif
#endif
    }
}
