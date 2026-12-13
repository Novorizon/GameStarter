using System;
using System.Collections.Generic;

namespace Game.Framework.Payments
{
    /// <summary>商品目录使用的购买类型。</summary>
    public enum StoreProductKind
    {
        /// <summary>可消耗商品，例如可重复购买的金币包。</summary>
        Consumable,
        /// <summary>一次购买、持续拥有的商品，例如永久去广告。</summary>
        NonConsumable,
        /// <summary>按订阅有效期提供权益的商品。</summary>
        Subscription
    }

    /// <summary>一次购买、查单或订单处理的结果，供调用方决定提示和后续操作。</summary>
    public enum OrderStatus
    {
        /// <summary>当前无法执行操作，例如商店尚未就绪或购买前已断网。</summary>
        Unavailable,
        /// <summary>本次操作已完成。查单时，各笔订单的处理结果见 PaymentBatchResult.Orders。</summary>
        Succeeded,
        /// <summary>客户端已调用商店购买接口，付款结果由商店回调通知。</summary>
        Pending,
        /// <summary>商店报告付款仍在等待，例如等待家长批准。</summary>
        Deferred,
        /// <summary>调用方取消了本次操作的等待。</summary>
        Cancelled,
        /// <summary>正在购买或查单，当前操作需要稍后再发起。</summary>
        Busy,
        /// <summary>指定商品未找到或商店当前不允许购买。</summary>
        ProductUnavailable,
        /// <summary>客户端尚不能确定是否扣款。商店仍可能送达订单，应先查单。</summary>
        OutcomeUnknown,
        /// <summary>仍有订单需要后续补单处理，例如 GameServer 要求稍后再验单。</summary>
        RetryRequired,
        /// <summary>GameServer 已发货，客户端仍需通过 Unity IAP 向商店完成确认。</summary>
        Unconfirmed,
        /// <summary>同一笔订单连续三次等待 GameServer 验单回复超时，可在下次补单时重试。</summary>
        VerificationTimedOut,
        /// <summary>GameServer 明确拒绝这笔交易，当前会话结束该笔订单的处理。</summary>
        VerificationRejected
    }

    /// <summary>商品目录条目。初始化时提供商品标识和类型，商店加载后补上本地价格、币种和可购买状态。</summary>
    public sealed class StoreProduct
    {
        /// <summary>游戏内商品 ID，传给 IapManager.Purchase。</summary>
        public string Id { get; }
        /// <summary>该商品在当前发行商店后台配置的商品 ID。</summary>
        public string StoreId { get; }
        public StoreProductKind Kind { get; }
        public string LocalizedPrice { get; }
        public string Currency { get; }
        public bool CanPurchase { get; }

        public StoreProduct(string id, string storeId, StoreProductKind kind, string localizedPrice = null, string currency = null, bool canPurchase = false)
        {
            Id = id;
            StoreId = storeId;
            Kind = kind;
            LocalizedPrice = localizedPrice;
            Currency = currency;
            CanPurchase = canPurchase;
        }
    }

    /// <summary>从商店订单读取的交易标识和凭证，供 GameServer 验单、客户端确认订单。</summary>
    public sealed class PurchaseReceipt
    {
        public string Store { get; }
        public string ProductId { get; }
        public string TransactionId { get; }
        public string Receipt { get; }
        /// <summary>Apple 返回的签名交易数据，商店未提供时为空。</summary>
        public string AppleJws { get; }
        /// <summary>为 true 时，GameServer 发货后客户端还需向商店确认这笔交易。</summary>
        public bool RequiresConfirmation { get; }
        /// <summary>用商店名和交易 ID 识别同一笔订单，合并购买回调和查单返回的重复交易。</summary>
        public string IdempotencyKey => Store + ":" + TransactionId;

        public PurchaseReceipt(string store, string productId, string transactionId, string receipt, string appleJws = null, bool requiresConfirmation = true)
        {
            Store = store;
            ProductId = productId;
            TransactionId = transactionId;
            Receipt = receipt;
            AppleJws = appleJws;
            RequiresConfirmation = requiresConfirmation;
        }

        public override string ToString() => Store + " purchase (receipt redacted)";
    }


    /// <summary>一次购买或单笔订单的处理结果。商店尚未提供交易时，TransactionId 可以为空。</summary>
    public readonly struct Order
    {
        public OrderStatus Status { get; }
        public string ProductId { get; }
        public string TransactionId { get; }

        internal Order(OrderStatus status, string productId, string transactionId = null)
        {
            Status = status;
            ProductId = productId;
            TransactionId = transactionId;
        }
    }

    /// <summary>一轮补单或恢复购买的结果，包含本轮处理的各笔订单。</summary>
    public readonly struct PaymentBatchResult
    {
        /// <summary>本轮查单的整体状态。需要补单时为 RetryRequired，处理完毕时为 Succeeded，即使其中有订单被拒绝。</summary>
        public OrderStatus Status { get; }
        /// <summary>按交易分别报告处理结果，例如 VerificationRejected 或 VerificationTimedOut。</summary>
        public IReadOnlyList<Order> Orders { get; }

        internal PaymentBatchResult(OrderStatus status, IReadOnlyList<Order> orders = null)
        {
            Status = status;
            Orders = orders ?? Array.Empty<Order>();
        }
    }
}
