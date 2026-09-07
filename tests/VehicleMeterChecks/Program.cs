using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using serviceApp.Server.Data;
using serviceApp.Server.Entities;
using serviceApp.Server.Features.Autentication;
using serviceApp.Server.Features.MilegaHistory;

// Exercise the real creation handler and capture what it submits to EF, without a live database.
foreach (int? hours in new int?[] { 125, 0, null })
{
    using var db = new CapturingContext();
    var handler = new CreateMileageHistory.Handler(db, new TestUser());
    var json = hours.HasValue
        ? $$"""{"vehicleId":7,"mileage":2400,"recordedDate":"2026-09-07T12:00:00","hours":{{hours}}}"""
        : """{"vehicleId":7,"mileage":2400,"recordedDate":"2026-09-07T12:00:00"}""";
    var command = JsonSerializer.Deserialize<CreateMileageHistory.Command>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    var result = await handler.Handle(command, default);
    if (result.Failure || result.Value is null || db.Saved is not { Mileage: 2400, VehicleId: 7 }
        || db.Saved.Hours != hours || db.Saved.RecordedDate != command.RecordedDate
        || result.Value.Hours != hours || result.Value.Mileage != 2400)
        throw new Exception($"Both meter readings must survive creation (hours={hours}).");
    Console.WriteLine($"PASS creation preserves mileage and hours={hours?.ToString() ?? "omitted"}");
}

foreach (var command in new[]
{
    new CreateMileageHistory.Command(7, -1, DateTime.Now, 10),
    new CreateMileageHistory.Command(7, 100, DateTime.Now, -1),
    new CreateMileageHistory.Command(0, 100, DateTime.Now, 10)
})
{
    using var db = new CapturingContext();
    var result = await new CreateMileageHistory.Handler(db, new TestUser()).Handle(command, default);
    if (result.Success || db.Saved is not null)
        throw new Exception("Invalid readings or missing vehicle must not be saved.");
}
Console.WriteLine("PASS invalid readings and missing vehicle are rejected");

using (var db = new CapturingContext())
{
    var result = await new CreateMileageHistory.Handler(db, new TestUser(false))
        .Handle(new(7, 100, DateTime.Now, 10), default);
    if (result.Success || db.Saved is not null)
        throw new Exception("Unauthenticated readings must not be saved.");
}
Console.WriteLine("PASS unauthenticated creation is rejected");

foreach (var command in new[]
{
    new UpdateMileageHistory.Command(1, -1, 10),
    new UpdateMileageHistory.Command(1, 100, -1)
})
{
    using var db = new CapturingContext();
    var result = await new UpdateMileageHistory.Handler(db, new TestUser()).Handle(command, default);
    if (result.Success) throw new Exception("Negative meter edits must be rejected.");
}
Console.WriteLine("PASS negative readings are rejected on edit");

sealed class CapturingContext() : ApplicationDbContext(
    new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=UnusedMeterChecks;Integrated Security=true").Options,
    new HttpContextAccessor())
{
    public MileageHistory? Saved { get; private set; }
    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        Saved = ChangeTracker.Entries<MileageHistory>().Single().Entity;
        Saved.Id = 1;
        return Task.FromResult(1);
    }
}

sealed class TestUser(bool authenticated = true) : ICurrentUser
{
    public bool IsAuthenticated => authenticated;
    public string? UserId => authenticated ? "meter-check-user" : null;
    public Guid? FamilyIdClaim => authenticated ? Guid.Parse("fd7177dd-b5be-41c0-88f8-df5b710225b3") : null;
    public Task<Guid?> GetFamilyIdAsync(CancellationToken ct = default) => Task.FromResult(FamilyIdClaim);
}