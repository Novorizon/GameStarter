#if ENABLE_FIREBASE_APP && ENABLE_FIREBASE_MESSAGING
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FirebaseException = global::Firebase.FirebaseException;
using MessagingError = global::Firebase.Messaging.Error;
using MessagingSdk = global::Firebase.Messaging.FirebaseMessaging;

namespace Game.Framework.Firebase.Unity
{
    /// <summary>提供FirebasePush 推送的实现。</summary>
    public sealed class FirebasePushMessaging : IPushMessaging
    {
        private bool disposed, permissionActive;
        public event Action<string> InstallationRegistered;
        public event Action<PushMessage> MessageReceived;

        /// <summary>为已初始化的默认 App 订阅推送回调。</summary>
        public FirebasePushMessaging()
        {
            FirebaseManager.MainThread();
            if (!FirebaseManager.IsInitialized)
            {
                throw new InvalidOperationException("Await Firebase initialization first.");
            }
            MessagingSdk.RegistrationReceived += OnRegistration;
            MessagingSdk.MessageReceived += OnMessage;
        }

        /// <summary>请求系统通知权限。取消等待时，由原有系统弹窗自行结束。</summary>
        public async Task<PushPermissionResult> RequestPermissionAsync(CancellationToken token)
        {
            FirebaseManager.MainThread();
            if (disposed || !IsMobilePlayer)
            {
                return PushPermissionResult.Unavailable;
            }
            if (token.IsCancellationRequested)
            {
                return PushPermissionResult.Cancelled;
            }
            if (permissionActive)
            {
                return PushPermissionResult.Busy;
            }
            permissionActive = true;
            try
            {
                return await TaskUtil.WaitAsync(RequestPermissionCoreAsync(), token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return PushPermissionResult.Cancelled;
            }
        }

        private async Task<PushPermissionResult> RequestPermissionCoreAsync()
        {
            try
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                using var version = new UnityEngine.AndroidJavaClass("android.os.Build$VERSION");
                const string permission = "android.permission.POST_NOTIFICATIONS";
                if (version.GetStatic<int>("SDK_INT") >= 33 && !UnityEngine.Android.Permission.HasUserAuthorizedPermission(permission))
                {
                    var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    var callbacks = new UnityEngine.Android.PermissionCallbacks();
                    callbacks.PermissionGranted += _ => completion.TrySetResult(true);
                    callbacks.PermissionDenied += _ => completion.TrySetResult(false);
                    callbacks.PermissionDeniedAndDontAskAgain += _ => completion.TrySetResult(false);
                    UnityEngine.Android.Permission.RequestUserPermission(permission, callbacks);
                    if (!await completion.Task)
                    {
                        return PushPermissionResult.Denied;
                    }
                }
                using var player = new UnityEngine.AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<UnityEngine.AndroidJavaObject>("currentActivity");
                using var notifications = activity.Call<UnityEngine.AndroidJavaObject>("getSystemService", "notification");
                return notifications.Call<bool>("areNotificationsEnabled") ? PushPermissionResult.Granted : PushPermissionResult.Denied;
#elif UNITY_IOS && !UNITY_EDITOR
                await MessagingSdk.RequestPermissionAsync();
                return PushPermissionResult.Granted;
#else
                await Task.CompletedTask;
                return PushPermissionResult.Unavailable;
#endif
            }
            catch (FirebaseException error) when (error.ErrorCode == (int)MessagingError.FailedToRegisterForRemoteNotifications)
            {
                return PushPermissionResult.Denied;
            }
            catch (Exception error)
            {
                Logger.Warn("Firebase notification permission request failed: " + error.GetType().Name);
                return PushPermissionResult.Failed;
            }
            finally
            {
                permissionActive = false;
            }
        }

        public Task<bool> SubscribeAsync(string topic, CancellationToken token) =>
            string.IsNullOrWhiteSpace(topic) ? Task.FromResult(false) : RunAsync(() => MessagingSdk.SubscribeAsync(topic), token);

        public Task<bool> RegisterAsync(CancellationToken token) => RunAsync(MessagingSdk.RegisterAsync, token);

        public Task<bool> UnregisterAsync(CancellationToken token) => RunAsync(MessagingSdk.UnregisterAsync, token);

        public Task<bool> UnsubscribeAsync(string topic, CancellationToken token) =>
            string.IsNullOrWhiteSpace(topic) ? Task.FromResult(false) : RunAsync(() => MessagingSdk.UnsubscribeAsync(topic), token);

        private static bool IsMobilePlayer => UnityEngine.Application.platform == UnityEngine.RuntimePlatform.Android ||
            UnityEngine.Application.platform == UnityEngine.RuntimePlatform.IPhonePlayer;

        private async Task<bool> RunAsync(Func<Task> operation, CancellationToken token)
        {
            FirebaseManager.MainThread();
            if (disposed || !IsMobilePlayer || token.IsCancellationRequested)
            {
                return false;
            }
            try
            {
                await operation();
                return true;
            }
            catch (Exception error)
            {
                Logger.Warn("Firebase Messaging operation failed: " + error.GetType().Name);
                return false;
            }
        }

        /// <summary>响应登记。</summary>
        private void OnRegistration(object sender, global::Firebase.Messaging.RegistrationReceivedEventArgs args)
        {
            string installation = args.InstallationId;
            Dispatch(() => Publish(InstallationRegistered, installation));
        }

        /// <summary>响应消息。</summary>
        private void OnMessage(object sender, global::Firebase.Messaging.MessageReceivedEventArgs args)
        {
            var message = args.Message;
            var copy = new PushMessage(
                message.MessageId,
                message.Notification?.Title,
                message.Notification?.Body,
                message.Data == null ? null : new Dictionary<string, string>(message.Data));
            Dispatch(() => Publish(MessageReceived, copy));
        }

        /// <summary>调度 FirebasePush 推送。</summary>
        private void Dispatch(Action action)
        {
            if (disposed)
            {
                return;
            }
            if (UnityThread.IsMainThread)
            {
                action();
            }
            else
            {
                UnityThread.Post(() =>
                {
                    if (!disposed)
                    {
                        action();
                    }
                });
            }
        }

        /// <summary>发布 FirebasePush 推送。</summary>
        private static void Publish<T>(Action<T> handlers, T value)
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
                    Logger.Exception(error);
                }
            }
        }

        /// <summary>结束FirebasePush 推送对相关资源的持有，并执行该类型的清理流程。</summary>
        public void Dispose()
        {
            FirebaseManager.MainThread();
            if (disposed)
            {
                return;
            }
            disposed = true;
            MessagingSdk.RegistrationReceived -= OnRegistration;
            MessagingSdk.MessageReceived -= OnMessage;
            InstallationRegistered = null;
            MessageReceived = null;
        }
    }
}
#endif
