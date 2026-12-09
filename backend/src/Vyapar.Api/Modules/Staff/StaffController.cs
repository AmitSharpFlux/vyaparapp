using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Vyapar.Api.Modules.Staff;

/// <summary>Staff of the current business. Every action requires <c>users.manage</c>.</summary>
[ApiController, Authorize, Route("api/v1/staff")]
public sealed class StaffController(StaffService staff) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<StaffMemberResponse>>> List(CancellationToken ct) => Ok(await staff.ListAsync(ct));

    [HttpGet("roles")]
    public async Task<ActionResult<IReadOnlyList<StaffRoleResponse>>> Roles(CancellationToken ct) => Ok(await staff.RolesAsync(ct));

    [HttpPost]
    public async Task<ActionResult<StaffMemberResponse>> Add(AddStaffMemberRequest request, CancellationToken ct)
    {
        var member = await staff.AddAsync(request, ct);
        return Created($"api/v1/staff/{member.UserId}", member);
    }

    [HttpPut("{userId:guid}/role")]
    public async Task<ActionResult<StaffMemberResponse>> ChangeRole(Guid userId, ChangeStaffRoleRequest request, CancellationToken ct) =>
        Ok(await staff.ChangeRoleAsync(userId, request, ct));

    [HttpPut("{userId:guid}/status")]
    public async Task<ActionResult<StaffMemberResponse>> SetStatus(Guid userId, SetStaffStatusRequest request, CancellationToken ct) =>
        Ok(await staff.SetStatusAsync(userId, request, ct));
}
