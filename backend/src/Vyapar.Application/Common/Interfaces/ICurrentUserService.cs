namespace Vyapar.Application.Common.Interfaces;

public interface ICurrentUserService
{
    Guid? CurrentUserId { get; }
    bool IsAuthenticated { get; }
}
