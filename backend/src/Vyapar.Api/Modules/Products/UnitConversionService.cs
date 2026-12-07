using Vyapar.Api.Modules.Products.DTOs;
using Vyapar.Application.Products;
using Vyapar.Domain.Entities.Products;

namespace Vyapar.Api.Modules.Products;

/// <summary>
/// Unit conversions as a graph over the stored conversion rows (system and business-defined). A factor between
/// two units is found by chaining conversions forwards or backwards (q → kg → g); nothing is hard-coded, and units
/// of different categories are never connected.
/// </summary>
public sealed class UnitConversionGraph
{
    /// <summary>Decimal places kept for derived factors.</summary>
    public const int FactorScale = 10;

    private readonly Dictionary<Guid, MeasurementUnit> units;
    private readonly Dictionary<Guid, List<(Guid To, decimal Factor)>> edges = [];

    public UnitConversionGraph(IEnumerable<MeasurementUnit> units, IEnumerable<UnitConversion> conversions)
    {
        ArgumentNullException.ThrowIfNull(units);
        ArgumentNullException.ThrowIfNull(conversions);
        this.units = units.ToDictionary(x => x.MeasurementUnitId);
        foreach (var c in conversions)
        {
            Edge(c.FromUnitId).Add((c.ToUnitId, c.Factor));
            Edge(c.ToUnitId).Add((c.FromUnitId, 1m / c.Factor));
        }
    }

    public MeasurementUnit? Unit(Guid unitId) => units.GetValueOrDefault(unitId);

    /// <summary>How many <paramref name="to"/> make one <paramref name="from"/>; null when no conversion exists.</summary>
    public decimal? Factor(Guid from, Guid to)
    {
        if (from == to)
        {
            return 1m;
        }

        if (Unit(from) is not { } a || Unit(to) is not { } b || a.UnitCategory != b.UnitCategory)
        {
            return null;
        }

        // Breadth-first: the shortest chain keeps rounding error smallest.
        var visited = new HashSet<Guid> { from };
        var queue = new Queue<(Guid Unit, decimal Factor)>([(from, 1m)]);
        while (queue.Count > 0)
        {
            var (current, factor) = queue.Dequeue();
            foreach (var (next, step) in edges.GetValueOrDefault(current) ?? [])
            {
                if (!visited.Add(next))
                {
                    continue;
                }

                var total = factor * step;
                if (next == to)
                {
                    return Math.Round(total, FactorScale, MidpointRounding.AwayFromZero);
                }

                queue.Enqueue((next, total));
            }
        }

        return null;
    }

    private List<(Guid To, decimal Factor)> Edge(Guid unitId)
    {
        if (!edges.TryGetValue(unitId, out var list))
        {
            list = [];
            edges[unitId] = list;
        }

        return list;
    }
}

/// <summary>Loads the conversion graph visible to the current business and converts quantities.</summary>
public sealed class UnitConversionService(IUnitRepository units)
{
    public async Task<UnitConversionGraph> LoadGraphAsync(CancellationToken cancellationToken) =>
        new(await units.ListUnitsAsync(includeInactive: true, cancellationToken), await units.ListConversionsAsync(cancellationToken));

    public static UnitSummary Summary(MeasurementUnit unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        return new UnitSummary(unit.MeasurementUnitId, unit.UnitCode, unit.UnitName, unit.Symbol, unit.UnitCategory, unit.AllowsDecimal);
    }

    /// <summary>Formats a quantity without trailing zeros (25, 0.5, 1.25).</summary>
    public static string Format(decimal quantity) => quantity.ToString("0.##########", System.Globalization.CultureInfo.InvariantCulture);
}
