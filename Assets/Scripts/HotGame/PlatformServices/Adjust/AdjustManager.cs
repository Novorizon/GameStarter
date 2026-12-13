#if ENABLE_ADJUST && (UNITY_EDITOR || UNITY_ANDROID || UNITY_IOS)
using System;
using System.Collections.Generic;
using AdjustSdk;
using Game.Framework;
using Game.Framework.Analytics;
using Game.Framework.Attribution;
using UnityEngine;
using UnityEngine.Scripting;
using AdjustApi = AdjustSdk.Adjust;
using GameLog = Game.Framework.Logger;

namespace Game.PlatformServices.Adjust
{
    public sealed class AdjustManager : IDisposable
    {
        private const string AndroidAppToken = "";
        private const string IosAppToken = "";
        private const AdjustEnvironment Environment = AdjustEnvironment.Sandbox;
        private const bool CollectAdvertisingIdentifiers = false;
        private const bool AllowThirdPartySharing = false;
        private const bool CollectOnStartup = false;

        private static readonly IReadOnlyDictionary<string, string> AndroidEventTokens = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["tutorial_complete"] = ""
        };
        private static readonly IReadOnlyDictionary<string, string> IosEventTokens = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["tutorial_complete"] = ""
        };

        private readonly AnalyticsManager client;
        private AttributionSnapshot currentAttribution;

        public AttributionSnapshot CurrentAttribution => client.CollectionEnabled ? currentAttribution : null;
        public event Action<AttributionSnapshot> AttributionChanged;

        private AdjustManager(AnalyticsBackend backend)
        {
            client = new AnalyticsManager(new[] { backend }, ownsBackends: true);
        }

        [Preserve]
        public static AdjustManager Create()
        {
            if (Application.isEditor || !Application.isMobilePlatform)
            {
                return null;
            }

            bool android = Application.platform == RuntimePlatform.Android;
            string token = android ? AndroidAppToken : IosAppToken;
            if (string.IsNullOrWhiteSpace(token))
            {
                GameLog.Warn("Adjust App Token is empty. Fill it in AdjustManager before enabling attribution.");
                return null;
            }

            var backend = new Backend(token.Trim(), android ? AndroidEventTokens : IosEventTokens);
            var manager = new AdjustManager(backend);
            backend.AttributionReceived = manager.UpdateAttribution;
            var report = manager.client.Start(CollectOnStartup);
            if (report.HasFailures)
            {
                GameLog.Warn("Adjust startup failed: " + report.Deliveries[0].ErrorType);
            }
            return manager;
        }

        public TelemetryReport SetCollectionEnabled(bool enabled)
        {
            var report = client.SetCollectionEnabled(enabled);
            if (!enabled)
            {
                currentAttribution = null;
            }
            return report;
        }

        public TelemetryReport SetUserId(string userId) => client.SetUserId(userId);

        public TelemetryReport LogEvent(string name, IReadOnlyDictionary<string, object> properties = null) => client.LogEvent(name, properties);

        public TelemetryReport LogRevenue(RevenueEvent revenue) => client.LogRevenue(revenue);

        [Preserve]
        public void Dispose()
        {
            client.Dispose();
            currentAttribution = null;
            AttributionChanged = null;
        }

        private void UpdateAttribution(AttributionSnapshot snapshot, bool onlyIfMissing)
        {
            if (!client.CollectionEnabled)
            {
                return;
            }

            var previous = currentAttribution;
            if (previous != null && (onlyIfMissing || SameAttribution(previous, snapshot)))
            {
                return;
            }

            currentAttribution = snapshot;
            var handlers = AttributionChanged;
            if (handlers == null)
            {
                return;
            }

            foreach (Action<AttributionSnapshot> handler in handlers.GetInvocationList())
            {
                try
                {
                    handler(snapshot);
                }
                catch (Exception error)
                {
                    GameLog.Exception(error);
                }
            }
        }

        private static bool SameAttribution(AttributionSnapshot left, AttributionSnapshot right) =>
            left.Provider == right.Provider && left.Network == right.Network && left.Campaign == right.Campaign
            && left.Adgroup == right.Adgroup && left.Creative == right.Creative && left.IsOrganic == right.IsOrganic;

        private sealed class Backend : AnalyticsBackend, IRevenueAnalytics
        {
            private const string UserIdKey = "game_user_id";
            private readonly string appToken;
            private readonly IReadOnlyDictionary<string, string> eventTokens;
            private string userId;

            public override string Id => "adjust";
            public Action<AttributionSnapshot, bool> AttributionReceived { private get; set; }

            public Backend(string appToken, IReadOnlyDictionary<string, string> eventTokens)
            {
                this.appToken = appToken;
                this.eventTokens = eventTokens;
            }

            public override bool SupportsEvent(string name) =>
                name != null && eventTokens.TryGetValue(name, out var token) && !string.IsNullOrWhiteSpace(token);

            protected override void OnInitialize(string initialUserId)
            {
                userId = initialUserId;
                var config = new AdjustConfig(appToken, Environment, true)
                {
                    LogLevel = AdjustLogLevel.Suppress,
                    IsIdfaReadingEnabled = CollectAdvertisingIdentifiers,
                    IsGoogleAdIdReadingEnabled = CollectAdvertisingIdentifiers,
                    IsAppTrackingTransparencyUsageEnabled = CollectAdvertisingIdentifiers,
                    IsAndroidIdReadingEnabled = false,
                    IsFireAdIdReadingEnabled = false,
                    IsFbIdReadingEnabled = false,
                    IsLinkMeEnabled = false,
                    IsDeferredDeeplinkOpeningEnabled = false,
                    AttributionChangedDelegate = value => Publish(MapAttribution(value), CollectionEpoch)
                };
#if DEVELOPMENT_BUILD
                config.LogLevel = AdjustLogLevel.Warn;
                config.SessionSuccessDelegate = _ => GameLog.Info("Adjust recorded a session.");
                config.SessionFailureDelegate = value => GameLog.Warn("Adjust session tracking failed. Will retry: " + value.WillRetry);
                config.EventSuccessDelegate = _ => GameLog.Info("Adjust recorded an event.");
                config.EventFailureDelegate = value => GameLog.Warn("Adjust event tracking failed. Will retry: " + value.WillRetry);
#endif
                AdjustApi.TrackThirdPartySharing(new AdjustThirdPartySharing(AllowThirdPartySharing));
                AdjustApi.InitSdk(config);
                AdjustApi.Enable();
                ReadAttribution();
            }

            protected override void OnSetCollectionEnabled(bool enabled)
            {
                if (enabled)
                {
                    AdjustApi.Enable();
                    ReadAttribution();
                }
                else
                {
                    AdjustApi.Disable();
                }
            }

            protected override void OnSetUserId(string value) => userId = value;

            protected override void OnLogEvent(string name, IReadOnlyDictionary<string, object> properties) =>
                AdjustApi.TrackEvent(BuildEvent(name, properties));

            void IRevenueAnalytics.LogRevenue(RevenueEvent revenue)
            {
                var value = BuildEvent(revenue.EventName, revenue.Properties);
                value.SetRevenue((double)revenue.Amount, revenue.Currency);
                value.DeduplicationId = revenue.TransactionId;
                AdjustApi.TrackEvent(value);
            }

            private AdjustEvent BuildEvent(string name, IReadOnlyDictionary<string, object> properties)
            {
                var value = new AdjustEvent(eventTokens[name].Trim());
                foreach (var pair in properties)
                {
                    if (pair.Key != UserIdKey)
                    {
                        value.AddCallbackParameter(pair.Key, AnalyticsValues.Invariant(pair.Value));
                    }
                }
                if (userId != null)
                {
                    value.AddCallbackParameter(UserIdKey, userId);
                }
                return value;
            }

            private void ReadAttribution()
            {
                long epoch = CollectionEpoch;
                try
                {
                    AdjustApi.GetAttributionWithTimeout(5000, value => Publish(MapAttribution(value), epoch, onlyIfMissing: true));
                }
                catch (Exception error)
                {
                    GameLog.Warn("Could not read current Adjust attribution: " + error.GetType().Name);
                }
            }

            private AttributionSnapshot MapAttribution(AdjustAttribution value)
            {
                if (value == null)
                {
                    return null;
                }

                bool? organic = string.IsNullOrEmpty(value.Network) ? (bool?)null : string.Equals(value.Network, "Organic", StringComparison.OrdinalIgnoreCase);
                return new AttributionSnapshot(Id, value.Network, value.Campaign, value.Adgroup, value.Creative, organic);
            }

            private void Publish(AttributionSnapshot snapshot, long epoch, bool onlyIfMissing = false)
            {
                if (snapshot == null || IsDisposed)
                {
                    return;
                }

                // Adjust can call back during initialization. Dispatch after the collection state is committed.
                UnityThread.Post(() =>
                {
                    if (!IsDisposed && CollectionEnabled && CollectionEpoch == epoch)
                    {
                        AttributionReceived?.Invoke(snapshot, onlyIfMissing);
                    }
                });
            }

            protected override void OnDispose() => AttributionReceived = null;
        }
    }
}
#endif
