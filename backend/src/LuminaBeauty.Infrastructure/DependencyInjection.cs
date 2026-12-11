using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using LuminaBeauty.Application.Common;
using LuminaBeauty.Application.Common.Interfaces;
using LuminaBeauty.Application.Services;
using LuminaBeauty.Infrastructure.Persistence;
using LuminaBeauty.Infrastructure.Services;

namespace LuminaBeauty.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructureServices(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
                               ?? "Data Source=luminabeauty.db";

        // SQLite creates the file but not its folder. On Azure the database lives outside the app
        // folder (e.g. D:\home\data) so deployments don't overwrite it; make sure that folder exists.
        var dataSource = new SqliteConnectionStringBuilder(connectionString).DataSource;
        if (!string.IsNullOrWhiteSpace(dataSource) && dataSource != ":memory:")
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(dataSource));
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
        }

        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseSqlite(connectionString));

        services.AddScoped<IApplicationDbContext>(provider => 
            provider.GetRequiredService<ApplicationDbContext>());

        services.AddHttpContextAccessor();
        services.AddHttpClient();
        services.AddMemoryCache();

        // Infrastructure Services
        services.AddScoped<IPasswordHasher, PasswordHasher>();
        services.AddScoped<IJwtTokenService, JwtTokenService>();
        services.AddScoped<ICurrentUserService, CurrentUserService>();
        services.AddScoped<IFileStorageService, FileStorageService>();
        services.AddScoped<ILlmRecommendationClient, GeminiRecommendationClient>();
        services.AddSingleton<ITokenRevocationService, TokenRevocationService>();
        services.AddScoped<UserAccessValidator>();

        services.AddSingleton(new StoreShippingSettings
        {
            FreeShippingThreshold = decimal.TryParse(configuration["StoreSettings:FreeShippingThreshold"], out var threshold) && threshold >= 0
                ? threshold
                : 10000m,
            StandardShippingFee = decimal.TryParse(configuration["StoreSettings:StandardShippingFee"], out var fee) && fee >= 0
                ? fee
                : 400m
        });

        services.AddSingleton(new TelegramSettings
        {
            BotToken = (configuration["TelegramSettings:BotToken"] ?? string.Empty).Trim(),
            MaxAuthAge = TimeSpan.FromHours(
                double.TryParse(configuration["TelegramSettings:MaxAuthAgeHours"], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var hours) && hours > 0 ? hours : 24)
        });
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<TelegramInitDataValidator>();

        // Application Services
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<ITelegramAuthService, TelegramAuthService>();
        services.AddScoped<IProductService, ProductService>();
        services.AddScoped<IOrderService, OrderService>();
        services.AddScoped<IInventoryService, InventoryService>();
        services.AddScoped<IAnalyticsService, AnalyticsService>();
        services.AddScoped<ICategoryBrandService, CategoryBrandService>();
        services.AddScoped<ICouponService, CouponService>();
        services.AddScoped<IReviewService, ReviewService>();
        services.AddScoped<ICustomerService, CustomerService>();
        services.AddScoped<IAiRecommendationService, AiRecommendationService>();
        services.AddScoped<IProductDescriptionService, ProductDescriptionService>();
        services.AddScoped<INotificationService, NotificationService>();

        return services;
    }
}
