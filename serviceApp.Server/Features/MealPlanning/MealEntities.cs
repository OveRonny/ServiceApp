using System.ComponentModel.DataAnnotations;
using serviceApp.Server.Entities.FoodStorage;

namespace serviceApp.Server.Features.MealPlanning;

public sealed class FoodRecipe
{
    public int Id { get; set; }
    public Guid FamilyId { get; set; }
    [MaxLength(200)] public string Name { get; set; } = "";
    [MaxLength(2000)] public string Description { get; set; } = "";
    [MaxLength(20000)] public string Instructions { get; set; } = "";
    public int Servings { get; set; }
    public int? Minutes { get; set; }
    public List<FoodRecipeIngredient> Ingredients { get; set; } = new();
}
public sealed class FoodRecipeIngredient
{
    public int Id { get; set; }
    public Guid FamilyId { get; set; }
    public int FoodRecipeId { get; set; }
    public FoodRecipe FoodRecipe { get; set; } = null!;
    public int? ProductId { get; set; }
    public FoodProduct? Product { get; set; }
    [MaxLength(300)] public string Name { get; set; } = "";
    [Precision(18, 3)] public decimal Quantity { get; set; }
    [MaxLength(40)] public string Unit { get; set; } = "stk";
}
public sealed class FoodMealPlanEntry
{
    [ConcurrencyCheck] public DateTimeOffset? CookedAt { get; set; }
    public int Id { get; set; }
    public Guid FamilyId { get; set; }
    public int FoodRecipeId { get; set; }
    public FoodRecipe FoodRecipe { get; set; } = null!;
    public DateOnly Date { get; set; }
    [MaxLength(30)] public string Meal { get; set; } = "Middag";
    public int Servings { get; set; }
}
