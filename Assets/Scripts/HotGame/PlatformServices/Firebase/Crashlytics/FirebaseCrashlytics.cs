#if ENABLE_FIREBASE_APP && ENABLE_FIREBASE_CRASHLYTICS
using System;
using CrashSdk = global::Firebase.Crashlytics.Crashlytics;

namespace Game.Framework.Firebase.Unity
{
    /// <summary>设置官方 Crashlytics SDK 的采集和异常分类策略。</summary>
    public sealed class FirebaseCrashlytics
    {
        /// <summary>使用已初始化的 Firebase App 配置 Crashlytics。</summary>
        public FirebaseCrashlytics()
        {
            FirebaseManager.MainThread();
            if (!FirebaseManager.IsInitialized)
            {
                throw new InvalidOperationException("Await Firebase initialization first.");
            }
        }

        /// <summary>设置 Crashlytics 的数据采集开关。</summary>
        public void SetCollectionEnabled(bool enabled)
        {
            FirebaseManager.MainThread();
            CrashSdk.IsCrashlyticsCollectionEnabled = enabled;
        }

        /// <summary>设置未捕获的 C# 异常是否按致命事件上报。</summary>
        public void SetReportUncaughtExceptionsAsFatal(bool enabled)
        {
            FirebaseManager.MainThread();
            CrashSdk.ReportUncaughtExceptionsAsFatal = enabled;
        }

        /// <summary>记录主动捕获的非致命异常。</summary>
        public void LogException(Exception error)
        {
            FirebaseManager.MainThread();
            if (error != null && CrashSdk.IsCrashlyticsCollectionEnabled)
            {
                CrashSdk.LogException(error);
            }
        }
    }
}
#endif
