using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vyapar.Api.Modules.Customers.DTOs;
using Vyapar.Application.Common.Models;

namespace Vyapar.Api.Modules.Customers;

[ApiController, Authorize, Route("api/v1/customers")]
public sealed class CustomerController(CustomerService customers) : ControllerBase
{
    /// <summary>Paginated list with search, filters and sorting. Defaults to customers of the active shop.</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<CustomerListItemResponse>>> Search([FromQuery] CustomerSearchRequest request, CancellationToken ct) =>
        Ok(await customers.SearchAsync(request, ct));

    [HttpGet("types")]
    public async Task<ActionResult<IReadOnlyList<CustomerTypeResponse>>> Types(CancellationToken ct) => Ok(await customers.ListTypesAsync(ct));

    [HttpGet("{customerId:guid}")]
    public async Task<ActionResult<CustomerResponse>> Get(Guid customerId, CancellationToken ct) => Ok(await customers.GetAsync(customerId, ct));

    /// <summary>Creates a customer in the active shop. Returns 409 with code <c>possible_duplicate</c> unless <c>confirmDuplicate</c> is true.</summary>
    [HttpPost]
    public async Task<ActionResult<CustomerResponse>> Create(CreateCustomerRequest request, CancellationToken ct)
    {
        var customer = await customers.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { customerId = customer.CustomerId }, customer);
    }

    [HttpPut("{customerId:guid}")]
    public async Task<ActionResult<CustomerResponse>> Update(Guid customerId, UpdateCustomerRequest request, CancellationToken ct) =>
        Ok(await customers.UpdateAsync(customerId, request, ct));

    /// <summary>Activates or deactivates a customer. Requires <c>customers.delete</c>.</summary>
    [HttpPut("{customerId:guid}/activation")]
    public async Task<ActionResult<CustomerResponse>> SetActivation(Guid customerId, SetCustomerActivationRequest request, CancellationToken ct) =>
        Ok(await customers.SetActivationAsync(customerId, request.IsActive, ct));

    /// <summary>Checks for possible duplicates (across all shops of the business) before saving.</summary>
    [HttpPost("duplicates/check")]
    public async Task<ActionResult<IReadOnlyList<PossibleDuplicateResponse>>> CheckDuplicates(DuplicateCheckRequest request, CancellationToken ct) =>
        Ok(await customers.CheckDuplicatesAsync(request, ct));

    /// <summary>Makes an existing customer of the business available in the active shop.</summary>
    [HttpPost("{customerId:guid}/link-current-shop")]
    public async Task<ActionResult<CustomerResponse>> LinkToCurrentShop(Guid customerId, CancellationToken ct) =>
        Ok(await customers.LinkToCurrentShopAsync(customerId, ct));
}

[ApiController, Authorize, Route("api/v1/customers/{customerId:guid}/addresses")]
public sealed class CustomerAddressController(CustomerAddressService addresses) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CustomerAddressResponse>>> List(Guid customerId, CancellationToken ct) => Ok(await addresses.ListAsync(customerId, ct));

    [HttpPost]
    public async Task<ActionResult<CustomerAddressResponse>> Add(Guid customerId, CustomerAddressRequest request, CancellationToken ct)
    {
        var address = await addresses.AddAsync(customerId, request, ct);
        return Created($"api/v1/customers/{customerId}/addresses/{address.CustomerAddressId}", address);
    }

    [HttpPut("{addressId:guid}")]
    public async Task<ActionResult<CustomerAddressResponse>> Update(Guid customerId, Guid addressId, CustomerAddressRequest request, CancellationToken ct) =>
        Ok(await addresses.UpdateAsync(customerId, addressId, request, ct));

    [HttpPut("{addressId:guid}/default")]
    public async Task<ActionResult<IReadOnlyList<CustomerAddressResponse>>> SetDefault(Guid customerId, Guid addressId, CancellationToken ct) =>
        Ok(await addresses.SetDefaultAsync(customerId, addressId, ct));

    [HttpDelete("{addressId:guid}")]
    public async Task<ActionResult<IReadOnlyList<CustomerAddressResponse>>> Delete(Guid customerId, Guid addressId, CancellationToken ct) =>
        Ok(await addresses.DeleteAsync(customerId, addressId, ct));
}

[ApiController, Authorize, Route("api/v1/customers/{customerId:guid}/credit")]
public sealed class CustomerCreditController(CustomerCreditService credit) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<CustomerCreditResponse>> Get(Guid customerId, CancellationToken ct) => Ok(await credit.GetAsync(customerId, ct));

    /// <summary>Requires <c>customers.credit.manage</c>.</summary>
    [HttpPut]
    public async Task<ActionResult<CustomerCreditResponse>> Update(Guid customerId, UpdateCustomerCreditRequest request, CancellationToken ct) =>
        Ok(await credit.UpdateAsync(customerId, request, ct));
}
