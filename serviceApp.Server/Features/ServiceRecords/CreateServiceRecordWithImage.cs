using serviceApp.Server.Features.Images;
using System.Text.Json;

namespace serviceApp.Server.Features.ServiceRecords;

public class CreateServiceRecordWithImage : IEndpointDefinition
{
    public void MapEndpoints(WebApplication app)
    {
        app.MapPost("/api/service-record/with-image", async (
            HttpRequest request,
            ISender sender,
            ApplicationDbContext db,
            AzureBlobImageService blobService,
            CancellationToken ct) =>
        {
            if (!request.HasFormContentType)
                return Results.BadRequest("Form content type required");

            var form = await request.ReadFormAsync(ct);

            // Parse ServiceRecord command from JSON
            if (!form.TryGetValue("command", out var commandJson))
                return Results.BadRequest("Missing service record data.");

            var command = JsonSerializer.Deserialize<CreateServiceRecord.Command>(commandJson!);
            if (command == null)
                return Results.BadRequest("Invalid service record data.");

            var files = form.Files.ToArray();
            if (files.Length > 10 || files.Sum(f => f.Length) > 25 * 1024 * 1024)
                return Results.BadRequest("Velg maksimalt 10 bilder, totalt 25 MB per lagring.");
            if (files.Any(f => f.Length <= 0 || f.Length > 10 * 1024 * 1024 ||
                !f.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)))
                return Results.BadRequest("Velg bildefiler på maksimalt 10 MB hver.");

            var strategy = db.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync<IResult>(async () =>
            {
                db.ChangeTracker.Clear();
                await using var transaction = await db.Database.BeginTransactionAsync(ct);
                var uploadedNames = new List<string>();
                try
                {
                    var result = await sender.Send(command, ct);
                    if (result.Failure) return Results.BadRequest(result.Error);

                    foreach (var file in files)
                    {
                        var fileName = Guid.NewGuid() + Path.GetExtension(file.FileName);
                        uploadedNames.Add(fileName);
                        using var stream = file.OpenReadStream();
                        var url = await blobService.UploadImageAsync(stream, fileName, file.ContentType, ct);
                        db.Add(new ImageFile
                        {
                            Url = url, EntityType = ImageEntityType.ServiceRecord,
                            EntityId = result.Value!.Id, UploadedAt = DateTime.UtcNow
                        });
                    }
                    await db.SaveChangesAsync(ct);
                    await transaction.CommitAsync(ct);
                    return Results.Ok(result.Value);
                }
                catch
                {
                    foreach (var name in uploadedNames)
                    {
                        try { await blobService.DeleteAsync(name, CancellationToken.None); }
                        catch { /* Preserve the original upload/database failure. */ }
                    }
                    throw;
                }
            });
        }).RequireAuthorization();
    }
}
