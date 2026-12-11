using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;
using System.Security.Claims;
using serviceApp.Server.Data;
using Progorb.MealPlanning;

static void Equal(decimal expected, decimal actual, string scenario)
{
    if (expected != actual) throw new Exception($"{scenario}: expected {expected}, got {actual}");
    Console.WriteLine($"PASS {scenario}");
}
var stock = new[] { new StockAmount(1, "Ris", 1, "kg"), new StockAmount(2, "Melk", 1, "l") };
var recipe = new RecipeDto(1, "Risrett", "", "", 4, 20,
    [new IngredientInput { ProductId = 1, Name = "Ris", Quantity = 600, Unit = "g" }]);
Equal(300, MealStockCalculator.ForRecipe(recipe, 2).Single().Quantity, "Half portions");
var twice = MealStockCalculator.Calculate(MealStockCalculator.ForRecipe(recipe, 4).Concat(MealStockCalculator.ForRecipe(recipe, 4)), stock).Single();
Equal(1200, twice.Required, "Two meals aggregate before stock deduction");
Equal(1000, twice.Available, "Kilograms convert to grams");
Equal(200, twice.Missing, "Stock is counted once per week");
var milk = MealStockCalculator.Calculate([new(2, "Melk", 12, "dl")], stock).Single();
Equal(200, milk.Missing, "Litres and decilitres");
var mismatch = MealStockCalculator.Calculate([new(1, "Ris", 2, "pakker")], stock).Single();
if (!mismatch.UnitMismatch) throw new Exception("Unit mismatch must be explicit");
Equal(0, mismatch.Available, "Do not convert packages to kilograms");
var automatic = MealStockCalculator.Calculate([new(null, " ris ", 2, "kg"), new(1, "Ris", 500, "g")], stock).Single();
Equal(1500, automatic.Missing, "Unique name match combines with linked needs before deducting stock");
Equal(1, automatic.ProductId ?? 0, "Automatic match keeps the product ID");
var mince = MealStockCalculator.Calculate([new(null, "kjøttdeig", 1, "stk")],
    [new StockAmount(7, "Kjøttdeig 1Kg", 1, "stk")]).Single();
Equal(1, mince.Available, "Product name with trailing pack size matches ingredient");
Equal(0, mince.Missing, "Matching pack in stock removes shortage");
var ambiguous = MealStockCalculator.Calculate([new(null, "Ris", 2, "kg")],
    stock.Append(new StockAmount(3, "Ris", 1, "kg"))).Single();
Equal(2000, ambiguous.Missing, "Ambiguous names leave stock untouched");
var autoMismatch = MealStockCalculator.Calculate([new(null, "melk", 1, "stk")], stock).Single();
if (!autoMismatch.UnitMismatch || autoMismatch.Available != 0)
    throw new Exception("Automatic name matching must not convert pieces to litres");
var mixed = MealStockCalculator.Calculate([new(1, "Ris", .5m, "kg"), new(1, "Ris", 600, "g")], stock).Single();
Equal(100, mixed.Missing, "Equivalent ingredient units aggregate");
var empty = MealStockCalculator.Calculate([new(3, "Egg", 2, "stk")], stock).Single();
Equal(2, empty.Missing, "Linked product removed from stock remains missing");
var sufficient = MealStockCalculator.Calculate([new(1, "Ris", 500, "g")], stock).Single();
Equal(0, sufficient.Missing, "Surplus never creates negative shortage");
Equal(0, MealStockCalculator.Calculate([], stock).Count, "Empty plan");
Console.WriteLine("All meal planning checks passed.");

// Verify SQL contains the family's query filter for every new entity, without connecting.
var options = new DbContextOptionsBuilder<ApplicationDbContext>()
    .UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=UnusedMealCheck;Integrated Security=true").Options;
var family = Guid.NewGuid();
var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
accessor.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("fid", family.ToString())], "test"));
using var db = new ApplicationDbContext(options, accessor);
foreach (var sql in new[] { db.FoodRecipes.ToQueryString(), db.FoodRecipeIngredients.ToQueryString(), db.FoodMealPlanEntries.ToQueryString() })
{
    if (!sql.Contains("WHERE") || !sql.Contains(family.ToString())) throw new Exception("Missing family isolation");
}
using var anonymousDb = new ApplicationDbContext(options, new HttpContextAccessor());
foreach (var entity in new[] { typeof(serviceApp.Server.Features.MealPlanning.FoodRecipe), typeof(serviceApp.Server.Features.MealPlanning.FoodRecipeIngredient), typeof(serviceApp.Server.Features.MealPlanning.FoodMealPlanEntry) })
{
    if (anonymousDb.Model.FindEntityType(entity)?.GetDeclaredQueryFilters().Any() != true) throw new Exception("Missing deny-by-default query filter");
}
Console.WriteLine("PASS family filters on recipes, ingredients and meal plans");
