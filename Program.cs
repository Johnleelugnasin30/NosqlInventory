using System.IO;
using System.Text;
using Google.Apis.Auth;
using Google.Apis.Auth.OAuth2;
using Google.Cloud.Firestore;
using Google.Cloud.Firestore.V1;
using Microsoft.AspNetCore.Authentication.Cookies;
using NoSQlICTinventory.Models;
using NoSQlICTinventory.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<EmailSettings>(
    builder.Configuration.GetSection("EmailSettings"));

string? credentialJson = builder.Configuration["Firebase:CredentialJson"];
string? credentialPath = builder.Configuration["Firebase:CredentialPath"];
string? projectId = builder.Configuration["Firebase:ProjectId"];
bool useMock = false;
FirestoreDb? firestore = null;

if (string.IsNullOrWhiteSpace(projectId))
{
    useMock = true;
}
else
{
    try
    {
        var clientBuilder = new FirestoreClientBuilder();
        if (!string.IsNullOrWhiteSpace(credentialJson))
        {
            using var jsonStream = new MemoryStream(Encoding.UTF8.GetBytes(credentialJson));
            var serviceAccount = ServiceAccountCredential.FromServiceAccountData(jsonStream);
            clientBuilder.GoogleCredential = GoogleCredential.FromServiceAccountCredential(serviceAccount);
        }
        else
        {
            if (string.IsNullOrWhiteSpace(credentialPath))
            {
                credentialPath = Path.Combine(builder.Environment.ContentRootPath, "firebase-service-account.json");
            }

            if (!File.Exists(credentialPath))
            {
                throw new FileNotFoundException(
                    $"Firebase credential file not found at '{credentialPath}'. " +
                    "Either place your service-account JSON there, set Firebase:CredentialPath, or provide Firebase:CredentialJson.");
            }

            using var fileStream = new FileStream(credentialPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var serviceAccount = ServiceAccountCredential.FromServiceAccountData(fileStream);
            clientBuilder.GoogleCredential = GoogleCredential.FromServiceAccountCredential(serviceAccount);
        }

        FirestoreClient client = clientBuilder.Build();
        firestore = FirestoreDb.Create(projectId, client);
        builder.Services.AddSingleton(firestore);
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[Firebase disabled] {ex.Message}");
        useMock = true;
    }
}

builder.Services.AddSingleton(new ServiceModeOptions { UseMockData = useMock });
builder.Services.AddSingleton<QrCodeService>();
builder.Services.AddSingleton<ImageUploadService>();
builder.Services.AddSingleton<UserService>();
builder.Services.AddSingleton<ProductService>(sp =>
{
    var db = sp.GetService<FirestoreDb>();
    var options = sp.GetRequiredService<ServiceModeOptions>();
    var qrService = sp.GetRequiredService<QrCodeService>();
    return new ProductService(db, options, qrService);
});
builder.Services.AddSingleton<OtpService>();
builder.Services.AddSingleton<LoginHistoryService>();
builder.Services.AddSingleton<EmailService>();
builder.Services.AddSingleton<AuditService>();
builder.Services.AddSingleton<BorrowingService>(sp =>
{
    var db = sp.GetService<FirestoreDb>();
    var options = sp.GetRequiredService<ServiceModeOptions>();
    return new BorrowingService(db, options);
});
builder.Services.AddSingleton<CategoryImageService>(sp =>
{
    var db = sp.GetService<FirestoreDb>();
    var options = sp.GetRequiredService<ServiceModeOptions>();
    return new CategoryImageService(db, options);
});
builder.Services.AddSingleton<NotificationService>(sp =>
{
    var db = sp.GetService<FirestoreDb>();
    var options = sp.GetRequiredService<ServiceModeOptions>();
    return new NotificationService(db, options);
});

builder.Services.AddSingleton<AdminInitializationService>(sp =>
{
    var userService = sp.GetRequiredService<UserService>();
    var db = sp.GetService<FirestoreDb>();
    var options = sp.GetRequiredService<ServiceModeOptions>();
    return new AdminInitializationService(userService, db, options);
});

builder.Services.AddRazorPages();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/Denied";
        options.ExpireTimeSpan = TimeSpan.FromHours(24); // 24 hour session
        options.SlidingExpiration = true;
        options.Events.OnSigningOut = async context =>
        {
            // Record logout when session expires or user signs out
            var loginHistoryService = context.HttpContext.RequestServices.GetRequiredService<LoginHistoryService>();
            var userService = context.HttpContext.RequestServices.GetRequiredService<UserService>();
            var userEmail = context.HttpContext.User?.Identity?.Name ?? "";
            if (!string.IsNullOrEmpty(userEmail))
            {
                var user = await userService.GetByEmailAsync(userEmail);
                if (user != null)
                {
                    await loginHistoryService.RecordLogoutAsync(user.Id);
                }
            }
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdminOnly", policy => policy.RequireClaim("role", "admin"));
    options.AddPolicy("EditorOnly", policy => policy.RequireClaim("role", "editor"));
    options.AddPolicy("UserAdminOnly", policy => policy.RequireClaim("role", "useradmin"));
    options.AddPolicy("AdminOrEditor", policy => policy.RequireAssertion(context =>
        context.User.HasClaim("role", "admin") || context.User.HasClaim("role", "editor")));
    options.AddPolicy("ApprovedUser", policy => policy.RequireClaim("status", "approved"));
    options.AddPolicy("ApprovedUserOrAdminOrEditor", policy => policy.RequireAssertion(context =>
        context.User.HasClaim("status", "approved") || 
        context.User.HasClaim("role", "admin") || 
        context.User.HasClaim("role", "editor") ||
        context.User.HasClaim("role", "useradmin")));
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapRazorPages();

// Initialize admin account on startup
using (var scope = app.Services.CreateScope())
{
    var adminInit = scope.ServiceProvider.GetRequiredService<AdminInitializationService>();
    await adminInit.InitializeAdminAsync();
}

app.Run();
