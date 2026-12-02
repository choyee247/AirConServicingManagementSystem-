using AirConServicingManagementSystem.Models;
using AirConServicingManagementSystem.Services;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

QuestPDF.Settings.License = LicenseType.Community;

// Add services to the container.
//builder.Services.AddControllersWithViews();

//builder.Services.AddControllers()
//.AddJsonOptions(options =>
//{
//    options.JsonSerializerOptions.ReferenceHandler =
//        System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
//});
builder.Services.AddControllersWithViews()
.AddJsonOptions(options =>
{
    options.JsonSerializerOptions.ReferenceHandler =
        System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
});

builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});
//builder.Services.AddSession();
builder.Services.AddHttpContextAccessor();

// Register DBContext
builder.Services.AddDbContext<DBContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddScoped<QrService>();

builder.Services.AddHostedService<ReminderBackgroundService>();

builder.Services.AddScoped<NotificationService>();

builder.Services.AddScoped<SmsService>();

builder.Services.AddFastReport();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseFastReport();

app.UseSession();

app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
pattern: "{controller=Login}/{action=Login}/{id?}");
//pattern: "{controller=Login}/{action=SystemAdminLogin}/{id?}");
//pattern: "{controller=Home}/{action=Index}/{id?}");

app.MapControllers();

app.Run();
