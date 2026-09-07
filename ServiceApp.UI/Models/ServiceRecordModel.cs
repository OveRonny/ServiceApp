namespace ServiceApp.UI.Models;

public class ServiceRecordModel
{
    public int Id { get; set; }
    public int VehicleId { get; set; }
    public VehicleModel? Vehicle { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal? Cost { get; set; }
    public DateTime ServiceDate { get; set; } = DateTime.Now;
    public int ServiceTypeId { get; set; }
    public ServiceTypeModel? ServiceType { get; set; }
    public int ServiceCompanyId { get; set; }

    public int MileageHistoryId { get; set; }
    public MileageHistoryModel MileageHistory { get; set; } = new();

    public ServiceCompanyModel? ServiceCompany { get; set; }

    public int? VehicleInventoryId { get; set; }
    public int QuantityUsed { get; set; } 

    public string? ServiceTypeName { get; set; } = string.Empty;
    public string? VehicleName { get; set; }
    [System.ComponentModel.DataAnnotations.Range(0, int.MaxValue, ErrorMessage = "Kilometerstand kan ikke være negativ.")]
    public int Mileage { get; set; }
    [System.ComponentModel.DataAnnotations.Range(0, int.MaxValue, ErrorMessage = "Driftstimer kan ikke være negativt.")]
    public int? Hours { get; set; }

    public List<UsedPartModel> UsedParts { get; set; } = new();

    public List<PartsModel>? Parts { get; set; } = new();
}
