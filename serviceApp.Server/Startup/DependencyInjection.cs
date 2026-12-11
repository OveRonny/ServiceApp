using serviceApp.Server.Features.Autentication;
using serviceApp.Server.Features.Emails;
using serviceApp.Server.Features.Images;
using serviceApp.Server.Features.AI;
using serviceApp.Server.Features.StatensVegvesen.Api;
using serviceApp.Server.Features.Tmdb;

namespace serviceApp.Server.Startup;

public static class DependencyInjection
{
    public static IServiceCollection AddDependency(this IServiceCollection services, IConfiguration configuration)
    {

        var cs =
                 configuration.GetConnectionString("DefaultConnection")
                 ?? configuration["ConnectionStrings:DefaultConnection"]
                 ?? Environment.GetEnvironmentVariable("SQLAZURECONNSTR_DefaultConnection")
                 ?? Environment.GetEnvironmentVariable("SQLCONNSTR_DefaultConnection")
                 ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

        Console.WriteLine($"Connection string length: {cs.Length}");
        Console.WriteLine(cs.Substring(0, Math.Min(cs.Length, 100)) + "...");

        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseSqlServer(cs, sql =>
            {
                // Transient fault handling for Azure SQL
                sql.EnableRetryOnFailure(
                    maxRetryCount: 5,
                    maxRetryDelay: TimeSpan.FromSeconds(10),
                    errorNumbersToAdd: null);
            }));

        services.AddMediator();

        services.AddOptions<EmailOptions>()
            .Bind(configuration.GetSection("EmailSettings"))
            .PostConfigure(o =>
            {
                var legacyHost = configuration["EmailSettings:SMTPServer"];
                if (string.IsNullOrWhiteSpace(o.Host) && !string.IsNullOrWhiteSpace(legacyHost))
                    o.Host = legacyHost;

                var legacyUser = configuration["EmailSettings:Username"];
                if (string.IsNullOrWhiteSpace(o.User) && !string.IsNullOrWhiteSpace(legacyUser))
                    o.User = legacyUser;

                if (string.IsNullOrWhiteSpace(o.FromEmail) && !string.IsNullOrWhiteSpace(o.User))
                    o.FromEmail = o.User;

                if (o.Port == 465) o.UseStartTls = false;
            });

        services.AddScoped<ISmtpEmailSender, SmtpEmailSender>();
        services.AddHostedService<serviceApp.Server.Features.FoodStorage.FrozenFoodNotificationService>();
        services.AddScoped<IRegistrationService, RegistrationService>();
        services.AddScoped<AzureBlobImageService>();
        services.AddScoped<VehicleServiceSummaryService>();

        services.AddHttpClient<ApiStaten>((sp, client) =>
        {
            var config = sp.GetRequiredService<IConfiguration>();
            client.BaseAddress = new Uri("https://akfell-datautlevering.atlas.vegvesen.no/enkeltoppslag/kjoretoydata");
            string apiKey = config["ApiKey"] ?? throw new Exception("Finner ikke apiKey");
            client.DefaultRequestHeaders.Add("SVV-Authorization", "Apikey " + apiKey);
        });

        services.AddHttpClient<TmdbClient>(client =>
        {
            client.BaseAddress = new Uri(configuration["Tmdb:BaseUrl"]!);
        });

        services.AddHttpClient<
            serviceApp.Server.Features.FoodStorage.External.IOpenFoodFactsClient,
            serviceApp.Server.Features.FoodStorage.External.OpenFoodFactsClient>(client =>
        {
            client.BaseAddress = new Uri("https://world.openfoodfacts.org/");
            client.DefaultRequestHeaders.UserAgent.ParseAdd("ProgorbFoodStorage/1.0 (https://progorb.no)");
            client.Timeout = TimeSpan.FromSeconds(10);
        });

        return services;
    }
}
