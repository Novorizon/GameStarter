using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Game.Framework.Network;
using Game.Framework.Payments.UnityIap;
using PurchaseFailureReason = UnityEngine.Purchasing.PurchaseFailureReason;

namespace Game.Framework.Payments
{
    /// <summary>为当前登录会话协调商店订单。请在 Unity 主线程初始化、调用和释放。</summary>
    public sealed partial class IapManager : Singleton<IapManager>
    {
        private readonly Dictionary<string, Task<Order>> processing = new Dictionary<string, Task<Order>>(StringComparer.Ordinal);
        private readonly HashSet<string> unconfirmedOrders = new HashSet<string>(StringComparer.Ordinal);
        private readonly CancellationTokenSource session = new CancellationTokenSource();
        private Store store;
        private Task<PaymentBatchResult> recovery;
        private bool reconciled;

        private bool recoveryRequested;
        private bool disposed;

        /// <summary>按商品 ID 通知商城 Unity IAP 返回的原始失败原因，包括 UserCancelled。</summary>
        public event Action<string, PurchaseFailureReason> PurchaseFailed;
        /// <summary>本地等待购买结果超时或商店断线，尚未收到商店的购买结果。</summary>
        public event Action<string> PurchaseOutcomeUnknown;
        /// <summary>商店报告该商品仍在等待付款或审批。</summary>
        public event Action<string> PurchaseDeferred;

        /// <summary>商店可用且本会话已完成一轮查单处理。个别订单仍可能需要重试发货或补确认。</summary>
        public bool IsReady => !disposed && reconciled && store?.IsReady == true;
        /// <summary>正在购买或查单，此时发起新的购买会返回 Busy。</summary>
        public bool IsBusy => store?.IsPurchasing == true || recovery != null;
        /// <summary>商城可从已加载的商品目录读取本地价格和可购买状态。加载前为空。</summary>
        public IReadOnlyList<StoreProduct> Products => store?.Products ?? Array.Empty<StoreProduct>();

        private static Order Result(OrderStatus status, PurchaseReceipt receipt) => new Order(status, receipt.ProductId, receipt.TransactionId);


        /// <summary>为当前玩家创建商店，连接 Unity IAP、加载商品并进行首次查单。</summary>
        /// <remarks>
        /// 在 GameServer 登录成功后对本实例调用一次。accountToken 由服务端分配并稳定标识该玩家。
        /// 切换账号时先统一释放游戏状态，回到登录界面后为新会话重新初始化。
        /// </remarks>
        public async Task<OrderStatus> InitializeAsync(IReadOnlyCollection<StoreProduct> catalog, Guid accountToken, CancellationToken token = default)
        {
            if (accountToken == Guid.Empty || !IsValidCatalog(catalog))
            {
                return OrderStatus.Unavailable;
            }

            try
            {
                store = new Store(catalog, accountToken);
            }
            catch (Exception error)
            {
                Logger.Warn("IAP store setup failed: " + error.Message);
                return OrderStatus.Unavailable;
            }
            store.PurchasePending += OnPurchasePending;
            store.PurchaseFailed += OnPurchaseFailed;
            store.PurchaseOutcomeUnknown += OnPurchaseOutcomeUnknown;
            store.PurchaseDeferred += OnPurchaseDeferred;
            store.RecoveryRequested += OnRecoveryRequested;

            if (!await store.InitializeAsync(token))
            {
                return OrderStatus.Unavailable;
            }

            PaymentBatchResult result = await RecoverAsync(token);
            return result.Status;
        }

        private static bool IsValidCatalog(IReadOnlyCollection<StoreProduct> catalog)
        {
            if (catalog == null || catalog.Count == 0)
            {
                return false;
            }

            var productIds = new HashSet<string>(StringComparer.Ordinal);
            var storeIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var product in catalog)
            {
                if (product == null || string.IsNullOrWhiteSpace(product.Id) || string.IsNullOrWhiteSpace(product.StoreId) || !Enum.IsDefined(typeof(StoreProductKind), product.Kind) || !productIds.Add(product.Id) || !storeIds.Add(product.StoreId))
                {
                    Logger.Warn("IAP requires valid, unique product and store IDs.");
                    return false;
                }
            }

            return true;
        }

        /// <summary>立即发起购买。Pending 表示已调用商店，后续结果通过事件通知商城。</summary>
        public OrderStatus Purchase(string productId) => Purchase(productId, false);

        /// <summary>仅在玩家已知道上一笔可能仍会扣款并主动选择再次支付后调用。交易处理结果由 OrderProcessed 通知。</summary>
        public async Task<Order> RetryPurchaseAsync(string productId, CancellationToken token = default)
        {
            if (!UnityThread.IsMainThread || disposed || store == null || !store.HasUnknownPurchase(productId))
            {
                return new Order(OrderStatus.Unavailable, productId);
            }

            var check = await RecoverAsync(token);
            if (check.Status != OrderStatus.Succeeded && check.Status != OrderStatus.RetryRequired)
            {
                return new Order(check.Status, productId);
            }
            foreach (var order in check.Orders)
            {
                if (order.ProductId == productId)
                {
                    // 同款订单已经交由补单处理。玩家应先查看订单或已到账的权益。
                    return new Order(order.Status, productId, order.TransactionId);
                }
            }

            return new Order(Purchase(productId, true), productId);
        }

        private OrderStatus Purchase(string productId, bool retryUnknownPurchase)
        {
            if (!UnityThread.IsMainThread || !IsReady || !NetworkManager.IsConnected)
            {
                return OrderStatus.Unavailable;
            }
            if (IsBusy)
            {
                return OrderStatus.Busy;
            }
            var status = store.Purchase(productId, retryUnknownPurchase);
            if (status == OrderStatus.OutcomeUnknown)
            {
                OnRecoveryRequested();
            }
            return status;
        }

        /// <summary>主动查询商店订单并尝试补发货或补确认。商店已就绪时也可调用。</summary>
        public Task<PaymentBatchResult> RecoverAsync(CancellationToken token = default) => ReconcileAsync(false, token);

        /// <summary>玩家点击恢复购买时调用。iOS 先请求 App Store 恢复交易再查单，Google Play 直接查单。</summary>
        public Task<PaymentBatchResult> RestoreAsync(CancellationToken token = default) => ReconcileAsync(true, token);


        /// <summary>查商店订单并处理。普通查单复用进行中的任务，恢复购买与进行中的查单冲突时返回 Busy。</summary>
        private async Task<PaymentBatchResult> ReconcileAsync(bool restore, CancellationToken token)
        {
            if (disposed || store == null)
            {
                return new PaymentBatchResult(OrderStatus.Unavailable);
            }

            if (store.IsPurchasing || (restore && recovery != null))
            {
                return new PaymentBatchResult(OrderStatus.Busy);
            }

            if (recovery != null)
            {
                // 普通查单已有任务时，等待它的结果，不再启动另一轮查单。
                try
                {
                    return await TaskUtil.WaitAsync(recovery, token);
                }
                catch (OperationCanceledException)
                {
                    return new PaymentBatchResult(OrderStatus.Cancelled);
                }
            }

            // 先发布本轮任务，让随后到达的普通查单可以等待同一个结果。
            var sharedRecovery = new TaskCompletionSource<PaymentBatchResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            recovery = sharedRecovery.Task;
            PaymentBatchResult result = new PaymentBatchResult(OrderStatus.Unavailable);
            try
            {
                result = await FetchAndProcessOrdersAsync(restore);
            }
            catch (Exception error)
            {
                Logger.Warn("IAP order recovery failed: " + error.GetType().Name);
            }
            finally
            {
                // 唤醒本轮的所有等待者，再允许后续查单开始。
                sharedRecovery.TrySetResult(result);
                recovery = null;
                StartRequestedRecovery();
            }
            try
            {
                return await TaskUtil.WaitAsync(sharedRecovery.Task, token);
            }
            catch (OperationCanceledException)
            {
                return new PaymentBatchResult(OrderStatus.Cancelled);
            }
        }

        /// <summary>查询商店订单、逐笔验单，并汇总本轮结果。</summary>
        private async Task<PaymentBatchResult> FetchAndProcessOrdersAsync(bool restore)
        {
            if (!store.IsReady)
            {
                return new PaymentBatchResult(OrderStatus.Unavailable);
            }

            var receipts = await store.FetchPurchasesAsync(restore, session.Token);
            if (receipts == null)
            {
                return new PaymentBatchResult(OrderStatus.Unavailable);
            }

            var operations = new List<Task<Order>>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var purchaseReceipt in receipts)
            {
                if (seen.Add(purchaseReceipt.IdempotencyKey))
                {
                    Task<Order> operation = Verify(purchaseReceipt);
                    operations.Add(operation);
                }
            }

            var orders = await Task.WhenAll(operations);
            reconciled = true;
            bool retry = Array.Exists(
                orders,
                order => order.Status is OrderStatus.RetryRequired or OrderStatus.Unconfirmed or OrderStatus.VerificationTimedOut);
            var status = retry ? OrderStatus.RetryRequired : OrderStatus.Succeeded;
            return new PaymentBatchResult(status, Array.AsReadOnly(orders));
        }

        /// <summary>按交易去重，调用服务器验单并处理验单结果。</summary>
        private async Task<Order> Verify(PurchaseReceipt purchaseReceipt)
        {
            if (processing.TryGetValue(purchaseReceipt.IdempotencyKey, out var existing))
            {
                return await existing;
            }

            var completion = new TaskCompletionSource<Order>(TaskCreationOptions.RunContinuationsAsynchronously);
            processing.Add(purchaseReceipt.IdempotencyKey, completion.Task);
            try
            {
                if (unconfirmedOrders.Contains(purchaseReceipt.IdempotencyKey))
                {
                    return await HandleSuccessAsync(purchaseReceipt, completion, session.Token);
                }

                return await VerifyAsync(purchaseReceipt, completion, session.Token);
            }
            catch (OperationCanceledException)
            {
                // GameServer 可能已发货但回复尚未到达，下次验单由服务端按交易 ID 去重。
                return HandleFailure(purchaseReceipt, completion, OrderStatus.RetryRequired);
            }
            catch (Exception error)
            {
                Logger.Warn("IAP order processing failed: " + error.GetType().Name);
                return HandleFailure(purchaseReceipt, completion, OrderStatus.RetryRequired);
            }
        }

        private async Task<Order> HandleSuccessAsync(PurchaseReceipt purchaseReceipt, TaskCompletionSource<Order> completion, CancellationToken token)
        {
            OrderStatus status = await ConfirmAsync(purchaseReceipt, token);
            return CompleteOrder(purchaseReceipt, completion, status);
        }

        private Order HandleFailure(PurchaseReceipt purchaseReceipt, TaskCompletionSource<Order> completion, OrderStatus status)
        {
            return CompleteOrder(purchaseReceipt, completion, status);
        }

        private Order CompleteOrder(PurchaseReceipt purchaseReceipt, TaskCompletionSource<Order> completion, OrderStatus status)
        {
            var result = Result(status, purchaseReceipt);
            try
            {
                //todo 实际业务发货
            }
            catch (Exception error)
            {
                Logger.Warn("IAP order listener failed: " + error.GetType().Name);
            }
            completion.TrySetResult(result);
            if (result.Status != OrderStatus.Succeeded && result.Status != OrderStatus.VerificationRejected)
            {
                processing.Remove(purchaseReceipt.IdempotencyKey);
            }
            return result;
        }

        /// <summary>服务器确认已发货后，按需向商店确认交易。</summary>
        private async Task<OrderStatus> ConfirmAsync(PurchaseReceipt purchaseReceipt, CancellationToken token)
        {
            if (!purchaseReceipt.RequiresConfirmation)
            {
                unconfirmedOrders.Remove(purchaseReceipt.IdempotencyKey);
                return OrderStatus.Succeeded;
            }

            unconfirmedOrders.Add(purchaseReceipt.IdempotencyKey);
            if (!await store.ConfirmPurchaseAsync(purchaseReceipt, token))
            {
                return OrderStatus.Unconfirmed;
            }

            unconfirmedOrders.Remove(purchaseReceipt.IdempotencyKey);
            return OrderStatus.Succeeded;
        }

        private void OnPurchasePending(PurchaseReceipt receipt)
        {
            if (!disposed)
            {
                // 商店主动送达的订单直接处理，包括购买界面关闭后才到账的订单。
                _ = Verify(receipt);
                StartRequestedRecovery();
            }
        }

        private void OnPurchaseFailed(string productId, PurchaseFailureReason reason)
        {
            StartRequestedRecovery();
            PurchaseFailed?.Invoke(productId, reason);
        }

        private void OnPurchaseOutcomeUnknown(string productId)
        {
            OnRecoveryRequested();
            PurchaseOutcomeUnknown?.Invoke(productId);
        }

        private void OnPurchaseDeferred(string productId)
        {
            StartRequestedRecovery();
            PurchaseDeferred?.Invoke(productId);
        }

        /// <summary>记录一次补单请求。当前不忙时立即安排查单，忙时等现有操作结束后再执行。</summary>
        private void OnRecoveryRequested()
        {
            if (disposed)
            {
                return;
            }

            if (!store.IsReady)
            {
                reconciled = false;
            }
            recoveryRequested = true;
            StartRequestedRecovery();
        }

        private void StartRequestedRecovery()
        {
            if (!disposed && recoveryRequested && !IsBusy)
            {
                // 回前台、重连等触发的补单独立于初始化，当前交易结束后就能执行。
                recoveryRequested = false;
                _ = RecoverAfterStoreReconnectAsync();
            }
        }

        private async Task RecoverAfterStoreReconnectAsync()
        {
            if (!store.IsReady && !await store.InitializeAsync(session.Token))
            {
                return;
            }
            await RecoverAsync(session.Token);
        }

        public override void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            if (store != null)
            {
                store.PurchasePending -= OnPurchasePending;
                store.PurchaseFailed -= OnPurchaseFailed;
                store.PurchaseOutcomeUnknown -= OnPurchaseOutcomeUnknown;
                store.PurchaseDeferred -= OnPurchaseDeferred;
                store.RecoveryRequested -= OnRecoveryRequested;
            }
            PurchaseFailed = null;
            PurchaseOutcomeUnknown = null;
            PurchaseDeferred = null;
            processing.Clear();
            unconfirmedOrders.Clear();
            EndSession(session);
            store?.Dispose();
        }

        /// <summary>结束 IAP 会话，取消依赖会话令牌的等待并释放令牌源。</summary>
        private static void EndSession(CancellationTokenSource session)
        {
            try
            {
                session.Cancel();
            }
            catch (AggregateException error)
            {
                Logger.Warn("IAP session cancellation failed: " + error.GetType().Name);
            }
            finally
            {
                session.Dispose();
            }
        }
    }
}
