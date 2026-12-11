using Progorb.MealPlanning;
using System.Text.Json;
using serviceApp.Server.Entities.FoodStorage;
using serviceApp.Server.Features.Autentication;

namespace serviceApp.Server.Features.MealPlanning;

public sealed class MealPlanningEndpoints : IEndpointDefinition
{
    private static readonly TimeZoneInfo MealPlanTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Oslo");
    public void MapEndpoints(WebApplication app)
    {
        var group = app.MapGroup("/api/meal-planning").RequireAuthorization();
        group.MapGet("/shopping-lists", async (bool archived, ApplicationDbContext db, ICurrentUser user, CancellationToken ct) =>
        {
            var family = await user.GetFamilyIdAsync(ct);
            if (family is null) return Results.Forbid();
            var lists = await db.MealShoppingLists.AsNoTracking()
                .Where(list => list.FamilyId == family.Value && list.Archived == archived)
                .OrderByDescending(list => list.CreatedAt)
                .ToListAsync(ct);
            return Results.Ok(lists.Select(list => new MealShoppingListDto(list.Id, list.Name, list.Content, list.CreatedAt, ReadItems(list))));
        });
        group.MapPost("/shopping-lists", async (MealShoppingListInput input, ApplicationDbContext db, ICurrentUser user, CancellationToken ct) =>
        {
            var family = await user.GetFamilyIdAsync(ct);
            if (family is null) return Results.Forbid();
            if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 150 ||
                string.IsNullOrWhiteSpace(input.Content) || input.Content.Length > 12000)
                return Results.BadRequest();
            var items = input.Items ?? [];
            if (items.Count > 500 || items.Any(item => item is null ||
                string.IsNullOrWhiteSpace(item.Name) || item.Name.Length > 300 ||
                string.IsNullOrWhiteSpace(item.Unit) || item.Unit.Length > 40 ||
                !ValidQuantity(item.Quantity) || item.Category?.Length > 150))
                return Results.BadRequest();
            db.MealShoppingLists.Add(new MealShoppingList
            {
                FamilyId = family.Value,
                Name = input.Name.Trim(),
                Content = input.Content.Trim(),
                CreatedAt = DateTimeOffset.UtcNow,
                ItemsJson = JsonSerializer.Serialize(items.Select(item => item with { Bought = false, PaidPrice = null }))
            });
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
        group.MapPut("/shopping-lists/{id:int}/items/{index:int}", BuyItem);
        group.MapPut("/shopping-lists/{id:int}/archive", async (int id, ApplicationDbContext db, ICurrentUser user, CancellationToken ct) =>
        {
            var family = await user.GetFamilyIdAsync(ct);
            if (family is null) return Results.Forbid();
            var list = await db.MealShoppingLists.SingleOrDefaultAsync(list => list.Id == id && list.FamilyId == family.Value, ct);
            if (list is null) return Results.NotFound();
            list.Archived = true;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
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
                .Select(m => new MealDto(m.Id, m.FoodRecipeId, m.FoodRecipe.Name, m.Date, m.Meal, m.Servings, m.CookedAt)).ToListAsync(ct);
            return Results.Ok(meals);
        });
        group.MapPost("/plan", (MealInput input, ApplicationDbContext db, ICurrentUser user, CancellationToken ct) => SaveMeal(null, input, db, user, ct));
        group.MapPut("/plan/{id:int}/cooked", CookMeal);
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

    private static async Task<IResult> CookMeal(int id, List<MealWithdrawal> withdrawals, ApplicationDbContext db, ICurrentUser user, CancellationToken ct)
    {
        var family = await user.GetFamilyIdAsync(ct);
        if (family is null) return Results.Forbid();
        var meal = await db.FoodMealPlanEntries.SingleOrDefaultAsync(x => x.Id == id && x.FamilyId == family.Value, ct);
        if (meal is null) return Results.NotFound();
        if (meal.CookedAt.HasValue) return Results.NoContent();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, MealPlanTimeZone).DateTime);
        if (meal.Meal != "Middag" || meal.Date != today)
            return Results.BadRequest("Middag laget kan bare registreres på datoen i matplanen.");
        if (withdrawals.Count > 100 || withdrawals.Any(x => x is null || x.ProductId <= 0 || !ValidQuantity(x.Quantity) || string.IsNullOrWhiteSpace(x.Unit)))
            return Results.BadRequest("Kontroller varene og mengdene.");

        var ids = withdrawals.Select(x => x.ProductId).Distinct().ToArray();
        var items = await db.FoodStockItems.Include(x => x.Batches).Include(x => x.FoodProduct)
            .Where(x => x.FamilyId == family.Value && ids.Contains(x.FoodProductId))
            .ToDictionaryAsync(x => x.FoodProductId, ct);
        var now = DateTimeOffset.UtcNow;
        foreach (var group in withdrawals.GroupBy(x => x.ProductId))
        {
            if (!items.TryGetValue(group.Key, out var item))
                return Results.BadRequest("En valgt vare finnes ikke lenger på lager.");
            if (group.Any(x => !string.Equals(x.Unit, item.Unit, StringComparison.OrdinalIgnoreCase)))
                return Results.BadRequest("Enheten på lageret er endret. Åpne middagen på nytt.");
            var quantity = group.Sum(x => x.Quantity);
            if (quantity > item.Quantity)
                return Results.BadRequest($"Det er ikke nok {item.FoodProduct.Name} på lager.");

            var remaining = quantity;
            foreach (var batch in item.Batches.Where(x => x.Quantity > 0)
                .OrderBy(x => x.BestBeforeDate ?? DateOnly.MaxValue).ThenBy(x => x.PurchasedDate).ThenBy(x => x.Id))
            {
                var taken = Math.Min(batch.Quantity, remaining);
                batch.Quantity -= taken;
                remaining -= taken;
                if (remaining == 0) break;
            }
            item.Quantity -= quantity;
            item.UpdatedAt = now;
            db.FoodStockWithdrawals.Add(new FoodStockWithdrawal
            {
                FamilyId = family.Value, FoodProductId = item.FoodProductId,
                Quantity = quantity, RemainingQuantity = item.Quantity, Unit = item.Unit, RemovedAt = now
            });
        }

        meal.CookedAt = now;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException)
        {
            return Results.BadRequest("Middagen eller matlageret ble endret. Oppdater og prøv igjen.");
        }
        return Results.NoContent();
    }

    private static List<MealShoppingItem> ReadItems(MealShoppingList list) =>
        JsonSerializer.Deserialize<List<MealShoppingItem>>(list.ItemsJson) ?? [];

    private static bool ValidQuantity(decimal quantity) =>
        quantity is > 0 and <= 999999999 && decimal.Round(quantity, 3) == quantity;

    private static async Task<IResult> BuyItem(int id, int index, MealShoppingPurchase purchase,
        ApplicationDbContext db, ICurrentUser user, CancellationToken ct)
    {
        var family = await user.GetFamilyIdAsync(ct);
        if (family is null) return Results.Forbid();
        var list = await db.MealShoppingLists.SingleOrDefaultAsync(x => x.Id == id && x.FamilyId == family.Value, ct);
        if (list is null) return Results.NotFound();
        var items = ReadItems(list);
        if (index < 0 || index >= items.Count) return Results.NotFound();
        var item = items[index];
        if (item.Bought) return Results.NoContent();
        if (list.Archived || !ValidQuantity(purchase.Quantity)) return Results.BadRequest();
        if (purchase.TotalPrice is decimal price &&
            (price <= 0 || price > 999999999 || decimal.Round(price, 2) != price || purchase.StoreId is null))
            return Results.BadRequest("Oppgi en gyldig totalpris og velg butikk.");
        if (purchase.StoreId is int storeId &&
            !await db.FoodStores.AnyAsync(x => x.Id == storeId && x.FamilyId == family.Value, ct))
            return Results.BadRequest("Butikken finnes ikke for familien.");

        var name = item.Name.Trim();
        var stock = await db.FoodStockItems.Include(x => x.FoodProduct)
            .Where(x => x.FamilyId == family.Value && x.FoodProduct.Name == name)
            .OrderBy(x => x.Id).FirstOrDefaultAsync(ct);
        var quantity = purchase.Quantity;
        if (stock is null)
        {
            var product = await db.FoodProducts.Where(x => x.Name == name).OrderBy(x => x.Id).FirstOrDefaultAsync(ct)
                ?? new FoodProduct { Name = name, Source = "Handleliste" };
            stock = new FoodStockItem { FamilyId = family.Value, FoodProduct = product, Unit = item.Unit.Trim() };
            db.FoodStockItems.Add(stock);
        }
        else
        {
            var source = MealStockCalculator.Normalize(item.Unit);
            var target = MealStockCalculator.Normalize(stock.Unit);
            if (source.Unit != target.Unit)
                return Results.Conflict("Varen har en annen enhet i matlageret.");
            quantity = quantity * source.Factor / target.Factor;
            if (!ValidQuantity(quantity))
                return Results.Conflict("Mengden kan ikke registreres med lagerets enhet.");
        }

        var today = DateOnly.FromDateTime(DateTime.Today);
        stock.Quantity += quantity;
        stock.PurchasedDate = today;
        stock.UpdatedAt = DateTimeOffset.UtcNow;
        stock.Batches.Add(new FoodStockBatch { FamilyId = family.Value, Quantity = quantity, PurchasedDate = today });
        if (purchase.TotalPrice is decimal total && purchase.StoreId is int selectedStore)
        {
            db.FoodPurchases.Add(new FoodPurchase
            {
                FamilyId = family.Value,
                FoodProduct = stock.FoodProduct,
                FoodStoreId = selectedStore,
                Quantity = quantity,
                Unit = stock.Unit,
                TotalPrice = total,
                PurchasedDate = today
            });
        }
        items[index] = item with { Bought = true, Quantity = purchase.Quantity, PaidPrice = purchase.TotalPrice };
        list.ItemsJson = JsonSerializer.Serialize(items);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict("Listen eller lageret ble endret. Oppdater siden og prøv igjen."); }
        return Results.NoContent();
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
        if (meal.CookedAt.HasValue) return Results.BadRequest("Middagen er allerede registrert som laget.");
        meal.FoodRecipeId = recipe.Id; meal.Date = input.Date; meal.Meal = input.Meal; meal.Servings = input.Servings;
        if (!id.HasValue) db.FoodMealPlanEntries.Add(meal);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new MealDto(meal.Id, recipe.Id, recipe.Name, meal.Date, meal.Meal, meal.Servings));
    }

    private static RecipeDto ToDto(FoodRecipe r) => new(r.Id, r.Name, r.Description, r.Instructions, r.Servings, r.Minutes,
        r.Ingredients.OrderBy(i => i.Id).Select(i => new IngredientInput { ProductId = i.ProductId, Name = i.Name, Quantity = i.Quantity, Unit = i.Unit }).ToList());
}
