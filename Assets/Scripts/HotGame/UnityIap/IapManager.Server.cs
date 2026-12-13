using System;
using System.Threading;
using System.Threading.Tasks;
using Game.Framework.Network;
using Game.HotUpdate.Client.Protocol;

namespace Game.Framework.Payments
{
    public sealed partial class IapManager
    {
        private const int MaxVerifyAttempts = 3;
        private static readonly TimeSpan VerifyTimeout = TimeSpan.FromSeconds(5);

        /// <summary>向 GameServer 发送订单凭证，并按回复结果调用对应处理方法。</summary>
        private async Task<Order> VerifyAsync(PurchaseReceipt receipt, TaskCompletionSource<Order> completion, CancellationToken token)
        {
            IapVerifyRequest request = new()
            {
                Store = receipt.Store,
                ProductId = receipt.ProductId,
                TransactionId = receipt.TransactionId,
                Receipt = receipt.Receipt ?? string.Empty,
                AppleJws = receipt.AppleJws ?? string.Empty
            };
            try
            {
                for (int attempt = 0; attempt < MaxVerifyAttempts; attempt++)
                {
                    Response<IapVerifyResponse> result;
                    using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
                    {
                        deadline.CancelAfter(VerifyTimeout);
                        try
                        {
                            result = await NetworkManager.RequestAsync<IapVerifyResponse>((int)MessageId.IapVerify, request, deadline.Token);
                        }
                        catch (OperationCanceledException) when (!token.IsCancellationRequested && deadline.IsCancellationRequested)
                        {
                            continue;
                        }
                    }

                    token.ThrowIfCancellationRequested();
                    if (result.Status == ResponseStatus.Timeout)
                    {
                        continue;
                    }
                    if (!result.Success)
                    {
                        return HandleFailure(receipt, completion, OrderStatus.RetryRequired);
                    }

                    var reply = result.Value;
                    if (reply.Result == IapVerifyResult.Granted)
                    {
                        return await HandleSuccessAsync(receipt, completion, token);
                    }
                    if (reply.Result == IapVerifyResult.Rejected)
                    {
                        return HandleFailure(receipt, completion, OrderStatus.VerificationRejected);
                    }

                    return HandleFailure(receipt, completion, OrderStatus.RetryRequired);
                }

                return HandleFailure(receipt, completion, OrderStatus.VerificationTimedOut);
            }
            catch (OperationCanceledException)
            {
                return HandleFailure(receipt, completion, OrderStatus.RetryRequired);
            }
            catch (Exception error)
            {
                Logger.Warn("IAP verification failed: " + error.GetType().Name);
                return HandleFailure(receipt, completion, OrderStatus.RetryRequired);
            }
        }
    }
}
