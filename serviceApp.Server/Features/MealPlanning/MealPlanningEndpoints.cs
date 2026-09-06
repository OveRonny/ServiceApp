using Progorb.MealPlanning;
using serviceApp.Server.Features.Autentication;

namespace serviceApp.Server.Features.MealPlanning;

public sealed class MealPlanningEndpoints : IEndpointDefinition
{
    public void MapEndpoints(WebApplication app)
    {
        var group = app.MapGroup("/api/meal-planning").RequireAuthorization();
        group.MapGet("/recipes", async (ApplicationDbContext db, CancellationToken ct) =>
            Results.Ok((await db.FoodRecipes.AsNoTracking().Include(r => r.Ingredients).OrderBy(r => r.Name).ToListAsync(ct)).Select(ToDto)));
        group.MapPost("/recipes", (RecipeInput input, ApplicationDbContext db, ICurrentUser user, CancellationToken ct) => SaveRecipe(null, input, db, user, ct));
        group.MapPut("/recipes/{id:int}", (int id, RecipeInput input, ApplicationDbContext db, ICurrentUser user, CancellationToken ct) => SaveRecipe(id, input, db, user, ct));
        group.MapDelete("/recipes/{id:int}", async (int id, ApplicationDbContext db, CancellationToken ct) =>
        {
            var recipe = await db.FoodRecipes.SingleOrDefaultAsync(r => r.Id == id, ct);
            if (recipe == null) return Results.NotFound();
            if (await db.FoodMealPlanEntries.AnyAsync(m => m.FoodRecipeId == id, ct))
                return Results.BadRequest("Oppskriften er i matplanen. Fjern de planlagte måltidene først.");
            db.FoodRecipes.Remove(recipe);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
        group.MapGet("/plan", async (DateOnly from, DateOnly to, ApplicationDbContext db, CancellationToken ct) =>
        {
            if (to < from || to.DayNumber - from.DayNumber > 366)
                return Results.BadRequest("Velg en periode på maksimalt ett år.");
            var meals = await db.FoodMealPlanEntries.AsNoTracking().Where(m => m.Date >= from && m.Date <= to)
                .OrderBy(m => m.Date).ThenBy(m => m.Id)
                .Select(m => new MealDto(m.Id, m.FoodRecipeId, m.FoodRecipe.Name, m.Date, m.Meal, m.Servings)).ToListAsync(ct);
            return Results.Ok(meals);
        });
        group.MapPost("/plan", (MealInput input, ApplicationDbContext db, ICurrentUser user, CancellationToken ct) => SaveMeal(null, input, db, user, ct));
        group.MapPut("/plan/{id:int}", (int id, MealInput input, ApplicationDbContext db, ICurrentUser user, CancellationToken ct) => SaveMeal(id, input, db, user, ct));
        group.MapDelete("/plan/{id:int}", async (int id, ApplicationDbContext db, CancellationToken ct) =>
        {
            var meal = await db.FoodMealPlanEntries.SingleOrDefaultAsync(m => m.Id == id, ct);
            if (meal == null) return Results.NotFound();
            db.FoodMealPlanEntries.Remove(meal);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    private static async Task<IResult> SaveRecipe(int? id, RecipeInput input, ApplicationDbContext db, ICurrentUser user, CancellationToken ct)
    {
        var family = await user.GetFamilyIdAsync(ct);
        if (family == null) return Results.Unauthorized();
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 200 || input.Description?.Length > 2000 ||
            input.Instructions?.Length > 20000 || input.Servings is < 1 or > 100 || input.Minutes is <= 0 or > 10000)
            return Results.BadRequest("Oppgi navn, 1–100 porsjoner og gyldig tilberedningstid. Maks. 200 tegn i navn, 2000 i beskrivelse og 20 000 i fremgangsmåte.");
        if (input.Ingredients == null || input.Ingredients.Count is < 1 or > 100 || input.Ingredients.Any(i =>
            i == null || string.IsNullOrWhiteSpace(i.Name) || i.Name.Length > 300 || i.Quantity is <= 0 or > 999999 ||
            decimal.Round(i.Quantity, 3) != i.Quantity || string.IsNullOrWhiteSpace(i.Unit) || i.Unit.Length > 40))
            return Results.BadRequest("Legg til 1–100 ingredienser med navn, positiv mengde (maks. tre desimaler) og enhet.");
        var productIds = input.Ingredients.Where(i => i.ProductId.HasValue).Select(i => i.ProductId!.Value).Distinct().ToArray();
        // A link must be to a product already belonging to this family's inventory or recipe.
        var allowed = await db.FoodStockItems.Where(s => productIds.Contains(s.FoodProductId)).Select(s => s.FoodProductId)
            .Union(db.FoodRecipeIngredients.Where(i => i.ProductId.HasValue && productIds.Contains(i.ProductId.Value)).Select(i => i.ProductId!.Value))
            .Distinct().ToListAsync(ct);
        if (productIds.Any(p => !allowed.Contains(p))) return Results.BadRequest("En valgt matvare finnes ikke i familiens matlager. Velg matvare på nytt.");
        var recipe = id.HasValue ? await db.FoodRecipes.Include(r => r.Ingredients).SingleOrDefaultAsync(r => r.Id == id, ct) : new FoodRecipe { FamilyId = family.Value };
        if (recipe == null) return Results.NotFound();
        recipe.Name = input.Name.Trim(); recipe.Description = input.Description?.Trim() ?? "";
        recipe.Instructions = input.Instructions?.Trim() ?? ""; recipe.Servings = input.Servings; recipe.Minutes = input.Minutes;
        db.FoodRecipeIngredients.RemoveRange(recipe.Ingredients);
        recipe.Ingredients = input.Ingredients.Select(i => new FoodRecipeIngredient
        {
            FamilyId = family.Value, Name = i.Name.Trim(), ProductId = i.ProductId,
            Quantity = i.Quantity, Unit = i.Unit.Trim()
        }).ToList();
        if (!id.HasValue) db.FoodRecipes.Add(recipe);
        await db.SaveChangesAsync(ct);
        return Results.Ok(ToDto(recipe));
    }

    private static async Task<IResult> SaveMeal(int? id, MealInput input, ApplicationDbContext db, ICurrentUser user, CancellationToken ct)
    {
        var family = await user.GetFamilyIdAsync(ct);
        if (family == null) return Results.Unauthorized();
        if (input.Servings is < 1 or > 100 || input.Date == default || input.Meal is not ("Frokost" or "Lunsj" or "Middag" or "Kveldsmat"))
            return Results.BadRequest("Velg dato, måltid og 1–100 porsjoner.");
        var recipe = await db.FoodRecipes.SingleOrDefaultAsync(r => r.Id == input.RecipeId, ct);
        if (recipe == null) return Results.BadRequest("Oppskriften finnes ikke.");
        var meal = id.HasValue ? await db.FoodMealPlanEntries.SingleOrDefaultAsync(m => m.Id == id, ct) : new FoodMealPlanEntry { FamilyId = family.Value };
        if (meal == null) return Results.NotFound();
        meal.FoodRecipeId = recipe.Id; meal.Date = input.Date; meal.Meal = input.Meal; meal.Servings = input.Servings;
        if (!id.HasValue) db.FoodMealPlanEntries.Add(meal);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new MealDto(meal.Id, recipe.Id, recipe.Name, meal.Date, meal.Meal, meal.Servings));
    }

    private static RecipeDto ToDto(FoodRecipe r) => new(r.Id, r.Name, r.Description, r.Instructions, r.Servings, r.Minutes,
        r.Ingredients.OrderBy(i => i.Id).Select(i => new IngredientInput { ProductId = i.ProductId, Name = i.Name, Quantity = i.Quantity, Unit = i.Unit }).ToList());
}
