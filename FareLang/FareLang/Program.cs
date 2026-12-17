using FareLang.Data;
using Microsoft.EntityFrameworkCore;
using FareLang.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using System.Threading.RateLimiting;

namespace FareLang
{
    public class Program
    {
        public static async Task Main(string[] args)
        {
            if (args is ["--hash-admin-password"])
            {
                AdminCredentials.WritePasswordHash();
                return;
            }

            var migrate = args is ["--migrate"];
            var builder = WebApplication.CreateBuilder(migrate ? [] : args);
            await using var app = CreateApp(builder);

            // Only the backend setup command may apply migrations or seed rates.
            if (migrate)
            {
                if (app.Environment.IsEnvironment("Frontend"))
                    throw new InvalidOperationException("Use a backend profile for migrations.");
                await using var scope = app.Services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<FareLangDbContext>();
                if (db.Database.IsSqlServer())
                {
                    await db.Database.EnsureCreatedAsync();
                    if (!await db.Set<RouteStop>().AnyAsync())
                    {
                        db.AddRange(PilotMap.UnverifiedStops());
                        await db.SaveChangesAsync();
                    }
                }
                else
                    await db.Database.MigrateAsync();
                return;
            }

            await app.RunAsync();
        }

        public static WebApplication CreateApp(WebApplicationBuilder builder)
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
                    // Keep the browser on the public HTTPS origin behind Vercel and Render.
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
                    var message = "Too many sign-in attempts. Try again in one minute.";
                    await context.HttpContext.Response.WriteAsync(message, cancellationToken);
                };
            });

            var frontend = builder.Environment.IsEnvironment("Frontend");
            var localSql = builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("LocalSql");
            if (frontend)
            {
                // A factory avoids DI supplying an empty IEnumerable in place of the fixture.
                builder.Services.AddSingleton<IFareMatrixRepository>(_ => new InMemoryFareMatrixRepository());
            }
            else
            {
                // Render mounts runtime credentials under /etc/secrets, outside the image.
                if (builder.Configuration["FARELANG_SECRETS_DIR"] is { Length: > 0 } directory)
                    builder.Configuration.AddKeyPerFile(directory, optional: false);

                var connectionString = localSql
                    ? builder.Configuration.GetConnectionString("LocalSql")
                        ?? @"Server=(localdb)\MSSQLLocalDB;Database=FareLangRider;Integrated Security=true;TrustServerCertificate=true"
                    : builder.Configuration.GetConnectionString("FareLangDb");
                if (string.IsNullOrWhiteSpace(connectionString))
                    throw new InvalidOperationException(
                        "Set ConnectionStrings:FareLangDb on the backend or use the frontend launch profile.");

                builder.Services.AddDbContext<FareLangDbContext>(options => (localSql
                    ? options.UseSqlServer(connectionString)
                    : options.UseNpgsql(connectionString, postgres =>
                        postgres.MigrationsHistoryTable("__EFMigrationsHistory", "farelang")))
                    .UseAsyncSeeding((context, _, _) =>
                        FareMatrixSeeder.SeedAsync((FareLangDbContext)context))
                    .UseSeeding((context, _) =>
                        FareMatrixSeeder.Seed((FareLangDbContext)context)));
                builder.Services.AddScoped<IFareMatrixRepository, FareMatrixRepository>();
                builder.Services.AddScoped<IFareMatrixDraftRepository, FareMatrixRepository>();
                builder.Services.AddScoped<FareMatrixService>();
            }
            builder.Services.AddRouteData(frontend);
            builder.Services.AddScoped<FareCalculationService>();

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

            if (!frontend && !localSql)
                app.UseHttpsRedirection();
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
