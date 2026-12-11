using System.ComponentModel.DataAnnotations;

namespace serviceApp.Server.Features.MealPlanning;

public sealed class MealShoppingList
{
    public int Id { get; set; }
    public Guid FamilyId { get; set; }
    [MaxLength(150)] public string Name { get; set; } = "";
    [MaxLength(12000)] public string Content { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public bool Archived { get; set; }
    [ConcurrencyCheck] public string ItemsJson { get; set; } = "[]";
}
