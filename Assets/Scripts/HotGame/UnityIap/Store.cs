using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Purchasing;
using UnityOrder = UnityEngine.Purchasing.Order;

namespace Game.Framework.Payments.UnityIap
{
    /// <summary>持有当前会话的 Unity IAP 控制器，将商店商品和订单回调交给 IapManager。</summary>
    internal sealed class Store : IDisposable
    {
        private static readonly TimeSpan StoreTimeout = TimeSpan.FromSeconds(25);
        private static readonly TimeSpan CheckoutTimeout = TimeSpan.FromMinutes(3);
        private readonly bool isAppleStore;
        private readonly Guid accountToken;
        private readonly StoreProduct[] catalog;
        // 按交易 ID 保存待确认订单，收到商店的已确认订单后移除。
        private readonly Dictionary<string, PendingOrder> pending = new Dictionary<string, PendingOrder>(StringComparer.Ordinal);
        // 同一交易复用正在等待的确认回调，收到商店的确认结果后移除。
        private readonly Dictionary<string, TaskCompletionSource<bool>> confirmations = new Dictionary<string, TaskCompletionSource<bool>>(StringComparer.Ordinal);
        // 本会话已见过的交易 ID，防止把重复送达的订单当作当前购买的新订单。
        private readonly HashSet<string> knownTransactions = new HashSet<string>(StringComparer.Ordinal);
        // 购买结果未知的商品。玩家尚未主动重试时，迟到的明确失败、延迟付款或交易确认可清除标记。
        private readonly HashSet<string> uncertainProducts = new HashSet<string>(StringComparer.Ordinal);
        // 玩家主动重试过的商品，保留到会话结束。仅有商品 ID 的回调无法区分前后两次购买。
        private readonly HashSet<string> retriedProducts = new HashSet<string>(StringComparer.Ordinal);
        // 商店报告仍在等待付款的商品。同款订单转为待确认时移除，查单时按商店返回的延迟订单更新。
        private readonly HashSet<string> deferredProducts = new HashSet<string>(StringComparer.Ordinal);
        private readonly StoreController controller;
        private TaskCompletionSource<bool> fetchingProducts;
        private TaskCompletionSource<bool> restoring;
        private TaskCompletionSource<IReadOnlyList<PurchaseReceipt>> fetchingOrders;
        private CancellationTokenSource checkoutTimeout;
        private string checkoutProduct;
        private bool connectingAndLoading;

        /// <summary>商店主动送达待确认订单时，将凭证交给 IapManager 处理。</summary>
        public event Action<PurchaseReceipt> PurchasePending;
        public event Action<string, PurchaseFailureReason> PurchaseFailed;
        public event Action<string> PurchaseOutcomeUnknown;
        public event Action<string> PurchaseDeferred;
        internal bool IsPurchasing => checkoutProduct != null;
        /// <summary>游戏回到前台或商店连接状态变化需要查单时，通知 IapManager 安排补单。</summary>
        public event Action RecoveryRequested;
        public bool IsReady => Products.Count > 0 && controller.GetConnectionState() == ConnectionState.Connected;
        public IReadOnlyList<StoreProduct> Products { get; private set; } = Array.Empty<StoreProduct>();

        internal Store(IEnumerable<StoreProduct> catalog, Guid accountToken)
        {
            this.catalog = catalog.ToArray();
            this.accountToken = accountToken;
            switch (Application.platform)
            {
                case RuntimePlatform.IPhonePlayer:
                    isAppleStore = true;
                    controller = UnityIAPServices.StoreController(AppleAppStore.Name);
                    break;
                case RuntimePlatform.Android:
                    controller = UnityIAPServices.StoreController(GooglePlay.Name);
                    break;
                default:
                    return;
            }

            controller.ProcessPendingOrdersOnPurchasesFetched(false);
            controller.OnProductsFetched += OnProductsFetched;
            controller.OnProductsFetchFailed += OnProductsFetchFailed;
            controller.OnPurchasePending += OnPurchasePending;
            controller.OnPurchaseFailed += OnPurchaseFailed;
            controller.OnPurchaseDeferred += OnPurchaseDeferred;
            controller.OnPurchaseConfirmed += OnPurchaseConfirmed;
            controller.OnPurchasesFetched += OnPurchasesFetched;
            controller.OnPurchasesFetchFailed += OnPurchasesFetchFailed;
            controller.OnStoreConnected += OnStoreConnected;
            controller.OnStoreDisconnected += OnStoreDisconnected;
            Application.focusChanged += FocusChanged;
        }

        /// <summary>连接 Unity IAP 商店并加载商品目录。</summary>
        public async Task<bool> InitializeAsync(CancellationToken token)
        {
            if (controller == null)
            {
                return false;
            }
            if (IsReady)
            {
                return true;
            }

            using var timeout = StartTimeout(StoreTimeout, token);
            connectingAndLoading = true;
            try
            {
                if (controller.GetConnectionState() != ConnectionState.Connected)
                {
                    await TaskUtil.WaitAsync(controller.Connect(), timeout.Token);
                }
                if (controller.GetConnectionState() != ConnectionState.Connected)
                {
                    return false;
                }

                fetchingProducts = Signal<bool>();
                controller.FetchProductsWithNoRetries(catalog.Select(product => new ProductDefinition(product.Id, product.StoreId, (ProductType)product.Kind)).ToList());
                return await TaskUtil.WaitAsync(fetchingProducts.Task, timeout.Token) && IsReady;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            finally
            {
                fetchingProducts = null;
                connectingAndLoading = false;
            }
        }

        internal bool HasUnknownPurchase(string productId) => uncertainProducts.Contains(productId);

        public OrderStatus Purchase(string productId, bool retryUnknownPurchase)
        {
            if (string.IsNullOrWhiteSpace(productId) || controller.GetProductById(productId) is not Product product || !product.availableToPurchase)
            {
                return OrderStatus.ProductUnavailable;
            }
            if (deferredProducts.Contains(productId))
            {
                return OrderStatus.Deferred;
            }
            if (pending.Values.Any(order => OrderContains(order, productId)))
            {
                return OrderStatus.RetryRequired;
            }
            bool hasUnknownPurchase = uncertainProducts.Contains(productId);
            if (retryUnknownPurchase && !hasUnknownPurchase)
            {
                return OrderStatus.Unavailable;
            }
            if (hasUnknownPurchase && !retryUnknownPurchase)
            {
                return OrderStatus.OutcomeUnknown;
            }

            checkoutProduct = productId;
            if (retryUnknownPurchase)
            {
                retriedProducts.Add(productId);
            }
            checkoutTimeout = new CancellationTokenSource();
            _ = WatchCheckoutAsync(productId, checkoutTimeout);
            try
            {
                controller.AppleStoreExtendedService?.SetAppAccountToken(accountToken);
                controller.GooglePlayStoreExtendedService?.SetObfuscatedAccountId(accountToken.ToString("N"));
                controller.PurchaseProduct(product);
                return OrderStatus.Pending;
            }
            catch (Exception error)
            {
                Logger.Warn("IAP purchase interrupted: " + error.GetType().Name);
                uncertainProducts.Add(productId);
                ClearCheckout();
                return OrderStatus.OutcomeUnknown;
            }
        }

        private async Task WatchCheckoutAsync(string productId, CancellationTokenSource timeout)
        {
            try
            {
                await Task.Delay(CheckoutTimeout, timeout.Token);
                if (checkoutTimeout == timeout)
                {
                    uncertainProducts.Add(productId);
                    ClearCheckout();
                    PurchaseOutcomeUnknown?.Invoke(productId);
                }
            }
            catch (OperationCanceledException)
            {
                // 商店已回调或当前会话已释放。
            }
            finally
            {
                timeout.Dispose();
            }
        }

        private void ClearCheckout()
        {
            checkoutProduct = null;
            var timeout = checkoutTimeout;
            checkoutTimeout = null;
            timeout?.Cancel();
        }

        /// <summary>返回 null 表示无法读取商店订单。</summary>
        public async Task<IReadOnlyList<PurchaseReceipt>> FetchPurchasesAsync(bool restore, CancellationToken token)
        {
            if (!IsReady)
            {
                return null;
            }

            try
            {
                if (restore && isAppleStore)
                {
                    using var restoreTimeout = StartTimeout(CheckoutTimeout, token);
                    if (restoring == null || restoring.Task.IsCompleted)
                    {
                        var signal = Signal<bool>();
                        controller.RestoreTransactions((success, _) => signal.TrySetResult(success));
                        restoring = signal;
                    }
                    if (!await TaskUtil.WaitAsync(restoring.Task, restoreTimeout.Token))
                    {
                        return null;
                    }
                }

                using var timeout = StartTimeout(StoreTimeout, token);
                fetchingOrders = Signal<IReadOnlyList<PurchaseReceipt>>();
                controller.FetchPurchases();
                return await TaskUtil.WaitAsync(fetchingOrders.Task, timeout.Token);
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            finally
            {
                fetchingOrders = null;
            }
        }

        /// <summary>GameServer 已发货后，通过 Unity IAP 向商店确认该笔交易。等待超时返回 false，商店仍可能稍后确认成功。</summary>
        public async Task<bool> ConfirmPurchaseAsync(PurchaseReceipt receipt, CancellationToken token)
        {
            if (controller?.GetConnectionState() != ConnectionState.Connected ||
                !pending.TryGetValue(receipt.TransactionId, out var order))
            {
                return false;
            }

            if (!confirmations.TryGetValue(receipt.TransactionId, out var signal))
            {
                signal = Signal<bool>();
                confirmations.Add(receipt.TransactionId, signal);
                try
                {
                    controller.ConfirmPurchase(order);
                }
                catch
                {
                    confirmations.Remove(receipt.TransactionId);
                    throw;
                }
            }

            using var timeout = StartTimeout(StoreTimeout, token);
            try
            {
                return await TaskUtil.WaitAsync(signal.Task, timeout.Token);
            }
            catch (OperationCanceledException)
            {
                // 本次等待结束后，迟到的确认回调或下次查到的已确认订单仍能更新该笔交易。
                return false;
            }
        }

        private void OnProductsFetched(List<Product> values)
        {
            if (fetchingProducts == null || fetchingProducts.Task.IsCompleted)
            {
                return;
            }
            Products = Array.AsReadOnly(catalog.Select(definition =>
            {
                var product = values.FirstOrDefault(value => value.definition.id == definition.Id);
                return new StoreProduct(definition.Id, definition.StoreId, definition.Kind,
                    product?.metadata.localizedPriceString, product?.metadata.isoCurrencyCode, product?.availableToPurchase == true);
            }).ToArray());
            fetchingProducts.TrySetResult(true);
        }

        private void OnProductsFetchFailed(ProductFetchFailed _) => fetchingProducts?.TrySetResult(false);

        private void OnPurchasePending(PendingOrder order)
        {
            var receipt = RememberPending(order);
            if (receipt != null)
            {
                PurchasePending?.Invoke(receipt);
            }
        }

        private PurchaseReceipt RememberPending(PendingOrder order)
        {
            var receipt = ReadReceipt(order, true);
            if (receipt == null)
            {
                return null;
            }

            bool isNew = knownTransactions.Add(receipt.TransactionId);
            pending[receipt.TransactionId] = order;
            deferredProducts.Remove(receipt.ProductId);
            if (isNew && receipt.ProductId == checkoutProduct)
            {
                ClearCheckout();
            }
            return receipt;
        }

        private void OnPurchaseFailed(FailedOrder order)
        {
            var reason = order.FailureReason;
            bool needsRecovery = reason is PurchaseFailureReason.ExistingPurchasePending or PurchaseFailureReason.DuplicateTransaction or PurchaseFailureReason.PurchaseMissing;
            foreach (var item in order.CartOrdered.Items())
            {
                string productId = item.Product.definition.id;
                FinishCheckout(productId, needsRecovery);
                if (needsRecovery)
                {
                    RecoveryRequested?.Invoke();
                }
                PurchaseFailed?.Invoke(productId, reason);
            }
        }

        private void OnPurchaseDeferred(DeferredOrder order)
        {
            foreach (var item in order.CartOrdered.Items())
            {
                string productId = item.Product.definition.id;
                deferredProducts.Add(productId);
                FinishCheckout(productId, false);
                PurchaseDeferred?.Invoke(productId);
            }
        }

        private void FinishCheckout(string productId, bool outcomeUnknown)
        {
            if (outcomeUnknown)
            {
                uncertainProducts.Add(productId);
            }
            else if (!retriedProducts.Contains(productId))
            {
                uncertainProducts.Remove(productId);
            }
            if (productId == checkoutProduct)
            {
                ClearCheckout();
            }
        }

        private static bool OrderContains(UnityOrder order, string productId)
        {
            return order.CartOrdered.Items().Any(item => item.Product.definition.id == productId);
        }

        private void RememberDeferred(DeferredOrder order)
        {
            foreach (var item in order.CartOrdered.Items())
            {
                deferredProducts.Add(item.Product.definition.id);
            }
        }

        private void OnPurchaseConfirmed(UnityOrder order)
        {
            string transactionId = order.Info.TransactionID;
            if (string.IsNullOrEmpty(transactionId))
            {
                return;
            }

            bool confirmed = order is ConfirmedOrder;
            if (confirmed)
            {
                knownTransactions.Add(transactionId);
                if (pending.Remove(transactionId, out var completed))
                {
                    foreach (var item in completed.CartOrdered.Items())
                    {
                        string productId = item.Product.definition.id;
                        if (!retriedProducts.Contains(productId))
                        {
                            uncertainProducts.Remove(productId);
                        }
                    }
                }
            }
            if (confirmations.Remove(transactionId, out var signal))
            {
                signal.TrySetResult(confirmed);
            }
        }

        private void OnPurchasesFetched(Orders orders)
        {
            // Google Play 也会通过此事件单独投递一笔已确认订单，不能据此清空待付款商品。
            if (isAppleStore || orders.ConfirmedOrders.Count != 1 || orders.PendingOrders.Count != 0 || orders.DeferredOrders.Count != 0)
            {
                deferredProducts.Clear();
            }
            var receipts = new List<PurchaseReceipt>();
            foreach (var order in orders.ConfirmedOrders)
            {
                OnPurchaseConfirmed(order);
                if (order.CartOrdered.Items().Any(item => item.Product.definition.type != ProductType.Consumable))
                {
                    var receipt = ReadReceipt(order, false);
                    if (receipt != null)
                    {
                        receipts.Add(receipt);
                    }
                }
            }
            foreach (var order in orders.PendingOrders)
            {
                var receipt = RememberPending(order);
                if (receipt != null)
                {
                    receipts.Add(receipt);
                }
            }
            foreach (var order in orders.DeferredOrders)
            {
                RememberDeferred(order);
            }

            if (fetchingOrders?.TrySetResult(receipts.AsReadOnly()) != true)
            {
                foreach (var receipt in receipts)
                {
                    if (receipt.RequiresConfirmation)
                    {
                        PurchasePending?.Invoke(receipt);
                    }
                }
            }
        }

        private PurchaseReceipt ReadReceipt(UnityOrder order, bool requiresConfirmation)
        {
            var items = order.CartOrdered.Items().ToArray();
            var definition = items.Length == 1 && items[0].Quantity == 1 ? items[0].Product.definition : null;
            var product = definition == null ? null : catalog.FirstOrDefault(value => value.Id == definition.id && value.StoreId == definition.storeSpecificId);
            string transactionId = order.Info.TransactionID;
            string receipt = order.Info.Receipt;
            string jws = order.Info.Apple?.jwsRepresentation;
            if (string.IsNullOrEmpty(order.StoreName) || product == null || string.IsNullOrWhiteSpace(transactionId) ||
                (string.IsNullOrWhiteSpace(receipt) && string.IsNullOrWhiteSpace(jws)))
            {
                Logger.Warn("IAP skipped an order with an unsupported product or missing transaction data.");
                return null;
            }
            return new PurchaseReceipt(order.StoreName, product.Id, transactionId, receipt, jws, requiresConfirmation);
        }

        private void OnPurchasesFetchFailed(PurchasesFetchFailureDescription _) => fetchingOrders?.TrySetResult(null);

        private void OnStoreConnected()
        {
            if (!connectingAndLoading && Products.Count == 0)
            {
                RecoveryRequested?.Invoke();
            }
        }

        private void FocusChanged(bool focused)
        {
            if (focused)
            {
                RecoveryRequested?.Invoke();
            }
        }

        private void OnStoreDisconnected(StoreConnectionFailureDescription _)
        {
            bool hadProducts = Products.Count > 0;
            ResetStoreState();
            if (hadProducts)
            {
                RecoveryRequested?.Invoke();
            }
        }

        private void ResetStoreState()
        {
            Products = Array.Empty<StoreProduct>();
            fetchingProducts?.TrySetResult(false);
            restoring?.TrySetResult(false);
            fetchingOrders?.TrySetResult(null);
            if (checkoutProduct != null)
            {
                string productId = checkoutProduct;
                uncertainProducts.Add(productId);
                ClearCheckout();
                PurchaseOutcomeUnknown?.Invoke(productId);
            }
        }

        public void Dispose()
        {
            ResetStoreState();
            if (controller != null)
            {
                Application.focusChanged -= FocusChanged;
                controller.OnProductsFetched -= OnProductsFetched;
                controller.OnProductsFetchFailed -= OnProductsFetchFailed;
                controller.OnPurchasePending -= OnPurchasePending;
                controller.OnPurchaseFailed -= OnPurchaseFailed;
                controller.OnPurchaseDeferred -= OnPurchaseDeferred;
                controller.OnPurchaseConfirmed -= OnPurchaseConfirmed;
                controller.OnPurchasesFetched -= OnPurchasesFetched;
                controller.OnPurchasesFetchFailed -= OnPurchasesFetchFailed;
                controller.OnStoreConnected -= OnStoreConnected;
                controller.OnStoreDisconnected -= OnStoreDisconnected;
            }
            foreach (var signal in confirmations.Values)
            {
                signal.TrySetResult(false);
            }
            confirmations.Clear();
            pending.Clear();
        }

        private static TaskCompletionSource<T> Signal<T>() => new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);

        private static CancellationTokenSource StartTimeout(TimeSpan duration, CancellationToken token)
        {
            var source = CancellationTokenSource.CreateLinkedTokenSource(token);
            source.CancelAfter(duration);
            return source;
        }
    }
}
