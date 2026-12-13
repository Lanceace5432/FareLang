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

            var builder = WebApplication.CreateBuilder(args);
            var app = CreateApp(builder);

            using (var scope = app.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<FareLangDbContext>();
                await db.Database.MigrateAsync();
            }

            await app.RunAsync();
        }

        public static WebApplication CreateApp(WebApplicationBuilder builder)
        {
            builder.Services.AddControllersWithViews(options =>
                options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
            builder.Services.AddSingleton<AdminCredentials>();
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
                options.OnRejected = async (context, cancellationToken) =>
                {
                    context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                    await context.HttpContext.Response.WriteAsync(
                        "Too many sign-in attempts. Try again in one minute.", cancellationToken);
                };
            });

            var connectionString = builder.Configuration.GetConnectionString("FareLangDb");
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new InvalidOperationException(
                    "Set ConnectionStrings:FareLangDb to your Supabase PostgreSQL connection string.");

            builder.Services.AddDbContext<FareLangDbContext>(options => options
                .UseNpgsql(connectionString, postgres =>
                    postgres.MigrationsHistoryTable("__EFMigrationsHistory", "farelang"))
                .UseAsyncSeeding((context, _, _) =>
                    FareMatrixSeeder.SeedAsync((FareLangDbContext)context))
                .UseSeeding((context, _) =>
                    FareMatrixSeeder.Seed((FareLangDbContext)context)));

            builder.Services.AddScoped<IFareMatrixRepository, FareMatrixRepository>();
            builder.Services.AddScoped<IFareMatrixDraftRepository, FareMatrixRepository>();
            builder.Services.AddScoped<FareMatrixService>();
            builder.Services.AddScoped<FareCalculationService>();

            var app = builder.Build();

            // Configure the HTTP request pipeline.
            if (!app.Environment.IsDevelopment())
            {
                app.UseExceptionHandler("/Home/Error");
                // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
                app.UseHsts();
            }

            app.UseHttpsRedirection();
            if (app.Environment.IsDevelopment())
            {
                // Serve live wwwroot files before routing to precompressed build assets.
                app.UseStaticFiles();
            }
            app.UseRouting();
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
