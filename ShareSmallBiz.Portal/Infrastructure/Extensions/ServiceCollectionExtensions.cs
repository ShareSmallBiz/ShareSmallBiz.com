using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using ShareSmallBiz.Portal.Data;
using ShareSmallBiz.Portal.Infrastructure.Middleware;
using ShareSmallBiz.Portal.Infrastructure.Services;
using WebSpark.HttpClientUtility;
using WebSpark.HttpClientUtility.MemoryCache;

namespace ShareSmallBiz.Portal.Infrastructure.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddHttpClientUtilities(this IServiceCollection services, IConfiguration configuration)
    {
        // RequestIdHandler adds a unique X-Request-ID per outgoing request (not shared across requests)
        services.AddTransient<RequestIdHandler>();

        // Register the HttpClient service.
        services.AddHttpClient("HttpClientService", client =>
        {
            client.Timeout = TimeSpan.FromMilliseconds(90000);
            client.DefaultRequestHeaders.Add("Accept", "application/json");
            client.DefaultRequestHeaders.Add("User-Agent", "HttpClientService");
            client.DefaultRequestHeaders.Add("X-Request-Source", "HttpClientService");
        })
        .AddHttpMessageHandler<RequestIdHandler>();

        // Reads its retry and circuit breaker settings from HttpRequestResultPollyOptions
        services.AddHttpClientUtility(options =>
        {
            options.EnableResilience = true;
            options.EnableCaching = true;
            options.UseNewtonsoftJson = true;
        });

        return services;
    }

    public static IServiceCollection AddCachingServices(this IServiceCollection services)
    {
        services.AddDistributedMemoryCache();
        services.AddSingleton<IMemoryCacheManager, MemoryCacheManager>();
        return services;
    }
    public static IServiceCollection AddDatabaseContexts(this IServiceCollection services, IConfiguration configuration)
    {
        var adminConnectionString = configuration.GetValue<string>("ShareSmallBizUserContext")
                                    ?? "Data Source=c:\\websites\\ShareSmallBiz\\ShareSmallBizUser.db";
        services.AddDbContext<ShareSmallBizUserContext>(options =>
        {
            options.UseSqlite(adminConnectionString, dbOptions =>
            {
                dbOptions.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery);
            });
            options.ConfigureWarnings(warnings =>
                warnings.Throw(RelationalEventId.MultipleCollectionIncludeWarning));
        });
        return services;
    }

    public static IServiceCollection AddInfrastructureServices(this IServiceCollection services)
    {
        // Register application services
        services.AddScoped<UserProvider>();
        services.AddScoped<ProfileImageService>();
        services.AddScoped<ProfileResultsService>();
        
        return services;
    }
}
