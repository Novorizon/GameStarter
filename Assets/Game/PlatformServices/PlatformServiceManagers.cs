using UnityEngine;
#if NOVORIZON_FIREBASE_APP && NOVORIZON_FIREBASE_CRASHLYTICS
using System.Threading;
using System.Threading.Tasks;
using Game.Framework.Firebase.Unity;
#endif

namespace Game.PlatformServices
{
    /// <summary>按发行配置初始化可选的平台服务。</summary>
    public static class PlatformServiceManagers
    {
#if NOVORIZON_FIREBASE_APP && NOVORIZON_FIREBASE_CRASHLYTICS
        /// <summary>在已配置的移动端初始化 Firebase，返回供启动入口配置的 Crashlytics 对象。</summary>
        public static async Task<FirebaseCrashlytics> InitializeCrashlyticsAsync(bool projectConfigured, CancellationToken cancellationToken = default)
        {
            if (!IsMobilePlayer || !projectConfigured)
            {
                return null;
            }

            var firebase = new FirebaseManager();
            await firebase.InitializeAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return new FirebaseCrashlytics(firebase);
        }
#endif

        private static bool IsMobilePlayer => Application.platform == RuntimePlatform.Android || Application.platform == RuntimePlatform.IPhonePlayer;
    }
}
