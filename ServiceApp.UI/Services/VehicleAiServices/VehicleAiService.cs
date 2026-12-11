using System.Net.Http.Json;

namespace ServiceApp.UI.Services.VehicleAiServices;

public sealed class VehicleAiService(IHttpClientFactory clients) : IVehicleAiService
{
    private sealed record AiAnalysisResponse(string? Analysis);

    public async Task<string> AnalyzeConsumptionAsync(IReadOnlyList<ConsumptionAnalysisPoint> points, CancellationToken cancellationToken = default)
    {
        var http = clients.CreateClient("ApiAuthed");
        using var response = await http.PostAsJsonAsync("api/ai/consumption-analysis", points, cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<AiAnalysisResponse>(cancellationToken: cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(body?.Analysis ?? $"AI-kallet feilet med HTTP {(int)response.StatusCode}.");
        return body?.Analysis ?? "AI-en returnerte ingen analyse.";
    }

    public async Task<string> AnalyzeDieselPriceAsync(IReadOnlyList<DieselPriceAnalysisPoint> points, CancellationToken cancellationToken = default)
    {
        var http = clients.CreateClient("ApiAuthed");
        using var response = await http.PostAsJsonAsync("api/ai/diesel-price-analysis", points, cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<AiAnalysisResponse>(cancellationToken: cancellationToken);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException(body?.Analysis ?? $"AI-kallet feilet med HTTP {(int)response.StatusCode}.");
        return body?.Analysis ?? "AI-en returnerte ingen analyse.";
    }

    public async Task<string> GetServiceSummaryAsync(int vehicleId, CancellationToken cancellationToken = default)
    {
        var http = clients.CreateClient("ApiAuthed");
        using var response = await http.GetAsync($"api/ai/vehicles/{vehicleId}/service-summary", cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<AiSummaryResponse>(cancellationToken: cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(body?.Summary ?? $"AI-kallet feilet med HTTP {(int)response.StatusCode}.");
        return body?.Summary ?? "AI-en returnerte ingen oppsummering.";
    }

    private sealed record AiSummaryResponse(string? Summary);
}
