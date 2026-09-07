using System.ComponentModel.DataAnnotations;

namespace ServiceApp.UI.Models;

public class ConsumptionRecordModel
{
    public int Id { get; set; }
    [Required]
    public int VehicleId { get; set; }
    [Required]
    public DateTime Date { get; set; } = DateTime.Now;
    [Required]
    public decimal DieselAdded { get; set; }

    public decimal DieselPricePerLiter { get; set; }

    public int MileageHistoryId { get; set; }
    public MileageHistoryModel? MileageHistory { get; set; }

    public decimal? DieselConsumption { get; set; }
    [Required]
    [System.ComponentModel.DataAnnotations.Range(0, int.MaxValue, ErrorMessage = "Kilometerstand kan ikke være negativ.")]
    public int Mileage { get; set; }
    [System.ComponentModel.DataAnnotations.Range(0, int.MaxValue, ErrorMessage = "Driftstimer kan ikke være negativt.")]
    public int? Hours { get; set; }

    public int? DrivenKm { get; set; }

    public decimal TotalCost { get; set; }

    public string Make { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;

}