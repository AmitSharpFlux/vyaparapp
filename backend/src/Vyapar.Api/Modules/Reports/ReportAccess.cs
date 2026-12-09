using Vyapar.Api.Modules.Authorization;
using Vyapar.Application.Reports;

namespace Vyapar.Api.Modules.Reports;

/// <summary>
/// Report permissions. Every report needs <c>reports.access</c> plus the view permissions of the data it shows, so
/// a report never reveals more than the matching screens would. Exports also need <c>reports.export</c>.
/// </summary>
public static class ReportAccess
{
    public static IReadOnlyList<string> Required(ReportDefinitionInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        return info.Key switch
        {
            "payments.invoices" or "payments.outstanding" => [PermissionCodes.InvoicesView],
            "customers.top" or "customers.purchase_history" or "customers.outstanding" => [PermissionCodes.CustomersView, PermissionCodes.InvoicesView],
            "customers.credit" => [PermissionCodes.CustomersView, PermissionCodes.CustomerCreditView],
            "products.price_history" => [PermissionCodes.PricingHistoryView],
            "inventory.valuation" => [PermissionCodes.InventoryView, PermissionCodes.InventoryValuationView],
            _ => info.Area switch
            {
                ReportAreas.Sales or ReportAreas.Products => [PermissionCodes.InvoicesView],
                ReportAreas.Orders => [PermissionCodes.OrdersView],
                ReportAreas.Payments => [PermissionCodes.PaymentsView],
                ReportAreas.Customers => [PermissionCodes.CustomersView],
                ReportAreas.Inventory => [PermissionCodes.InventoryView],
                ReportAreas.Returns => [PermissionCodes.ReturnsView],
                _ => [PermissionCodes.ShopsManage],
            },
        };
    }

    /// <summary>Dashboard sections and the permission each needs (approvals follow the sections they count).</summary>
    public static readonly IReadOnlyList<(DashboardSections Section, string Permission)> DashboardSectionPermissions =
    [
        (DashboardSections.Sales, PermissionCodes.InvoicesView),
        (DashboardSections.Orders, PermissionCodes.OrdersView),
        (DashboardSections.Invoices, PermissionCodes.InvoicesView),
        (DashboardSections.Payments, PermissionCodes.PaymentsView),
        (DashboardSections.Customers, PermissionCodes.CustomersView),
        (DashboardSections.Returns, PermissionCodes.ReturnsView),
        (DashboardSections.Inventory, PermissionCodes.InventoryView),
    ];
}
