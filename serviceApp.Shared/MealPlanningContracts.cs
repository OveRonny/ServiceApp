namespace Progorb.MealPlanning;

public sealed record MealShoppingItem(string Name, decimal Quantity, string Unit, bool Bought = false,
    string? Category = null, decimal? EstimatedUnitPrice = null, decimal? PaidPrice = null);
public sealed record MealShoppingListInput(string Name, string Content, List<MealShoppingItem>? Items = null);
public sealed record MealShoppingListDto(int Id, string Name, string Content, DateTimeOffset CreatedAt, List<MealShoppingItem> Items);
public sealed record MealShoppingPurchase(decimal Quantity, decimal? TotalPrice = null, int? StoreId = null);

public sealed class RecipeInput
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Instructions { get; set; } = "";
    public int Servings { get; set; } = 4;
    public int? Minutes { get; set; }
    public List<IngredientInput> Ingredients { get; set; } = new();
}
public sealed class IngredientInput
{
    public int? ProductId { get; set; }
    public string Name { get; set; } = "";
    public decimal Quantity { get; set; } = 1;
    public string Unit { get; set; } = "stk";
}
public sealed record RecipeDto(int Id, string Name, string Description, string Instructions,
    int Servings, int? Minutes, List<IngredientInput> Ingredients);
public sealed class MealInput
{
    public int RecipeId { get; set; }
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public string Meal { get; set; } = "Middag";
    public int Servings { get; set; } = 4;
}
public sealed record MealDto(int Id, int RecipeId, string RecipeName, DateOnly Date, string Meal, int Servings, DateTimeOffset? CookedAt = null);
public sealed record MealWithdrawal(int ProductId, decimal Quantity, string Unit);
public sealed record StockAmount(int ProductId, string Name, decimal Quantity, string Unit);
public sealed record IngredientNeed(int? ProductId, string Name, decimal Quantity, string Unit);
public sealed record IngredientAvailability(int? ProductId, string Name, decimal Required, decimal Available,
    decimal Missing, string Unit, bool Linked, bool UnitMismatch);

public static class MealStockCalculator
{
    // Only convert compatible units. Packages/stk cannot be inferred from grams or litres.
    public static (string Unit, decimal Factor) Normalize(string unit) => unit.Trim().ToLowerInvariant() switch
    {
        "kg" or "kilogram" => ("g", 1000),
        "g" or "gram" => ("g", 1),
        "l" or "liter" => ("ml", 1000),
        "dl" => ("ml", 100),
        "cl" => ("ml", 10),
        "ml" => ("ml", 1),
        "stk" or "stk." or "stykk" => ("stk", 1),
        var other => (other, 1)
    };

    public static List<IngredientAvailability> Calculate(IEnumerable<IngredientNeed> needs, IEnumerable<StockAmount> stock)
    {
        var inventory = stock.ToList();
        var productsByName = inventory.ToLookup(item => item.Name.Trim(), StringComparer.OrdinalIgnoreCase);
        var productsByBaseName = inventory.ToLookup(item => WithoutPackageSize(item.Name), StringComparer.OrdinalIgnoreCase);
        return needs.Select(need =>
            {
                if (!need.ProductId.HasValue)
                {
                    var name = need.Name.Trim();
                    var matches = productsByName.Contains(name) ? productsByName[name] : productsByBaseName[WithoutPackageSize(name)];
                    var candidates = matches.Select(item => item.ProductId).Distinct().Take(2).ToArray();
                    if (candidates.Length == 1)
                        need = need with { ProductId = candidates[0] };
                }
                return new { Need = need, Measure = Normalize(need.Unit) };
            })
            .GroupBy(n => (n.Need.ProductId, Name: n.Need.ProductId.HasValue ? "" : n.Need.Name.Trim().ToLowerInvariant(), n.Measure.Unit))
            .Select(group =>
            {
                var first = group.First().Need;
                var required = group.Sum(n => n.Need.Quantity * n.Measure.Factor);
                var matches = inventory.Where(s => s.ProductId == first.ProductId).ToList();
                var available = matches.Where(s => Normalize(s.Unit).Unit == group.Key.Unit)
                    .Sum(s => Math.Max(0, s.Quantity) * Normalize(s.Unit).Factor);
                var mismatch = matches.Any(s => s.Quantity > 0 && Normalize(s.Unit).Unit != group.Key.Unit);
                return new IngredientAvailability(first.ProductId, first.Name, required, available,
                    Math.Max(0, required - available), group.Key.Unit, first.ProductId.HasValue, mismatch);
            }).OrderBy(n => n.Name).ToList();
    }

    private static string WithoutPackageSize(string name) =>
        System.Text.RegularExpressions.Regex.Replace(name.Trim(),
            @"\s+[0-9]+(?:[.,][0-9]+)?\s*(?:kg|g|ml|dl|cl|l|stk)$", "",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    public static IEnumerable<IngredientNeed> ForRecipe(RecipeDto recipe, int servings) => recipe.Ingredients
        .Select(i => new IngredientNeed(i.ProductId, i.Name, i.Quantity * servings / recipe.Servings, i.Unit));
}
