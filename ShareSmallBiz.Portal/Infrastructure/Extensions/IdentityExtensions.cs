using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.IdentityModel.Tokens;
using ShareSmallBiz.Portal.Data;
using ShareSmallBiz.Portal.Data.Entities;
using ShareSmallBiz.Portal.Infrastructure.Utilities;

namespace ShareSmallBiz.Portal.Infrastructure.Extensions
{
    public static class IdentityExtensions
    {
        /// <summary>The sample secret that used to ship in appsettings.json; anyone could forge tokens with it.</summary>
        internal const string PlaceholderJwtSecret = "YourSuperSecretKeyThatShouldBeAtLeast32CharactersLong!";

        /// <summary>
        /// Fails startup unless a real JWT signing secret is configured (user secrets locally,
        /// environment variable <c>JwtSettings__Secret</c> on the server).
        /// </summary>
        internal static string ValidateJwtSecret(string? secret)
        {
            if (string.IsNullOrWhiteSpace(secret))
                throw new InvalidOperationException("JwtSettings:Secret is not configured. Set it via user secrets or the JwtSettings__Secret environment variable.");
            if (secret == PlaceholderJwtSecret)
                throw new InvalidOperationException("JwtSettings:Secret is still the published placeholder value. Configure a unique secret.");
            if (Encoding.UTF8.GetByteCount(secret) < 32)
                throw new InvalidOperationException("JwtSettings:Secret must be at least 32 bytes for HMAC-SHA256.");
            return secret;
        }

        public static IServiceCollection AddIdentityServices(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddTransient<IEmailSender, SmtpEmailSender>();
            services.AddIdentity<ShareSmallBizUser, IdentityRole>(options =>
            {
                options.SignIn.RequireConfirmedAccount = true;
                options.SignIn.RequireConfirmedEmail = true;
                options.User.RequireUniqueEmail = true;
                options.User.AllowedUserNameCharacters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._@+";
            })
                .AddEntityFrameworkStores<ShareSmallBizUserContext>()
                .AddDefaultTokenProviders()
                .AddSignInManager<SignInManager<ShareSmallBizUser>>()
                .AddUserConfirmation<ShareSmallBizUser>()
                .AddDefaultUI();

            var keyPath = configuration["DataProtection:KeyPath"] ?? @"C:\websites\ShareSmallBiz\keys";
            services.AddDataProtection()
                    .SetApplicationName("ShareSmallBiz")
                    .PersistKeysToFileSystem(new DirectoryInfo(keyPath));

            var jwtSecret = ValidateJwtSecret(configuration["JwtSettings:Secret"]);
            var issuer = configuration["JwtSettings:Issuer"];
            var audience = configuration["JwtSettings:Audience"];
            var key = Encoding.UTF8.GetBytes(jwtSecret);

            services.AddAuthentication(options => { })
                    .AddJwtBearer(options =>
                    {
                        options.TokenValidationParameters = new TokenValidationParameters
                        {
                            ValidateIssuer = true,
                            ValidateAudience = true,
                            ValidateLifetime = true,
                            ValidateIssuerSigningKey = true,
                            ValidIssuer = issuer,
                            ValidAudience = audience,
                            IssuerSigningKey = new SymmetricSecurityKey(key),
                            ClockSkew = TimeSpan.Zero
                        };
                        options.Events = new JwtBearerEvents
                        {
                            OnAuthenticationFailed = context =>
                            {
                                var logger = context.HttpContext.RequestServices.GetRequiredService<ILogger<Program>>();
                                logger.LogError(context.Exception, "JWT Authentication failed.");
                                return Task.CompletedTask;
                            }
                        };
                    });

            services.AddAuthorization();
            return services;
        }
    }
}
