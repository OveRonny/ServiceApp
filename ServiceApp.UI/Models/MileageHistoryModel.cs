using System.ComponentModel.DataAnnotations;

namespace ServiceApp.UI.Models;

public class MileageHistoryModel
{
    public int Id { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Velg et kjøretøy.")]
    public int VehicleId { get; set; }
    [System.ComponentModel.DataAnnotations.Range(0, int.MaxValue, ErrorMessage = "Kilometerstand kan ikke være negativ.")]
    public int Mileage { get; set; }
    [System.ComponentModel.DataAnnotations.Range(0, int.MaxValue, ErrorMessage = "Driftstimer kan ikke være negativt.")]
    public int? Hours { get; set; }
    public DateTime RecordedDate { get; set; } = DateTime.Now;
    public VehicleModel? Vehicle { get; set; }

    public MileageType Type { get; set; }
    public enum MileageType
    {
        Forsikring,
        Forbruk,
        Service,
        Kilometerstand
    }
}
