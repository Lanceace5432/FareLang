using FareLang.Data;
using Microsoft.EntityFrameworkCore;
using FareLang.Services;

namespace FareLang
{
    public class Program
    {
        public static async Task Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Add services to the container.
            builder.Services.AddControllersWithViews();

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

            builder.Services.AddScoped<IFareMatrixRepository,
                FareMatrixRepository>();

            builder.Services.AddScoped<FareCalculationService>();

            var app = builder.Build();


            using (var scope = app.Services.CreateScope())
            {
                var db = scope.ServiceProvider
                    .GetRequiredService<FareLangDbContext>();

                // Apply pending database migrations
                await db.Database.MigrateAsync();
            }

            // Configure the HTTP request pipeline.
            if (!app.Environment.IsDevelopment())
            {
                app.UseExceptionHandler("/Home/Error");
                // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
                app.UseHsts();
            }

            app.UseHttpsRedirection();
            app.UseRouting();

            app.UseAuthorization();

            app.MapStaticAssets();
            app.MapControllerRoute(
                name: "default",
                pattern: "{controller=Home}/{action=Index}/{id?}")
                .WithStaticAssets();

            app.Run();
        }
    }
}
