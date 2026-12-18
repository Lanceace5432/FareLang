using FareLang.Data;
using Microsoft.EntityFrameworkCore;
using FareLang.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Data.SqlClient;
using System.Threading.RateLimiting;

namespace FareLang
{
    public class Program
    {
        private static readonly string[] DatabaseCommands = ["--check-database", "--migrate", "--schema-only"];

        public static async Task<int> Main(string[] args)
        {
            if (args is ["--hash-admin-password"])
            {
                AdminCredentials.WritePasswordHash();
                return 0;
            }

            // A malformed database command must never fall through to the web server.
            if (args.Any(arg => DatabaseCommands.Contains(arg.Split('=', 2)[0], StringComparer.OrdinalIgnoreCase)))
            {
                if (args.Length != 1 || !DatabaseCommands.Contains(args[0]))
                {
                    Console.Error.WriteLine("Use exactly one database command with no extra arguments: " +
                        string.Join(", ", DatabaseCommands));
                    return 2;
                }
                return await RunDatabaseCommandAsync(args[0]);
            }

            await using var app = CreateApp(WebApplication.CreateBuilder(args));
            await app.RunAsync();
            return 0;
        }

        private static async Task<int> RunDatabaseCommandAsync(string command)
        {
            try
            {
                var builder = WebApplication.CreateBuilder();
                if (builder.Environment.IsEnvironment("Frontend"))
                    throw new InvalidOperationException("Use the https backend profile for database commands.");

                await using var app = CreateApp(builder, seedSampleFares: command == "--migrate");
                await using var scope = app.Services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                if (command == "--check-database")
                {
                    await SqlServerSetup.CheckDatabaseAsync(db);
                    return 0;
                }

                if (!db.Database.GetMigrations().Any())
                    throw new InvalidOperationException(
                        "No SQL Server migrations found for ApplicationDbContext. " +
                        "Use --check-database to verify the connection before schema setup.");
                await db.Database.MigrateAsync();
                return 0;
            }
            catch (InvalidOperationException ex)
            {
                Console.Error.WriteLine(ex.Message);
            }
            catch (SqlException ex)
            {
                Console.Error.WriteLine($"SQL Server error {ex.Number}. Check the instance, database and access permissions.");
            }
            return 1;
        }

        public static WebApplication CreateApp(WebApplicationBuilder builder) =>
            CreateApp(builder, seedSampleFares: false);

        private static WebApplication CreateApp(WebApplicationBuilder builder, bool seedSampleFares)
        {
            builder.Services.AddControllersWithViews(options =>
                options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
            builder.Services.AddScoped<AdminCredentials>();
            builder.Services.AddMemoryCache();
            builder.Services.AddSingleton<ITicketStore, AdminTicketStore>();
            builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
                .AddCookie(options =>
                {
                    options.LoginPath = "/Admin/Account/Login";
                    options.Cookie.Name = "FareLang.Admin";
                    options.Cookie.HttpOnly = true;
                    options.Cookie.SameSite = SameSiteMode.Lax;
                    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
                        ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
                    options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
                    options.SlidingExpiration = false;
                    // A relative redirect keeps sign-in on the current origin.
                    options.Events.OnRedirectToLogin = context =>
                    {
                        context.Response.Redirect(context.Request.PathBase + context.Options.LoginPath);
                        return Task.CompletedTask;
                    };
                    options.Events.OnRedirectToAccessDenied = context =>
                    {
                        context.Response.StatusCode = StatusCodes.Status403Forbidden;
                        return Task.CompletedTask;
                    };
                });
            builder.Services.AddOptions<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme)
                .Configure<ITicketStore>((options, store) => options.SessionStore = store);
            builder.Services.AddAuthorization(options =>
                options.AddPolicy("AdminOnly", policy => policy.RequireAuthenticatedUser()
                    .RequireRole(AdminCredentials.Role)));

            builder.Services.AddRateLimiter(options =>
            {
                options.AddPolicy("AdminLogin", context => RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 5,
                        Window = TimeSpan.FromMinutes(1)
                    }));
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.OnRejected = async (context, cancellationToken) =>
                {
                    await context.HttpContext.Response.WriteAsync(
                        "Too many sign-in attempts. Try again in one minute.", cancellationToken);
                };
            });

            var frontend = builder.Environment.IsEnvironment("Frontend");
            if (frontend)
            {
                // A factory avoids DI supplying an empty IEnumerable in place of the fixture.
                builder.Services.AddSingleton<IFareMatrixRepository>(_ => new InMemoryFareMatrixRepository());
            }
            else
            {
                if (builder.Configuration["FARELANG_SECRETS_DIR"] is { Length: > 0 } directory)
                    builder.Configuration.AddKeyPerFile(directory, optional: false);

                builder.Services.AddFareLangDatabase(builder.Configuration, seedSampleFares);
                builder.Services.AddScoped<FareMatrixRepository>();
                builder.Services.AddScoped<IFareMatrixRepository>(sp => sp.GetRequiredService<FareMatrixRepository>());
                builder.Services.AddScoped<IFareMatrixDraftRepository>(sp => sp.GetRequiredService<FareMatrixRepository>());
                builder.Services.AddScoped<IFareMatrixManagementService, FareMatrixService>();
            }
            builder.Services.AddRouteData(frontend);
            builder.Services.AddScoped<IFareMatrixReader>(sp => sp.GetRequiredService<IFareMatrixRepository>());
            builder.Services.AddScoped<IFareQuoteService, FareCalculationService>();
            builder.Services.AddScoped<FareGuideService>();
            builder.Services.AddScoped<IFareGuideService>(sp => sp.GetRequiredService<FareGuideService>());
            builder.Services.AddScoped<IAdminFareGuideService>(sp => sp.GetRequiredService<FareGuideService>());
            builder.Services.AddScoped<IRouteSnapshotService, RouteSnapshotService>();

            var app = builder.Build();

            // Configure the HTTP request pipeline.
            if (!app.Environment.IsDevelopment() && !frontend)
            {
                app.UseExceptionHandler("/Home/Error");
                // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
                app.UseHsts();
                // The TLS proxy may connect to Kestrel over HTTP. Mark every browser
                // cookie Secure, including antiforgery and TempData cookies.
                app.UseCookiePolicy(new CookiePolicyOptions { Secure = CookieSecurePolicy.Always });
            }

            if (!frontend)
                app.UseHttpsRedirection();
            // PMTiles readers request individual byte ranges. Serve the uncompressed
            // archive directly so the offsets refer to the original file.
            app.UseStaticFiles(new StaticFileOptions
            {
                ContentTypeProvider = new FileExtensionContentTypeProvider(
                    new Dictionary<string, string> { [".pmtiles"] = "application/vnd.pmtiles" })
            });
            if (app.Environment.IsDevelopment() || frontend)
            {
                // Serve live wwwroot files before routing to precompressed build assets.
                app.UseStaticFiles();
            }
            app.UseRouting();
            // Challenges and rejected form posts can return before MVC's response cache filter.
            app.Use(async (context, next) =>
            {
                var path = context.Request.Path;
                if (path.StartsWithSegments("/Admin") || path.StartsWithSegments("/Account"))
                    context.Response.Headers.CacheControl = "no-store, no-cache";
                await next(context);
            });
            app.UseRateLimiter();
            app.UseAuthentication();
            app.UseAuthorization();

            app.MapStaticAssets();
            // Apply the policy to attribute-routed actions as well as conventional routes.
            app.MapControllers().RequireAuthorization("AdminOnly");
            app.MapControllerRoute(
                name: "default",
                pattern: "{controller=Home}/{action=Index}/{id?}")
                .WithStaticAssets();

            return app;
        }
    }
}
