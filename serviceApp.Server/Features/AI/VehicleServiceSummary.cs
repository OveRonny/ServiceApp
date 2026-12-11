using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using serviceApp.Server.Data;

namespace serviceApp.Server.Features.AI;

public sealed class VehicleServiceSummaryOptions
{
    public string? Endpoint { get; set; }
    public string? Deployment { get; set; }
    public string? ApiKey { get; set; }
    public string ApiVersion { get; set; } = "2024-10-21";
}

public sealed class VehicleServiceSummaryService(
    ApplicationDbContext db,
    IHttpClientFactory httpClientFactory,
    IHttpContextAccessor httpContextAccessor,
    IConfiguration configuration,
    ILogger<VehicleServiceSummaryService> logger)
{
    public sealed record ConsumptionAnalysisPoint(string Date, decimal LitersPerMil);
    public sealed record DieselPriceAnalysisPoint(string Date, decimal PricePerLiter);
    public sealed record FoodStorageAnalysisItem(string Name, decimal Quantity, string Unit, string? BestBeforeDate, decimal? MinimumQuantity, string? Category);

    public async Task<string> AnalyzeFoodReceiptAsync(byte[] imageBytes, string contentType, CancellationToken cancellationToken)
    {
        var options = configuration.GetSection("AzureOpenAI").Get<VehicleServiceSummaryOptions>() ?? new();
        if (string.IsNullOrWhiteSpace(options.Endpoint) || string.IsNullOrWhiteSpace(options.Deployment) || string.IsNullOrWhiteSpace(options.ApiKey))
            throw new InvalidOperationException("AzureOpenAI-konfigurasjonen mangler.");
        var imageData = Convert.ToBase64String(imageBytes);
        var body = new
        {
            messages = new object[]
            {
                new { role = "system", content = "Du leser norske dagligvarekvitteringer. Returner kun gyldig JSON uten markdown i formatet {\"storeName\":string|null,\"purchaseDate\":\"yyyy-MM-dd\"|null,\"items\":[{\"name\":string,\"quantity\":number,\"unit\":string,\"totalPrice\":number|null,\"category\":string|null}]}. Foreslå en enkel kategori som Frukt og grønt, Kjøtt og fisk, Meieri, Drikke, Snacks, Tørrvarer eller Annet. Ta kun med faktiske varer, ikke pant eller rabatter som egne varer. Ikke gjett uklare varer eller tall. Bruk quantity 1 og unit stk når antall ikke kan leses." },
                new { role = "user", content = new object[]
                {
                    new { type = "text", text = "Les denne kvitteringen og hent ut varene." },
                    new { type = "image_url", image_url = new { url = $"data:{contentType};base64,{imageData}", detail = "high" } }
                } }
            },
            temperature = 0.1,
            max_tokens = 700
        };
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"{options.Endpoint.TrimEnd('/')}/openai/deployments/{Uri.EscapeDataString(options.Deployment)}/chat/completions?api-version={Uri.EscapeDataString(options.ApiVersion)}")
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        };
        request.Headers.Add("api-key", options.ApiKey);
        using var response = await httpClientFactory.CreateClient().SendAsync(request, cancellationToken);
        var responseText = await response.Content.ReadAsStringAsync(cancellationToken);
        return ExtractAssistantContent(response, responseText);
    }

    public async Task<string> CreateFoodStorageAnalysisAsync(IReadOnlyList<FoodStorageAnalysisItem> items, CancellationToken cancellationToken)
    {
        if (items.Count == 0) return "Det finnes ikke registrerte matvarer å analysere.";
        var options = configuration.GetSection("AzureOpenAI").Get<VehicleServiceSummaryOptions>() ?? new();
        if (string.IsNullOrWhiteSpace(options.Endpoint) || string.IsNullOrWhiteSpace(options.Deployment) || string.IsNullOrWhiteSpace(options.ApiKey))
            throw new InvalidOperationException("AzureOpenAI-konfigurasjonen mangler.");
        var body = new
        {
            messages = new object[]
            {
                new { role = "system", content = "Du hjelper en norsk familie med matlageret. Svar kort og praktisk på norsk med tre deler. Først varer som bør brukes først basert på holdbarhet. Deretter opptil tre konkrete middagsforslag basert på lageret, med kort beskrivelse. Til slutt en handleliste med manglende ingredienser for forslagene. Skill tydelig mellom varer familien har og varer som må kjøpes. Ikke finn på mengder som ikke står i dataene. Si tydelig når data mangler." },
                new { role = "user", content = JsonSerializer.Serialize(items) }
            },
            temperature = 0.3,
            max_tokens = 600
        };
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"{options.Endpoint.TrimEnd('/')}/openai/deployments/{Uri.EscapeDataString(options.Deployment)}/chat/completions?api-version={Uri.EscapeDataString(options.ApiVersion)}")
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        };
        request.Headers.Add("api-key", options.ApiKey);
        using var response = await httpClientFactory.CreateClient().SendAsync(request, cancellationToken);
        var responseText = await response.Content.ReadAsStringAsync(cancellationToken);
        return ExtractAssistantContent(response, responseText);
    }

    public async Task<string> CreateMealPlanShoppingListAsync(JsonElement plan, CancellationToken cancellationToken)
    {
        var options = configuration.GetSection("AzureOpenAI").Get<VehicleServiceSummaryOptions>() ?? new();
        if (string.IsNullOrWhiteSpace(options.Endpoint) || string.IsNullOrWhiteSpace(options.Deployment) || string.IsNullOrWhiteSpace(options.ApiKey))
            throw new InvalidOperationException("AzureOpenAI-konfigurasjonen mangler.");
        var body = new
        {
            messages = new object[]
            {
                new { role = "system", content = "Du lager en norsk handleliste fra en families matplan. Samle like ingredienser, trekk fra det som allerede finnes på lageret, og grupper listen i kategorier. Svar kort med vare og mengde/enhet når det finnes. Ikke finn på mengder; marker manglende mengde som 'etter behov'." },
                new { role = "user", content = plan.GetRawText() }
            },
            temperature = 0.2,
            max_tokens = 500
        };
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"{options.Endpoint.TrimEnd('/')}/openai/deployments/{Uri.EscapeDataString(options.Deployment)}/chat/completions?api-version={Uri.EscapeDataString(options.ApiVersion)}")
        { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };
        request.Headers.Add("api-key", options.ApiKey);
        using var response = await httpClientFactory.CreateClient().SendAsync(request, cancellationToken);
        return ExtractAssistantContent(response, await response.Content.ReadAsStringAsync(cancellationToken));
    }

    public async Task<string> CreateDieselPriceAnalysisAsync(IReadOnlyList<DieselPriceAnalysisPoint> points, CancellationToken cancellationToken)
    {
        if (points.Count == 0) return "Det finnes ikke nok prisdata til å analysere grafen.";
        var options = configuration.GetSection("AzureOpenAI").Get<VehicleServiceSummaryOptions>() ?? new();
        if (string.IsNullOrWhiteSpace(options.Endpoint) || string.IsNullOrWhiteSpace(options.Deployment) || string.IsNullOrWhiteSpace(options.ApiKey))
            throw new InvalidOperationException("AzureOpenAI-konfigurasjonen mangler.");
        var body = new
        {
            messages = new object[]
            {
                new { role = "system", content = "Du analyserer en graf over dieselpris i kroner per liter. Svar kort på norsk med trend, høyeste og laveste pris og mulige forklaringer. Ikke presenter mulige forklaringer som fakta. Si fra hvis datasettet er lite." },
                new { role = "user", content = JsonSerializer.Serialize(points) }
            },
            temperature = 0.2,
            max_tokens = 350
        };
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"{options.Endpoint.TrimEnd('/')}/openai/deployments/{Uri.EscapeDataString(options.Deployment)}/chat/completions?api-version={Uri.EscapeDataString(options.ApiVersion)}")
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        };
        request.Headers.Add("api-key", options.ApiKey);
        using var response = await httpClientFactory.CreateClient().SendAsync(request, cancellationToken);
        var responseText = await response.Content.ReadAsStringAsync(cancellationToken);
        return ExtractAssistantContent(response, responseText);
    }

    public async Task<string> CreateConsumptionAnalysisAsync(IReadOnlyList<ConsumptionAnalysisPoint> points, CancellationToken cancellationToken)
    {
        if (points.Count == 0) return "Det finnes ikke nok forbruksdata til å analysere grafen.";

        var options = configuration.GetSection("AzureOpenAI").Get<VehicleServiceSummaryOptions>() ?? new();
        if (string.IsNullOrWhiteSpace(options.Endpoint) || string.IsNullOrWhiteSpace(options.Deployment) || string.IsNullOrWhiteSpace(options.ApiKey))
            throw new InvalidOperationException("AzureOpenAI-konfigurasjonen mangler.");

        var body = new
        {
            messages = new object[]
            {
                new { role = "system", content = "Du analyserer en diesel-forbruksgraf i liter per mil. Svar kort på norsk med observerte mønstre, høyeste og laveste verdi, og mulige forklaringer. Ikke presenter mulige forklaringer som fakta. Si fra hvis datasettet er lite eller ujevnt." },
                new { role = "user", content = JsonSerializer.Serialize(points) }
            },
            temperature = 0.2,
            max_tokens = 400
        };
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"{options.Endpoint.TrimEnd('/')}/openai/deployments/{Uri.EscapeDataString(options.Deployment)}/chat/completions?api-version={Uri.EscapeDataString(options.ApiVersion)}")
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        };
        request.Headers.Add("api-key", options.ApiKey);
        using var response = await httpClientFactory.CreateClient().SendAsync(request, cancellationToken);
        var responseText = await response.Content.ReadAsStringAsync(cancellationToken);
        return ExtractAssistantContent(response, responseText);
    }

    public async Task<string?> CreateAsync(int vehicleId, CancellationToken cancellationToken)
    {
        var familyIdText = httpContextAccessor.HttpContext?.User.FindFirstValue("fid");
        if (!Guid.TryParse(familyIdText, out var familyId))
            throw new UnauthorizedAccessException("Familietilknytning mangler.");

        var vehicle = await db.Vehicles.AsNoTracking()
            .Where(v => v.Id == vehicleId && v.FamilyId == familyId)
            .Select(v => new { v.Make, v.Model, v.Year })
            .FirstOrDefaultAsync(cancellationToken);
        if (vehicle is null) return null;

        var records = await db.ServiceRecords.AsNoTracking()
            .Where(s => s.VehicleId == vehicleId && s.FamilyId == familyId)
            .Include(s => s.ServiceType)
            .Include(s => s.MileageHistory)
            .OrderByDescending(s => s.ServiceDate)
            .Select(s => new
            {
                date = s.ServiceDate.ToString("yyyy-MM-dd"),
                type = s.ServiceType == null ? null : s.ServiceType.Name,
                description = s.Description,
                mileage = s.MileageHistory == null ? (int?)null : s.MileageHistory.Mileage
            })
            .ToListAsync(cancellationToken);
        if (records.Count == 0)
            return "Det finnes ingen registrerte serviceoppføringer for dette kjøretøyet ennå.";

        var options = configuration.GetSection("AzureOpenAI").Get<VehicleServiceSummaryOptions>()
            ?? new VehicleServiceSummaryOptions();
        if (string.IsNullOrWhiteSpace(options.Endpoint) || string.IsNullOrWhiteSpace(options.Deployment))
            throw new InvalidOperationException("AzureOpenAI:Endpoint og AzureOpenAI:Deployment må være konfigurert.");
        if (string.IsNullOrWhiteSpace(options.ApiKey))
            throw new InvalidOperationException("AzureOpenAI:ApiKey må være konfigurert for denne prototypen.");

        var body = new
        {
            messages = new object[]
            {
                new { role = "system", content = "Du er en nøktern bilservice-assistent. Oppsummer kun dataene du får. Ikke still diagnose og ikke påstå at noe er nødvendig uten grunnlag. Svar på norsk med kort oppsummering, mønstre og eventuelle oppfølgingspunkter. Si tydelig når data mangler." },
                new { role = "user", content = JsonSerializer.Serialize(new { vehicle, serviceRecords = records }) }
            },
            temperature = 0.2,
            max_tokens = 500
        };
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"{options.Endpoint.TrimEnd('/')}/openai/deployments/{Uri.EscapeDataString(options.Deployment)}/chat/completions?api-version={Uri.EscapeDataString(options.ApiVersion)}")
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        };
        request.Headers.Add("api-key", options.ApiKey);

        using var response = await httpClientFactory.CreateClient().SendAsync(request, cancellationToken);
        var responseText = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning("Azure OpenAI returned {StatusCode}: {Response}", response.StatusCode, responseText);
            string detail = response.StatusCode switch
            {
                System.Net.HttpStatusCode.Unauthorized => "Azure OpenAI avviste nøkkelen (401). Kontroller Azure-nøkkelen.",
                System.Net.HttpStatusCode.NotFound => "Azure OpenAI fant ikke endpoint eller deployment (404). Kontroller Endpoint og Deployment.",
                System.Net.HttpStatusCode.TooManyRequests => "Azure OpenAI-kvoten eller rategrensen er nådd (429).",
                _ => $"Azure OpenAI svarte med HTTP {(int)response.StatusCode}."
            };
            throw new InvalidOperationException(detail);
        }
        return ExtractAssistantContent(response, responseText);
    }

    private static string ExtractAssistantContent(HttpResponseMessage response, string responseText)
    {
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Azure OpenAI svarte med HTTP {(int)response.StatusCode}.");

        if (string.IsNullOrWhiteSpace(responseText))
            throw new InvalidOperationException("Azure OpenAI returnerte et tomt svar. Kontroller deployment, API-versjon og Azure-logger.");

        try
        {
            using var json = JsonDocument.Parse(responseText);
            var root = json.RootElement;
            if (root.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
            {
                var message = choices[0].GetProperty("message");
                var finishReason = choices[0].TryGetProperty("finish_reason", out var finishReasonValue)
                    ? finishReasonValue.ToString()
                    : "ukjent";
                if (message.TryGetProperty("content", out var content))
                {
                    if (content.ValueKind == JsonValueKind.String)
                        return content.GetString() ?? "AI-en returnerte ingen analyse.";

                    if (content.ValueKind == JsonValueKind.Array)
                    {
                        var text = string.Join("", content.EnumerateArray().Select(item =>
                        {
                            if (item.TryGetProperty("text", out var textValue)) return textValue.GetString();
                            if (item.TryGetProperty("output_text", out var outputTextValue)) return outputTextValue.GetString();
                            return null;
                        }).Where(value => !string.IsNullOrWhiteSpace(value)));
                        return string.IsNullOrWhiteSpace(text) ? "AI-en returnerte ingen analyse." : text;
                    }
                }

                if (message.TryGetProperty("refusal", out var refusal) && refusal.ValueKind == JsonValueKind.String)
                    return $"AI-en kunne ikke lese kvitteringen: {refusal.GetString()}";
            }
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("Azure OpenAI returnerte et ugyldig svar. Kontroller deployment og API-versjon.");
        }

        var responseShape = "ukjent";
        try
        {
            using var shapeJson = JsonDocument.Parse(responseText);
            responseShape = string.Join(",", shapeJson.RootElement.EnumerateObject().Select(property => property.Name));
            if (shapeJson.RootElement.TryGetProperty("choices", out var shapeChoices) && shapeChoices.GetArrayLength() > 0 && shapeChoices[0].TryGetProperty("message", out var shapeMessage))
                responseShape += $"; message={string.Join(",", shapeMessage.EnumerateObject().Select(property => property.Name))}";
        }
        catch (JsonException)
        {
            responseShape = "ugyldig JSON";
        }

        throw new InvalidOperationException($"Azure OpenAI returnerte ingen tekst i svaret. Felter: {responseShape}");
    }
}

public sealed class VehicleServiceSummaryEndpoint : IEndpointDefinition
{
    public void MapEndpoints(WebApplication app)
    {
        app.MapGet("api/ai/vehicles/{vehicleId}/service-summary", async (int vehicleId, VehicleServiceSummaryService service, CancellationToken cancellationToken) =>
        {
            var summary = await service.CreateAsync(vehicleId, cancellationToken);
            return summary is null ? Results.NotFound() : Results.Ok(new { summary });
        }).RequireAuthorization();

        app.MapPost("api/ai/consumption-analysis", async (
            IReadOnlyList<VehicleServiceSummaryService.ConsumptionAnalysisPoint> points,
            VehicleServiceSummaryService service,
            CancellationToken cancellationToken) =>
        {
            var analysis = await service.CreateConsumptionAnalysisAsync(points, cancellationToken);
            return Results.Ok(new { analysis });
        }).RequireAuthorization();

        app.MapPost("api/ai/diesel-price-analysis", async (
            IReadOnlyList<VehicleServiceSummaryService.DieselPriceAnalysisPoint> points,
            VehicleServiceSummaryService service,
            CancellationToken cancellationToken) => Results.Ok(new { analysis = await service.CreateDieselPriceAnalysisAsync(points, cancellationToken) }))
            .RequireAuthorization();

        app.MapPost("api/ai/food-storage-analysis", async (
            IReadOnlyList<VehicleServiceSummaryService.FoodStorageAnalysisItem> items,
            VehicleServiceSummaryService service,
            CancellationToken cancellationToken) => Results.Ok(new { analysis = await service.CreateFoodStorageAnalysisAsync(items, cancellationToken) }))
            .RequireAuthorization();

        app.MapPost("api/ai/meal-plan-shopping-list", async (
            JsonElement plan,
            VehicleServiceSummaryService service,
            CancellationToken cancellationToken) => Results.Ok(new { analysis = await service.CreateMealPlanShoppingListAsync(plan, cancellationToken) }))
            .RequireAuthorization();

        app.MapPost("api/ai/food-receipt-analysis", async (
            IFormFile receipt,
            VehicleServiceSummaryService service,
            CancellationToken cancellationToken) =>
        {
            if (receipt.Length == 0 || !receipt.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                return Results.BadRequest("Last opp et bilde av kvitteringen.");
            if (receipt.Length > 10 * 1024 * 1024)
                return Results.BadRequest("Kvitteringsbildet kan ikke være større enn 10 MB.");
            await using var stream = receipt.OpenReadStream();
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory, cancellationToken);
            var analysis = await service.AnalyzeFoodReceiptAsync(memory.ToArray(), receipt.ContentType, cancellationToken);
            return Results.Ok(new { analysis });
        }).RequireAuthorization().DisableAntiforgery();
    }
}
