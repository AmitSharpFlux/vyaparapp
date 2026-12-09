using Microsoft.EntityFrameworkCore;
using Vyapar.Application.Reports;
using Vyapar.Domain.Entities.Inventory;
using Vyapar.Domain.Entities.Reports;
using Vyapar.Infrastructure.Persistence;

namespace Vyapar.Infrastructure.Reporting;

/// <summary>Report export rows of the current tenant (query filter), narrowed to the requesting user.</summary>
public sealed class ReportExportStore(VyaparDbContext db) : IReportExportStore
{
    public async Task QueueAsync(ReportExport reportExport, OutboxMessage message, CancellationToken cancellationToken)
    {
        db.ReportExports.Add(reportExport);
        db.OutboxMessages.Add(message);
        await db.SaveChangesAsync(cancellationToken);
    }

    public Task<ReportExport?> GetAsync(Guid reportExportId, Guid requestedByUserId, CancellationToken cancellationToken) =>
        db.ReportExports.AsNoTracking()
            .SingleOrDefaultAsync(x => x.ReportExportId == reportExportId && x.RequestedByUserId == requestedByUserId, cancellationToken);

    public async Task<(List<ReportExport> Items, int TotalCount)> ListAsync(
        Guid requestedByUserId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = db.ReportExports.AsNoTracking().Where(x => x.RequestedByUserId == requestedByUserId);
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(x => x.RequestedAt)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return (items, total);
    }
}
