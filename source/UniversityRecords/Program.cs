using UniversityRecords.Web;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews();
builder.Services.AddHealthChecks();

var app = builder.Build();
app.UseMiddleware<SafeResponseMiddleware>();
app.MapHealthChecks("/health");
app.MapControllers();
app.Run();

public partial class Program;
