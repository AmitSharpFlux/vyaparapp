using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vyapar.Api.Modules.Inventory.DTOs;
using Vyapar.Application.Common.Models;

namespace Vyapar.Api.Modules.Inventory;

[ApiController, Authorize, Route("api/v1")]
public sealed class WarehouseController(WarehouseService warehouses) : ControllerBase
{
    [HttpGet("inventory/settings")]
    public async Task<ActionResult<InventorySettingsResponse>> Settings(CancellationToken ct) =>
        Ok(await warehouses.GetSettingsAsync(ct));

    /// <summary>Enable or disable inventory for the shop and configure negative stock, alerts, reservation, approval, valuation and the default warehouse.</summary>
    [HttpPut("inventory/settings")]
    public async Task<ActionResult<InventorySettingsResponse>> UpdateSettings(InventorySettingsRequest request, CancellationToken ct) =>
        Ok(await warehouses.UpdateSettingsAsync(request, ct));

    [HttpGet("warehouses")]
    public async Task<ActionResult<IReadOnlyList<WarehouseResponse>>> List([FromQuery] bool includeInactive, CancellationToken ct) =>
        Ok(await warehouses.ListAsync(includeInactive, ct));

    [HttpGet("warehouses/{warehouseId:guid}")]
    public async Task<ActionResult<WarehouseResponse>> Get(Guid warehouseId, CancellationToken ct) =>
        Ok(await warehouses.GetAsync(warehouseId, ct));

    [HttpPost("warehouses")]
    public async Task<ActionResult<WarehouseResponse>> Create(WarehouseRequest request, CancellationToken ct)
    {
        var created = await warehouses.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { warehouseId = created.WarehouseId }, created);
    }

    [HttpPut("warehouses/{warehouseId:guid}")]
    public async Task<ActionResult<WarehouseResponse>> Update(Guid warehouseId, WarehouseRequest request, CancellationToken ct) =>
        Ok(await warehouses.UpdateAsync(warehouseId, request, ct));

    [HttpPost("warehouses/{warehouseId:guid}/activate")]
    public async Task<ActionResult<WarehouseResponse>> Activate(Guid warehouseId, CancellationToken ct) =>
        Ok(await warehouses.SetActiveAsync(warehouseId, true, ct));

    [HttpPost("warehouses/{warehouseId:guid}/deactivate")]
    public async Task<ActionResult<WarehouseResponse>> Deactivate(Guid warehouseId, CancellationToken ct) =>
        Ok(await warehouses.SetActiveAsync(warehouseId, false, ct));
}

[ApiController, Authorize, Route("api/v1/inventory")]
public sealed class InventoryController(
    InventoryStockService stock,
    InventoryTransactionService transactions,
    StockValuationService valuation) : ControllerBase
{
    [HttpGet("dashboard")]
    public async Task<ActionResult<InventoryDashboardResponse>> Dashboard(CancellationToken ct) => Ok(await stock.DashboardAsync(ct));

    [HttpGet("stock")]
    public async Task<ActionResult<PagedResult<StockResponse>>> Stock([FromQuery] StockListRequest request, CancellationToken ct) =>
        Ok(await stock.SearchAsync(request, ct));

    [HttpGet("stock/skus/{productSkuId:guid}")]
    public async Task<ActionResult<SkuStockResponse>> StockForSku(Guid productSkuId, CancellationToken ct) =>
        Ok(await stock.GetForSkuAsync(productSkuId, ct));

    [HttpGet("warehouses/{warehouseId:guid}/stock")]
    public async Task<ActionResult<PagedResult<StockResponse>>> StockForWarehouse(
        Guid warehouseId, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default) =>
        Ok(await stock.SearchAsync(new StockListRequest { WarehouseId = warehouseId, InStockOnly = true, Page = page, PageSize = Math.Clamp(pageSize, 1, 200) }, ct));

    [HttpPost("stock-in")]
    public async Task<ActionResult<StockInResponse>> StockIn(StockInRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await stock.StockInAsync(request, ct));

    [HttpPut("thresholds")]
    public async Task<ActionResult<IReadOnlyList<StockResponse>>> Thresholds(ThresholdsRequest request, CancellationToken ct) =>
        Ok(await stock.SetThresholdsAsync(request, ct));

    [HttpGet("low-stock")]
    public async Task<ActionResult<PagedResult<StockResponse>>> LowStock(
        [FromQuery] Guid? warehouseId, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default) =>
        Ok(await stock.LowStockAsync(warehouseId, Math.Max(1, page), Math.Clamp(pageSize, 1, 200), ct));

    [HttpGet("transactions")]
    public async Task<ActionResult<PagedResult<InventoryTransactionResponse>>> Transactions([FromQuery] TransactionListRequest request, CancellationToken ct) =>
        Ok(await transactions.SearchAsync(request, ct));

    [HttpGet("valuation")]
    public async Task<ActionResult<ValuationResponse>> Valuation([FromQuery] ValuationRequest request, CancellationToken ct) =>
        Ok(await valuation.GetAsync(request, ct));
}

[ApiController, Authorize, Route("api/v1/inventory/adjustments")]
public sealed class StockAdjustmentController(StockAdjustmentService adjustments) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<StockAdjustmentResponse>>> Search([FromQuery] InventoryDocumentListRequest request, CancellationToken ct) =>
        Ok(await adjustments.SearchAsync(request, ct));

    [HttpGet("{adjustmentId:guid}")]
    public async Task<ActionResult<StockAdjustmentResponse>> Get(Guid adjustmentId, CancellationToken ct) =>
        Ok(await adjustments.GetAsync(adjustmentId, ct));

    [HttpPost]
    public async Task<ActionResult<StockAdjustmentResponse>> Create(StockAdjustmentRequest request, CancellationToken ct)
    {
        var created = await adjustments.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { adjustmentId = created.InventoryAdjustmentId }, created);
    }

    [HttpPost("{adjustmentId:guid}/approve")]
    public async Task<ActionResult<StockAdjustmentResponse>> Approve(Guid adjustmentId, InventoryDecisionRequest request, CancellationToken ct) =>
        Ok(await adjustments.ApproveAsync(adjustmentId, request, ct));

    [HttpPost("{adjustmentId:guid}/reject")]
    public async Task<ActionResult<StockAdjustmentResponse>> Reject(Guid adjustmentId, InventoryDecisionRequest request, CancellationToken ct) =>
        Ok(await adjustments.RejectAsync(adjustmentId, request, ct));

    [HttpPost("{adjustmentId:guid}/cancel")]
    public async Task<ActionResult<StockAdjustmentResponse>> Cancel(Guid adjustmentId, InventoryDecisionRequest request, CancellationToken ct) =>
        Ok(await adjustments.CancelAsync(adjustmentId, request, ct));
}

[ApiController, Authorize, Route("api/v1/inventory/transfers")]
public sealed class WarehouseTransferController(WarehouseTransferService transfers) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<WarehouseTransferResponse>>> Search([FromQuery] InventoryDocumentListRequest request, CancellationToken ct) =>
        Ok(await transfers.SearchAsync(request, ct));

    [HttpGet("{transferId:guid}")]
    public async Task<ActionResult<WarehouseTransferResponse>> Get(Guid transferId, CancellationToken ct) =>
        Ok(await transfers.GetAsync(transferId, ct));

    [HttpPost]
    public async Task<ActionResult<WarehouseTransferResponse>> Create(WarehouseTransferRequest request, CancellationToken ct)
    {
        var created = await transfers.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { transferId = created.WarehouseTransferId }, created);
    }

    [HttpPost("{transferId:guid}/complete")]
    public async Task<ActionResult<WarehouseTransferResponse>> Complete(Guid transferId, CancellationToken ct) =>
        Ok(await transfers.CompleteAsync(transferId, ct));

    [HttpPost("{transferId:guid}/cancel")]
    public async Task<ActionResult<WarehouseTransferResponse>> Cancel(Guid transferId, CancelTransferRequest request, CancellationToken ct) =>
        Ok(await transfers.CancelAsync(transferId, request, ct));
}
