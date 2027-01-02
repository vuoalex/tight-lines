using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TightLines.Web.Data;
using TightLines.Web.Data.Entities;
using TightLines.Web.Endpoints;
using TightLines.Web.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddValidation();
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.SuppressReadingTokenFromFormBody = true;
});

// serialize enums as strings in JSON, and disallow integer values (e.g. 0 for Private)
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));

builder.Services.AddDbContext<AppDbContext>(options =>
    options
        .UseNpgsql(
            builder.Configuration.GetConnectionString("DefaultConnection"),
            npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history"))
        .UseSnakeCaseNamingConvention());

builder.Services
    .AddIdentity<AppUser, IdentityRole<int>>(options =>
    {
        // UserName is the public handle; keep these characters in sync with RegisterRequest's regex.
        options.User.RequireUniqueEmail = true;
        options.User.AllowedUserNameCharacters =
            "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-_";

        // Keep in sync with the password hint in RegisterView.vue.
        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequiredUniqueChars = 1;

        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders();

builder.Services.Configure<SecurityStampValidatorOptions>(options =>
    options.ValidationInterval = TimeSpan.FromMinutes(1));

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.ExpireTimeSpan = TimeSpan.FromDays(7);
    options.SlidingExpiration = true;

    options.Events.OnValidatePrincipal = async context =>
    {
        // Keep Identity's stamp validation. A ban must also stop writes during the one-minute window.
        await SecurityStampValidator.ValidatePrincipalAsync(context);
        if (HttpMethods.IsGet(context.Request.Method) || context.Principal?.ViewerId() is not int id) return;

        var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        if (await db.Users.AnyAsync(u => u.Id == id && u.IsBanned, context.HttpContext.RequestAborted))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
        }
    };

    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(AuthPolicies.Admin, policy => policy.RequireRole(AppRoles.Admin));

// Reverse proxy (Render/Railway terminate TLS)
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

// Register the image storage service as a singleton, which saves files to disk under the configured uploads path.
builder.Services.AddSingleton<IImageStorageService>(sp =>
{
    var uploadsPath = sp.GetRequiredService<IConfiguration>()["Storage:UploadsPath"] ?? "../../local-uploads";
    var contentRoot = sp.GetRequiredService<IHostEnvironment>().ContentRootPath;
    return new ImageStorageService(Path.GetFullPath(uploadsPath, contentRoot));
});

var app = builder.Build();

await IdentitySeeder.SeedAsync(app.Services);

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();

app.UseDefaultFiles();
app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();

// Limit the entire upload before ASP.NET Core reads the form, including chunked requests.
app.Use(async (context, next) =>
{
    if (context.Request.HasFormContentType)
    {
        if (context.Request.ContentLength > ImageProcessor.MaxRequestBytes)
        {
            context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
            return;
        }

        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
        {
            limit.MaxRequestBodySize = ImageProcessor.MaxRequestBytes;
        }
    }

    await next(context);
});

app.UseAntiforgery();

// Check connection to the database.
app.MapGet("/api/health", async (AppDbContext db, CancellationToken ct) =>
{
    bool connected;
    try
    {
        connected = await db.Database.CanConnectAsync(ct);
    }
    catch
    {
        connected = false;
    }

    return connected
        ? Results.Ok(new { status = "ok", database = "connected" })
        : Results.Json(new { status = "unavailable", database = "unreachable" },
            statusCode: StatusCodes.Status503ServiceUnavailable);
});

app.MapAuthEndpoints();
app.MapAdminEndpoints();
app.MapProfileEndpoints();
app.MapSocialEndpoints();
app.MapPostEndpoints();
app.MapFeedEndpoints();
app.MapInteractionEndpoints();
app.MapReportEndpoints();

app.Map("/api/{**catchall}", () => Results.NotFound());
app.MapFallbackToFile("index.html");

app.Run();
