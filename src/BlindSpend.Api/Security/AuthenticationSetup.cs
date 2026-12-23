using BlindSpend.Application.Common;
using BlindSpend.Infrastructure.Identity;
using BlindSpend.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;

namespace BlindSpend.Api.Security;

// ASP.NET Core Identity with a session cookie. The web app and the API share one address,
// so the browser sends the cookie by itself and JavaScript never handles a token.
public static class AuthenticationSetup
{
    public const string CookieName = "blindspend.session";
    public const int MinPasswordLength = 12;
    public const int MaxFailedAttempts = 5;

    public static IServiceCollection AddCookieAuthentication(this IServiceCollection services)
    {
        services
            .AddIdentityCore<AppUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.User.AllowedUserNameCharacters = ""; // the user name is the email: any valid one is accepted

                // Length matters more than symbols (NIST SP 800-63B): long passphrases, no composition rules.
                options.Password.RequiredLength = MinPasswordLength;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;

                options.Lockout.MaxFailedAccessAttempts = MaxFailedAttempts;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager();

        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddApplicationCookie();

        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = CookieName;
            options.Cookie.HttpOnly = true;                           // unreadable from JavaScript (XSS)
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;  // browsers accept it on http://localhost
            options.Cookie.SameSite = SameSiteMode.Strict;            // not sent from another site (CSRF)
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = true;

            // An API answers with a status code: no redirection to an HTML login page.
            options.Events.OnRedirectToLogin = context =>
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };
            options.Events.OnRedirectToAccessDenied = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            };
        });

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpContextCurrentUser>();

        // Protected by default: an endpoint is public only if it says [AllowAnonymous].
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        return services;
    }
}
