using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UniversityRecords.Academic;
using UniversityRecords.Audit;
using UniversityRecords.Data;
using UniversityRecords.Identity;
using UniversityRecords.Web;

if (args is ["--initialize-db"])
{
    await DatabaseInitializer.InitializeAsync(new ConfigurationBuilder().AddEnvironmentVariables().Build());
    return;
}

var builder = WebApplication.CreateBuilder(args);
var connection = DatabaseOptions.Connection(builder.Configuration, migrator: false);
builder.Services.AddDbContext<RecordsDb>(options => DatabaseOptions.Configure(options, connection));
builder.Services.AddSingleton<Passwords>();
builder.Services.AddScoped<AuditWriter>();
builder.Services.AddScoped<LoginService>();
builder.Services.AddScoped<RoleSelection>();
builder.Services.AddScoped<AdminService>();
builder.Services.AddScoped<AcademicReader>();
builder.Services.AddScoped<AcademicWriter>();
builder.Services.AddScoped<GradeService>();
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
    options.Filters.Add(new ForbiddenAntiforgeryFilter());
});
builder.Services.AddAntiforgery(options => options.Cookie.SameSite = SameSiteMode.Strict);
builder.Services.AddAuthentication(SessionIdentity.Scheme)
    .AddCookie(SessionIdentity.Scheme, options =>
    {
        options.Cookie.Name = "urs.session";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.SlidingExpiration = false;
        options.LoginPath = "/login";
        options.Events.OnValidatePrincipal = SessionIdentity.ValidateAsync;
        options.Events.OnRedirectToLogin = async context =>
        {
            if (HttpMethods.IsGet(context.Request.Method))
            {
                context.Response.Redirect("/login");
                return;
            }

            if (context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<GradeMutationAttribute>() is not null)
                await GradeMutationAttribute.RecordDenialAsync(context.HttpContext, StatusCodes.Status401Unauthorized);
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        };
        options.Events.OnRedirectToAccessDenied = async context =>
        {
            if (context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<RecordReadAttribute>() is { } record)
                await record.RecordDenialAsync(context.HttpContext);
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
        };
    });
builder.Services.AddAuthorization(options =>
    options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 60,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
});
builder.Services.AddHealthChecks().AddCheck<DatabaseHealth>("postgresql");

var app = builder.Build();
app.UseMiddleware<SafeResponseMiddleware>();
app.UseStaticFiles();
app.UseStatusCodePages(async status =>
{
    var request = status.HttpContext;
    request.Response.ContentType = "text/plain; charset=utf-8";
    await request.Response.WriteAsync(
        $"The request returned status {request.Response.StatusCode}. Reference: {request.TraceIdentifier}.");
});
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapHealthChecks("/health").AllowAnonymous();
app.MapControllers();
app.Run();

public partial class Program;
