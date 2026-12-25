using CODGuard.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace CODGuard.Services;

public static class DependencyInjection
{
    /// <summary>Registers business services. Controllers depend only on these interfaces.</summary>
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<ILocationService, LocationService>();
        services.AddScoped<IProductService, ProductService>();
        services.AddScoped<IStaffService, StaffService>();
        services.AddScoped<DuplicateDetector>();
        services.AddScoped<StockService>();
        services.AddScoped<IVerificationService, VerificationService>();
        services.AddScoped<IDispatchService, DispatchService>();
        services.AddScoped<IDeliveryService, DeliveryService>();
        services.AddScoped<IDisputeService, DisputeService>();
        services.AddScoped<ICustomerPortalService, CustomerPortalService>();
        services.AddScoped<IReportService, ReportService>();
        services.AddSingleton<IExportService, Export.ExportService>(); // stateless renderer
        services.AddScoped<IRiskService, RiskService>();
        services.AddScoped<IOrderService, OrderService>();
        return services;
    }
}
