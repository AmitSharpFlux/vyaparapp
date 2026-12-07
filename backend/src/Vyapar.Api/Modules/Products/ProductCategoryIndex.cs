using Vyapar.Api.Modules.Products.DTOs;
using Vyapar.Domain.Entities.Products;

namespace Vyapar.Api.Modules.Products;

/// <summary>
/// In-memory view of the business's category tree (adjacency list) for levels, paths, subtrees and cycle checks.
/// Category trees are small (hundreds of nodes), so one query plus this index beats recursive SQL per request.
/// </summary>
public sealed class ProductCategoryIndex
{
    private readonly Dictionary<Guid, ProductCategory> byId;
    private readonly ILookup<Guid?, ProductCategory> byParent;

    public ProductCategoryIndex(IReadOnlyCollection<ProductCategory> categories)
    {
        ArgumentNullException.ThrowIfNull(categories);
        All = categories;
        byId = categories.ToDictionary(x => x.ProductCategoryId);
        byParent = categories
            .OrderBy(x => x.DisplayOrder).ThenBy(x => x.NormalizedName)
            .ToLookup(x => x.ParentCategoryId);
    }

    public IReadOnlyCollection<ProductCategory> All { get; }

    public ProductCategory? Find(Guid categoryId) => byId.GetValueOrDefault(categoryId);

    public IEnumerable<ProductCategory> Children(Guid? parentCategoryId) => byParent[parentCategoryId];

    /// <summary>Ancestors from the top level down to the category itself.</summary>
    public IReadOnlyList<ProductCategory> Lineage(Guid categoryId)
    {
        var lineage = new List<ProductCategory>();
        var seen = new HashSet<Guid>();
        for (var current = Find(categoryId); current is not null && seen.Add(current.ProductCategoryId); current = current.ParentCategoryId is Guid p ? Find(p) : null)
        {
            lineage.Add(current);
        }

        lineage.Reverse();
        return lineage;
    }

    public int Level(Guid categoryId) => Lineage(categoryId).Count;

    public IReadOnlyList<string> Path(Guid categoryId) => Lineage(categoryId).Select(x => x.CategoryName).ToList();

    /// <summary>The category and every category below it.</summary>
    public IReadOnlyList<Guid> SubtreeIds(Guid categoryId)
    {
        var result = new List<Guid>();
        var seen = new HashSet<Guid>();
        var stack = new Stack<Guid>([categoryId]);
        while (stack.Count > 0)
        {
            var id = stack.Pop();
            if (!seen.Add(id))
            {
                continue;
            }

            result.Add(id);
            foreach (var child in Children(id))
            {
                stack.Push(child.ProductCategoryId);
            }
        }

        return result;
    }

    /// <summary>Number of levels in the subtree rooted at the category (1 for a leaf).</summary>
    public int Height(Guid categoryId) =>
        1 + Children(categoryId).Select(c => Height(c.ProductCategoryId)).DefaultIfEmpty(0).Max();

    public ProductCategorySummary Summary(ProductCategory category)
    {
        ArgumentNullException.ThrowIfNull(category);
        return new ProductCategorySummary(category.ProductCategoryId, category.CategoryCode, category.CategoryName, Path(category.ProductCategoryId), category.IsActive);
    }
}
