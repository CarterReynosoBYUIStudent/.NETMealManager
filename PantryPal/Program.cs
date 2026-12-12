using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using PantryPal.Components;
using PantryPal.Data;
using PantryPal.Models;
using PantryPal.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var connectionString =
    builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string not found.");

builder.Services.AddDbContextFactory<AppDbContext>(options =>
    options.UseMySql(
        connectionString,
        ServerVersion.AutoDetect(connectionString)));

builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddScoped<MealPlanDraftState>();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "PantryPal.Auth";
        options.LoginPath = "/login";
        options.AccessDeniedPath = "/login";
        options.SlidingExpiration = true;
        options.ExpireTimeSpan = TimeSpan.FromDays(14);
    });
builder.Services.AddAuthorization();


// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();

app.UseForwardedHeaders();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
// Render terminates HTTPS at its proxy. Redirect only during local development;
// redirecting inside the production container can prevent Blazor Server circuits
// from connecting when the forwarded HTTPS port is not exposed to Kestrel.
if (app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseAuthentication();
app.UseAuthorization();

app.UseAntiforgery();

app.MapPost("/account/login", async (HttpContext httpContext, IDbContextFactory<AppDbContext> dbFactory, IPasswordHasher<User> passwordHasher, IAntiforgery antiforgery) =>
{
    var form = await httpContext.Request.ReadFormAsync();
    await antiforgery.ValidateRequestAsync(httpContext);
    var email = form["Email"].ToString().Trim();
    var password = form["Password"].ToString();
    var rememberMe = string.Equals(form["RememberMe"], "on", StringComparison.OrdinalIgnoreCase);
    var returnUrl = SafeReturnUrl(form["ReturnUrl"].ToString());

    await using var db = await dbFactory.CreateDbContextAsync();
    var user = await db.Users.SingleOrDefaultAsync(candidate => candidate.Email == email);
    if (user is null || passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password) == PasswordVerificationResult.Failed)
    {
        return Results.Redirect($"/login?error=Invalid+email+or+password&returnUrl={Uri.EscapeDataString(returnUrl)}");
    }

    await SignIn(httpContext, user, rememberMe);
    return Results.Redirect(returnUrl);
}).DisableAntiforgery();

app.MapPost("/account/register", async (HttpContext httpContext, IDbContextFactory<AppDbContext> dbFactory, IPasswordHasher<User> passwordHasher, IAntiforgery antiforgery) =>
{
    var form = await httpContext.Request.ReadFormAsync();
    await antiforgery.ValidateRequestAsync(httpContext);
    var firstName = form["FirstName"].ToString().Trim();
    var lastName = form["LastName"].ToString().Trim();
    var email = form["Email"].ToString().Trim();
    var password = form["Password"].ToString();
    var confirmPassword = form["ConfirmPassword"].ToString();

    if (string.IsNullOrWhiteSpace(firstName) || string.IsNullOrWhiteSpace(lastName)
        || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email)
        || password.Length < 8 || password != confirmPassword)
    {
        return Results.Redirect("/register?error=Check+your+details+and+try+again");
    }

    await using var db = await dbFactory.CreateDbContextAsync();
    if (await db.Users.AnyAsync(candidate => candidate.Email == email))
    {
        return Results.Redirect("/register?error=An+account+with+that+email+already+exists");
    }

    var user = new User { Username = $"{firstName} {lastName}", Email = email, CreatedAt = DateTime.UtcNow };
    user.PasswordHash = passwordHasher.HashPassword(user, password);
    db.Users.Add(user);
    await db.SaveChangesAsync();
    await SignIn(httpContext, user, rememberMe: true);
    return Results.Redirect("/");
}).DisableAntiforgery();

app.MapPost("/account/logout", async (HttpContext httpContext, IAntiforgery antiforgery) =>
{
    await antiforgery.ValidateRequestAsync(httpContext);
    await httpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect("/login");
}).DisableAntiforgery();

app.MapStaticAssets();
app.MapGet("/images/recipes/{imageId:int}", async (HttpContext httpContext, int imageId, IDbContextFactory<AppDbContext> dbFactory) =>
{
    await using var db = await dbFactory.CreateDbContextAsync();
    var image = await db.RecipeImages
        .AsNoTracking()
        .Where(candidate => candidate.ImagesId == imageId)
        .Select(candidate => new { candidate.ImageData, candidate.ContentType })
        .SingleOrDefaultAsync();

    if (image?.ImageData is not { Length: > 0 })
    {
        return Results.NotFound();
    }

    httpContext.Response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
    httpContext.Response.Headers.Pragma = "no-cache";
    return Results.File(image.ImageData, image.ContentType ?? "application/octet-stream");
}).RequireAuthorization();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

static string SafeReturnUrl(string? returnUrl) =>
    !string.IsNullOrWhiteSpace(returnUrl) && returnUrl.StartsWith('/') && !returnUrl.StartsWith("//") ? returnUrl : "/";

static Task SignIn(HttpContext httpContext, User user, bool rememberMe)
{
    var claims = new[]
    {
        new Claim(ClaimTypes.NameIdentifier, user.UserId.ToString()),
        new Claim(ClaimTypes.Name, user.Username),
        new Claim(ClaimTypes.Email, user.Email)
    };
    var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    return httpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal, new AuthenticationProperties { IsPersistent = rememberMe });
}
