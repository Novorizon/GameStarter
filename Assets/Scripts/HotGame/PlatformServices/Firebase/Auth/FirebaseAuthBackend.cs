#if ENABLE_FIREBASE_APP && ENABLE_FIREBASE_AUTH
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Game.Framework.Auth;
using AuthSdk = global::Firebase.Auth.FirebaseAuth;
using Credential = global::Firebase.Auth.Credential;
using FirebaseApp = global::Firebase.FirebaseApp;
using FirebaseException = global::Firebase.FirebaseException;

namespace Game.Framework.Firebase.Unity
{
    /// <summary>Uses the project's Firebase Auth instance; disposal never signs out another owner.</summary>
    /// <remarks>Firebase 认证对应的后端。承接上层请求，调用具体平台或实现。</remarks>
    public sealed class FirebaseAuthBackend : IAuthBackend
    {
        private static FirebaseAuthBackend owner;
        private readonly AuthSdk sdk;
        private bool disposed, busy;

        /// <summary>使用已初始化的 App 取得认证实例。</summary>
        public FirebaseAuthBackend(FirebaseApp app)
        {
            FirebaseManager.MainThread();
            if (owner != null)
            {
                throw new InvalidOperationException("Another backend owns the project's default Firebase Auth instance.");
            }
            sdk = AuthSdk.GetAuth(app ?? throw new ArgumentNullException(nameof(app)));
            owner = this;
        }

        public AuthUser CurrentUser
        {
            get
            {
                Ready();
                var user = sdk.CurrentUser;
                return user == null ? null : new AuthUser(user.UserId, user.IsAnonymous, user.ProviderData.Select(p => p.ProviderId));
            }
        }

        /// <summary>根据传入参数取得SignIn 以匿名身份 Async。</summary>
        public Task<AuthUser> SignInAnonymouslyAsync(CancellationToken token) => RunAsync(async () =>
        {
            if (sdk.CurrentUser?.IsAnonymous == false)
            {
                return null;
            }
            await sdk.SignInAnonymouslyAsync();
            return CurrentUser;
        }, token);

        /// <summary>根据传入参数取得SignInAsync。</summary>
        public Task<AuthUser> SignInAsync(IdentityProof proof, CancellationToken token) => RunAsync(async () =>
        {
            using var credential = BuildCredential(proof);
            if (credential == null)
            {
                return null;
            }
            await sdk.SignInWithCredentialAsync(credential);
            return CurrentUser;
        }, token);

        /// <summary>异步关联 Firebase 认证后端。</summary>
        public Task<AuthUser> LinkAsync(string expectedUserId, IdentityProof proof, CancellationToken token) => RunAsync(async () =>
        {
            var user = ExpectedUser(expectedUserId);
            if (user == null)
            {
                return null;
            }
            using var credential = BuildCredential(proof);
            if (credential == null)
            {
                return null;
            }
            await user.LinkWithCredentialAsync(credential);
            return ExpectedUser(expectedUserId) == null ? null : CurrentUser;
        }, token);

        /// <summary>异步解除关联 Firebase 认证后端。</summary>
        public Task<AuthUser> UnlinkAsync(string expectedUserId, string providerId, CancellationToken token) => RunAsync(async () =>
        {
            var user = ExpectedUser(expectedUserId);
            if (user == null || string.IsNullOrWhiteSpace(providerId))
            {
                return null;
            }
            await user.UnlinkAsync(providerId);
            return ExpectedUser(expectedUserId) == null ? null : CurrentUser;
        }, token);

        /// <summary>异步获取会话令牌。</summary>
        public Task<string> GetSessionTokenAsync(bool forceRefresh, CancellationToken token) => RunAsync(async () =>
        {
            var user = sdk.CurrentUser;
            if (user == null)
            {
                return null;
            }
            string userId = user.UserId;
            string result = await user.TokenAsync(forceRefresh);
            return !token.IsCancellationRequested && ExpectedUser(userId) != null ? result : null;
        }, token);

        /// <summary>根据传入参数取得预期用户。</summary>
        private global::Firebase.Auth.FirebaseUser ExpectedUser(string id)
        {
            var user = sdk.CurrentUser;
            return user != null && user.UserId == id ? user : null;
        }

        /// <summary>构建 Credential。</summary>
        private static Credential BuildCredential(IdentityProof proof)
        {
            if (proof == null)
            {
                return null;
            }
            switch (proof.Provider)
            {
                case IdentityProvider.Apple when proof.Kind == IdentityTokenKind.IdToken && !string.IsNullOrEmpty(proof.RawNonce):
                    return global::Firebase.Auth.OAuthProvider.GetCredential("apple.com", proof.Token, proof.RawNonce, proof.AccessToken);
                case IdentityProvider.Google when proof.Kind == IdentityTokenKind.IdToken:
                    return global::Firebase.Auth.GoogleAuthProvider.GetCredential(proof.Token, proof.AccessToken);
                case IdentityProvider.Facebook when proof.Kind == IdentityTokenKind.AccessToken:
                    return global::Firebase.Auth.FacebookAuthProvider.GetCredential(proof.Token);
                case IdentityProvider.Facebook when proof.Kind == IdentityTokenKind.IdToken && !string.IsNullOrEmpty(proof.RawNonce):
                    return global::Firebase.Auth.OAuthProvider.GetCredential("facebook.com", proof.Token, proof.RawNonce, null);
                default:
                    return null;
            }
        }

        /// <summary>结束当前登录会话。</summary>
        public void SignOut()
        {
            FirebaseManager.MainThread();
            if (!busy && !disposed)
            {
                sdk.SignOut();
            }
        }

        private async Task<T> RunAsync<T>(Func<Task<T>> operation, CancellationToken token) where T : class
        {
            FirebaseManager.MainThread();
            if (busy || disposed || token.IsCancellationRequested)
            {
                return null;
            }
            busy = true;
            try
            {
                return await operation();
            }
            catch (FirebaseException error)
            {
                Logger.Warn("Firebase Auth operation failed: " + (global::Firebase.Auth.AuthError)error.ErrorCode);
                return null;
            }
            finally
            {
                busy = false;
                if (disposed)
                {
                    owner = null;
                }
            }
        }

        /// <summary>调用 FirebaseManager.MainThread 完成就绪。</summary>
        private void Ready()
        {
            FirebaseManager.MainThread();
            if (disposed)
            {
                throw new ObjectDisposedException(nameof(FirebaseAuthBackend));
            }
        }

        /// <summary>结束Firebase 认证后端对相关资源的持有，并执行该类型的清理流程。</summary>
        public void Dispose()
        {
            FirebaseManager.MainThread();
            disposed = true;
            if (!busy && ReferenceEquals(owner, this))
            {
                owner = null;
            }
        }
    }
}
#endif
