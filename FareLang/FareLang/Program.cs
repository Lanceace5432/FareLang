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

            builder.Services.AddDbContext<FareLangDbContext>(options =>
                options.UseSqlite(
                    builder.Configuration.GetConnectionString("FareLangDb")
                )
            );

            builder.Services.AddScoped<IFareMatrixRepository,
                SqliteFareMatrixRepository>();

            builder.Services.AddScoped<FareCalculationService>();

            var app = builder.Build();


            using (var scope = app.Services.CreateScope())
            {
                var db = scope.ServiceProvider
                    .GetRequiredService<FareLangDbContext>();

                // Apply pending database migrations
                await db.Database.MigrateAsync();

                // Seed initial fare matrix data
                await FareMatrixSeeder.SeedAsync(db);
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
