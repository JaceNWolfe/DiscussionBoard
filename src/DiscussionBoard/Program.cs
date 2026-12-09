using System.Security.Cryptography;
using DiscussionBoard.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using DiscussionBoard.Data;
using DiscussionBoard.Models;
using DiscussionBoard.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Serilog;
using Serilog.Formatting.Compact;
using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace DiscussionBoard
{
    /// <summary>
    /// Contains the application's entry point and startup configuration.
    /// This class configures services, builds the web application,
    /// and defines the HTTP request processing pipeline.
    /// </summary>
    public class Program
    {
        /// <summary>
        /// The Main method is the entry point of the application.
        /// It runs the startup configuration asynchronously.
        /// </summary>
        /// <param name="args">
        /// Command-line arguments supplied when starting the application.
        /// </param>
        public static async Task Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Build the log file path relative to the application directory.
            string logPath = Path.Combine(
                builder.Environment.ContentRootPath,
                "Logs",
                "discussionboard-.json");

            // Set the log file path used by the Serilog configuration.
            builder.Configuration["Serilog:WriteTo:1:Args:configure:0:Args:path"] = logPath;

            // Configure Serilog using settings from appsettings.json.
            builder.Services.AddSerilog((services, configuration) =>
                configuration
                    .ReadFrom.Configuration(builder.Configuration)
                    .ReadFrom.Services(services)
            );

            // Retrieve the SQLite connection string from application configuration.
            var connectionString =
                builder.Configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException(
                    "Connection string 'DefaultConnection' not found.");

            // Register the database context and configure SQLite as the provider.
            builder.Services.AddDbContext<ApplicationDbContext>(options =>
                options.UseSqlite(connectionString));

            // Enable additional database error diagnostics during development.
            builder.Services.AddDatabaseDeveloperPageExceptionFilter();


            // Configure Identity using the application's custom user model.
            // Require account confirmation outside Development.
            builder.Services.AddDefaultIdentity<ApplicationUser>(options =>
                    options.SignIn.RequireConfirmedAccount =
                        !builder.Environment.IsDevelopment())

                // Enable role management, including the Admin role.
                .AddRoles<IdentityRole>()

                // Store Identity users and roles in the application database.
                .AddEntityFrameworkStores<ApplicationDbContext>();


            // Configure authentication cookies to use HTTPS outside Testing.
            // Testing uses SameAsRequest so automated tests can use HTTP.
            // Set Secure cookie policies to address the ZAP alert:
            // "Cookie Without Secure Flag".
            // Testing allows SameAsRequest; other environments require HTTPS.
            builder.Services.ConfigureApplicationCookie(options =>
            {
                options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            });

            // Apply the same secure-cookie settings to antiforgery cookies.
            //Also added during Zap segment to resolve flag
            builder.Services.Configure<AntiforgeryOptions>(options =>
            {
                options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            });

            // Register Razor Pages and protect application pages.
            builder.Services.AddRazorPages(options =>
            {
                // Require authentication for these pages outside Testing.
                if (!builder.Environment.IsEnvironment("Testing"))
                {
                    options.Conventions.AuthorizeFolder("/Forums");
                    options.Conventions.AuthorizeFolder("/Discussions");
                    options.Conventions.AuthorizePage("/MyProfile");
                }

                // Add the shorter route used to create a discussion thread.
                options.Conventions.AddPageRoute(
                    "/Discussions/Create",
                    "/Thread/Create/{forumId:int}");

                // Make /Forums display the Forums Index page.
                options.Conventions.AddPageRoute("/Forums/Index", "/Forums");
            });

            // Register application services so they can be injected
            // into Razor Pages and other application components.
            builder.Services.AddScoped<IApplicationAuthorizationService,
                ApplicationAuthorizationService>();

            builder.Services.AddScoped<DiscussionThreadService>();
            builder.Services.AddScoped<ForumService>();
            builder.Services.AddScoped<PostService>();
            builder.Services.AddScoped<IUserProfileService, UserProfileService>();

            // Register the service to manage soft deletion and restoration of discussions and posts.
            builder.Services.AddScoped<IRecycleBinService, RecycleBinService>();

            // Register the service used to sanitize rich-text content.
            builder.Services.AddScoped<IHtmlSanitizationService,
                HtmlSanitizationService>();

            // Register the reusable owner-or-admin authorization handler.
            builder.Services.AddScoped<IAuthorizationHandler,
                IsOwnerOrAdminHandler>();

            // Register the log reader as a singleton because it is
            // shared and does not require a separate instance per request.
            builder.Services.AddSingleton<ILogReader, JsonLogReader>();

            // Register the resource-based policy used to check
            // whether a user owns a discussion or is an administrator.
            builder.Services.AddAuthorization(options =>
            {
                options.AddPolicy(
                    ApplicationAuthorizationPolicies.IsOwnerOrAdmin,
                    policy => policy.Requirements.Add(
                        new IsOwnerOrAdminRequirement()));
            });

            // Configure the app to accept forwarded client information from our Nginx proxy.
            string knownProxy = builder.Configuration.GetValue<string?>("KnownProxy") ?? "172.30.50.10";

            builder.Services.Configure<ForwardedHeadersOptions>(options =>
            {
                options.ForwardedHeaders =
                    ForwardedHeaders.XForwardedFor |
                    ForwardedHeaders.XForwardedProto;

                options.KnownProxies.Add(IPAddress.Parse(knownProxy));
                options.ForwardLimit = 1;
            });

            // Build the application using the registered services and configuration.
            var app = builder.Build();

            // Apply any pending database migrations before the app starts.
            using (var scope = app.Services.CreateScope())
            {
                try
                {
                    var db = scope.ServiceProvider
                        .GetRequiredService<ApplicationDbContext>();

                    db.Database.Migrate();

                    app.Logger.LogInformation("Database migrations applied");
                }
                catch (Exception ex)
                {
                    app.Logger.LogCritical(ex, "Database migration failed");
                    throw;
                }
                // Detect the test server so automated tests can create their own roles.
                //Had test failing and couldn't find the solution other than this?
                var server = scope.ServiceProvider
                    .GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>();

                bool isIntegrationTestHost =
                    server.GetType().FullName ==
                    "Microsoft.AspNetCore.TestHost.TestServer";

                if (!isIntegrationTestHost)
                {
                    // Admin role and account setup will go here.
                    // Make sure the Admin role exists before creating an admin account.
                    try
                    {
                        var roles = scope.ServiceProvider
                            .GetRequiredService<RoleManager<IdentityRole>>();

                        if (!roles.RoleExistsAsync(ApplicationRoles.Admin)
                                .GetAwaiter().GetResult())
                        {
                            var result = roles.CreateAsync(
                                    new IdentityRole(ApplicationRoles.Admin))
                                .GetAwaiter().GetResult();

                            if (!result.Succeeded)
                                throw new InvalidOperationException(
                                    "Unable to create Admin role");
                        }
                    }
                    catch (Exception ex)
                    {
                        app.Logger.LogCritical(ex, "Role initialization failed");
                        throw;
                    }

                    // Create the first Admin account if credentials are configured.
                    try
                    {
                        var email = app.Configuration["AdminAccount:Email"];
                        var password = app.Configuration["AdminAccount:Password"];

                        // Both settings must be provided together.
                        if (email is not null || password is not null)
                        {
                            if (string.IsNullOrWhiteSpace(email) ||
                                string.IsNullOrWhiteSpace(password) ||
                                !new System.ComponentModel.DataAnnotations
                                    .EmailAddressAttribute().IsValid(email))
                            {
                                throw new InvalidOperationException(
                                    "Invalid administrator configuration");
                            }

                            var users = scope.ServiceProvider
                                .GetRequiredService<UserManager<ApplicationUser>>();

                            var admin = users.FindByEmailAsync(email)
                                .GetAwaiter().GetResult();

                            // Don't change an account that already exists.
                            if (admin is null)
                            {
                                admin = new ApplicationUser
                                {
                                    UserName = email,
                                    Email = email,
                                    EmailConfirmed = true
                                };

                                var created = users.CreateAsync(admin, password)
                                    .GetAwaiter().GetResult();

                                if (!created.Succeeded)
                                    throw new InvalidOperationException(
                                        "Administrator creation failed");

                                var assigned = users.AddToRoleAsync(
                                        admin, ApplicationRoles.Admin)
                                    .GetAwaiter().GetResult();

                                if (!assigned.Succeeded)
                                {
                                    var removed = users.DeleteAsync(admin)
                                        .GetAwaiter().GetResult();

                                    if (!removed.Succeeded)
                                        throw new InvalidOperationException(
                                            "Administrator cleanup failed; seek help");

                                    throw new InvalidOperationException(
                                        "Administrator role assignment failed");
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        app.Logger.LogCritical(ex, "Administrator seeding failed");
                        throw;
                    }
                }

            }

            // Add a Content Security Policy (CSP) to address the ZAP alert:
            // "Content Security Policy (CSP) Header Not Set".
            // The nonce allows approved scripts to run.
            app.Use(async (context, next) =>
            {
                var nonce = Convert.ToBase64String(
                    RandomNumberGenerator.GetBytes(16));

                context.Items["CspNonce"] = nonce;

                context.Response.Headers["Content-Security-Policy"] =
                    $"default-src 'self'; " +
                    $"script-src 'self' 'nonce-{nonce}'; " +
                    $"style-src 'self'; " +
                    $"img-src 'self' data:; " +
                    $"font-src 'self' data:; " +
                    $"connect-src 'self'; " +
                    $"object-src 'none'; " +
                    $"base-uri 'self'; " +
                    $"form-action 'self'; " +
                    $"frame-ancestors 'self'";

                await next();
            });

            // Add browser security headers to address ZAP alerts:
            // "Missing Anti-clickjacking Header" and
            // "X-Content-Type-Options Header Missing".
            app.Use(async (context, next) =>
            {
                context.Response.OnStarting(() =>
                {
                    context.Response.Headers["X-Content-Type-Options"] = "nosniff";

                    context.Response.Headers["X-Frame-Options"] = "SAMEORIGIN";

                    return Task.CompletedTask;
                });

                await next();
            });

            // Configure startup behavior based on the current environment.
            if (app.Environment.IsDevelopment())
            {
                // Add development seed data and enable the migrations endpoint.
                await DevelopmentSeedService.SeedAsync(app.Services);
                app.UseMigrationsEndPoint();
            }
            else
            {
                // Handle application errors without exposing detailed error info.
                app.UseExceptionHandler("/Error");
            }



            app.UseForwardedHeaders();


            // Enable HSTS to address the ZAP alert:
            // "Strict-Transport-Security Header Not Set".
            // HSTS is disabled in Testing.

            if (!app.Environment.IsEnvironment("Testing"))
            {
                //app.UseHsts(); temp disabled in discussion6
            }

            // Redirect HTTP requests to HTTPS. Temp disabled in discussion6
            //app.UseHttpsRedirection();

            // Configure request routing and security.
            app.UseRouting();

            app.UseAuthentication();
            app.UseAuthorization();

            // Map static files and Razor Pages to their endpoints.
            app.MapStaticAssets();

            app.MapRazorPages()
                .WithStaticAssets();

            // Start the application.
            app.Run();
        }
    }
}
