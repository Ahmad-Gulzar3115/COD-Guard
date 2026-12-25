using CODGuard.Core.Common;
using CODGuard.Core.Models;

namespace CODGuard.Core.Interfaces;

public interface IOrderService
{
    /// <summary>
    /// Validates (R10), applies the duplicate rules (R1), scores risk (R8), generates the OrderNo and
    /// saves a Pending order. Prices are always read from the database.
    /// </summary>
    Task<ServiceResult<OrderCreated>> CreateOrderAsync(CreateOrderCommand command);

    Task<CustomerLookup?> FindCustomerByPhoneAsync(string phone);

    /// <summary>Admin order list: filtered, newest first, paged.</summary>
    Task<PagedResult<OrderListRow>> GetOrdersAsync(OrderFilter filter, int page, int pageSize);

    /// <summary>Admin view of any order.</summary>
    Task<OrderSummary?> GetOrderAsync(int id);

    /// <summary>R11: returns the order only if it belongs to this customer login; otherwise null.</summary>
    Task<OrderSummary?> GetCustomerOrderAsync(int id, string userId);

    Task<bool> OrderExistsAsync(int id);

    /// <summary>
    /// Assigns a Pending order to an agent. rowVersion is the value the admin saw: if the order changed
    /// since, the save fails with a friendly concurrency message.
    /// </summary>
    Task<ServiceResult<string>> AssignAgentAsync(int orderId, string agentId, byte[] rowVersion);

    /// <summary>
    /// Admin cancel of a Pending or Confirmed order before dispatch. Restores stock if it was reserved (R9).
    /// The reason is kept on the order's note.
    /// </summary>
    Task<ServiceResult> CancelOrderAsync(int orderId, string reason, byte[] rowVersion);
}
