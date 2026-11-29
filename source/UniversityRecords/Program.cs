using UniversityRecords.Data;
using UniversityRecords.Web;

if (args is ["--initialize-db"])
{
    await DatabaseInitializer.InitializeAsync(new ConfigurationBuilder().AddEnvironmentVariables().Build());
    return;
}

var builder = WebApplication.CreateBuilder(args);
var connection = DatabaseOptions.Connection(builder.Configuration, migrator: false);
builder.Services.AddDbContext<RecordsDb>(options => DatabaseOptions.Configure(options, connection));
builder.Services.AddControllersWithViews();
builder.Services.AddHealthChecks().AddCheck<DatabaseHealth>("postgresql");

var app = builder.Build();
app.UseMiddleware<SafeResponseMiddleware>();
app.MapHealthChecks("/health");
app.MapControllers();
app.Run();

public partial class Program;
