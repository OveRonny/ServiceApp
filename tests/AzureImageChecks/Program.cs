using Microsoft.Extensions.Configuration;
using serviceApp.Server.Features.Images;

var identityConfig = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
{
    ["AzureStorage:AccountName"] = "testaccount",
    ["AzureStorage:ContainerName"] = "images"
}).Build();
_ = new AzureBlobImageService(identityConfig);
Console.WriteLine("PASS: identity client constructs without reflection failure or network calls");

var sharedKeyConfig = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
{
    ["AzureStorage:ConnectionString"] = "DefaultEndpointsProtocol=https;AccountName=testaccount;AccountKey=" + Convert.ToBase64String(new byte[32]) + ";EndpointSuffix=core.windows.net",
    ["AzureStorage:ContainerName"] = "images"
}).Build();
var service = new AzureBlobImageService(sharedKeyConfig);
var url = new Uri(await service.GetSasUrlAsync("services/photo.jpg", TimeSpan.FromMinutes(10)));
if (url.AbsolutePath != "/images/services/photo.jpg" || !url.Query.Contains("sig=") || !url.Query.Contains("sp=r"))
    throw new Exception("Invalid read-only SAS");
Console.WriteLine("PASS: shared-key SAS includes the correct nested path and read permission");
