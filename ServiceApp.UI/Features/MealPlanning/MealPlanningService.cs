using Progorb.MealPlanning;
using System.Net.Http.Json;

namespace ServiceApp.UI.Features.MealPlanning;

public sealed class MealPlanningService(IHttpClientFactory clients)
{
    public async Task<List<RecipeDto>> Recipes()
    {
        using var http = clients.CreateClient("ApiAuthed");
        return await http.GetFromJsonAsync<List<RecipeDto>>("api/meal-planning/recipes") ?? new();
    }
    public async Task<List<MealDto>> Plan(DateOnly from, DateOnly to)
    {
        using var http = clients.CreateClient("ApiAuthed");
        var url = FormattableString.Invariant($"api/meal-planning/plan?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}");
        return await http.GetFromJsonAsync<List<MealDto>>(url) ?? new();
    }
    public async Task<RecipeDto?> SaveRecipe(int? id, RecipeInput input) => await Send<RecipeInput, RecipeDto>("recipes", id, input);
    public async Task SaveMeal(int? id, MealInput input) => await Send<MealInput, MealDto>("plan", id, input);
    private async Task<TResponse?> Send<TRequest, TResponse>(string resource, int? id, TRequest input)
    {
        using var http = clients.CreateClient("ApiAuthed");
        using var response = id.HasValue
            ? await http.PutAsJsonAsync($"api/meal-planning/{resource}/{id}", input)
            : await http.PostAsJsonAsync($"api/meal-planning/{resource}", input);
        await Check(response);
        return await response.Content.ReadFromJsonAsync<TResponse>();
    }
    public async Task Delete(string resource, int id)
    {
        using var http = clients.CreateClient("ApiAuthed");
        using var response = await http.DeleteAsync($"api/meal-planning/{resource}/{id}");
        await Check(response);
    }
    private static async Task Check(HttpResponseMessage response)
    {
        if (response.StatusCode == System.Net.HttpStatusCode.BadRequest)
            throw new InvalidOperationException(await response.Content.ReadFromJsonAsync<string>() ?? "Kontroller feltene.");
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException("Kunne ikke lagre endringen. Kontroller innlogging og forbindelse.");
    }
}
