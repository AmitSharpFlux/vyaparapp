using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vyapar.Api.Modules.Products.DTOs;

namespace Vyapar.Api.Modules.Products;

/// <summary>Measurement units and unit conversions.</summary>
[ApiController, Authorize, Route("api/v1")]
public sealed class UnitController(UnitService units) : ControllerBase
{
    /// <summary>System units plus the business's own. Filter by <c>category</c> (weight, volume, count, length).</summary>
    [HttpGet("units")]
    public async Task<ActionResult<IReadOnlyList<UnitResponse>>> List([FromQuery] string? category, [FromQuery] bool includeInactive = false, CancellationToken ct = default) =>
        Ok(await units.ListAsync(category, includeInactive, ct));

    [HttpGet("units/{unitId:guid}")]
    public async Task<ActionResult<UnitResponse>> Get(Guid unitId, CancellationToken ct) => Ok(await units.GetAsync(unitId, ct));

    [HttpPost("units")]
    public async Task<ActionResult<UnitResponse>> Create(CreateUnitRequest request, CancellationToken ct)
    {
        var unit = await units.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { unitId = unit.MeasurementUnitId }, unit);
    }

    /// <summary>Only the business's own units can change; built-in units return 409.</summary>
    [HttpPut("units/{unitId:guid}")]
    public async Task<ActionResult<UnitResponse>> Update(Guid unitId, UpdateUnitRequest request, CancellationToken ct) => Ok(await units.UpdateAsync(unitId, request, ct));

    [HttpPut("units/{unitId:guid}/activation")]
    public async Task<ActionResult<UnitResponse>> SetActivation(Guid unitId, SetActivationRequest request, CancellationToken ct) =>
        Ok(await units.SetActivationAsync(unitId, request.IsActive, ct));

    [HttpGet("unit-conversions")]
    public async Task<ActionResult<IReadOnlyList<UnitConversionResponse>>> ListConversions([FromQuery] string? category, CancellationToken ct) =>
        Ok(await units.ListConversionsAsync(category, ct));

    /// <summary>Adds "1 from = factor to" for units of the same category; 409 if the units are already connected.</summary>
    [HttpPost("unit-conversions")]
    public async Task<ActionResult<UnitConversionResponse>> CreateConversion(CreateUnitConversionRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await units.CreateConversionAsync(request, ct));

    [HttpDelete("unit-conversions/{conversionId:guid}")]
    public async Task<IActionResult> DeleteConversion(Guid conversionId, CancellationToken ct)
    {
        await units.DeleteConversionAsync(conversionId, ct);
        return NoContent();
    }

    /// <summary>Converts a quantity between two units of the same category, chaining stored conversions.</summary>
    [HttpGet("unit-conversions/convert")]
    public async Task<ActionResult<UnitConversionResult>> Convert([FromQuery] decimal quantity, [FromQuery] Guid fromUnitId, [FromQuery] Guid toUnitId, CancellationToken ct) =>
        Ok(await units.ConvertAsync(quantity, fromUnitId, toUnitId, ct));
}
