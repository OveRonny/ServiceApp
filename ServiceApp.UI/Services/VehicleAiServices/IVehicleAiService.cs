namespace ServiceApp.UI.Services.VehicleAiServices;

public interface IVehicleAiService
{
    Task<string> GetServiceSummaryAsync(int vehicleId, CancellationToken cancellationToken = default);
    Task<string> AnalyzeConsumptionAsync(IReadOnlyList<ConsumptionAnalysisPoint> points, CancellationToken cancellationToken = default);
    Task<string> AnalyzeDieselPriceAsync(IReadOnlyList<DieselPriceAnalysisPoint> points, CancellationToken cancellationToken = default);
}
