using System.IdentityModel.Tokens.Jwt;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using LuminaBeauty.API.Middleware;
using LuminaBeauty.Application.Common.Interfaces;
using LuminaBeauty.Infrastructure;
using LuminaBeauty.Infrastructure.Persistence;
using LuminaBeauty.Infrastructure.Services;

var builder = WebApplication.CreateBuilder(args);

// Configure max request body size (10 MB) to prevent large payload DoS
builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
    options.Limits.MaxRequestBodySize = 10 * 1024 * 1024;
});

builder.Services.Configure<FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = 5 * 1024 * 1024; // 5 MB max upload
});

// 1. Add services to the container
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();

// 2. Swagger with JWT Bearer support
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Lumina Beauty API",
        Version = "v1",
        Description = "Enterprise Luxury Cosmetics E-Commerce & Inventory Management API"
    });

    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "JWT Authorization header using the Bearer scheme. Example: \"Bearer {token}\"",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "Bearer"
    });

    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

// 3. Infrastructure & Application DI
builder.Services.AddInfrastructureServices(builder.Configuration);

// 4. JWT Authentication
// The signing key must come from configuration (env var JwtSettings__Secret or user-secrets).
// Outside Development the app refuses to start without a strong key; in Development an
// ephemeral random key is used if none is configured.
var isDevelopment = builder.Environment.IsDevelopment();
var usingEphemeralJwtKey = string.IsNullOrWhiteSpace(builder.Configuration["JwtSettings:Secret"]);
var secretKey = JwtSecret.Resolve(builder.Configuration["JwtSettings:Secret"], isDevelopment);
builder.Configuration["JwtSettings:Secret"] = secretKey; // JwtTokenService signs with the same validated key
var issuer = builder.Configuration["JwtSettings:Issuer"] ?? "LuminaBeautyAPI";
var audience = builder.Configuration["JwtSettings:Audience"] ?? "LuminaBeautyClient";

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = issuer,
        ValidAudience = audience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey)),
        ClockSkew = TimeSpan.Zero
    };

    options.Events = new JwtBearerEvents
    {
        OnTokenValidated = async context =>
        {
            var jti = context.Principal?.FindFirst(JwtRegisteredClaimNames.Jti)?.Value;
            if (!string.IsNullOrEmpty(jti))
            {
                var revocation = context.HttpContext.RequestServices.GetRequiredService<ITokenRevocationService>();
                if (revocation.IsTokenRevoked(jti))
                {
                    context.Fail("Token has been revoked.");
                    return;
                }
            }

            // Reject tokens of users who were deactivated, deleted, or given another role after login.
            var userIdClaim = context.Principal?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            var roleClaim = context.Principal?.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
            var accessValidator = context.HttpContext.RequestServices.GetRequiredService<UserAccessValidator>();
            if (!int.TryParse(userIdClaim, out var userId) ||
                !await accessValidator.IsTokenStillValidAsync(userId, roleClaim))
            {
                context.Fail("User account is inactive or its role has changed. Please sign in again.");
            }
        }
    };
});

builder.Services.AddAuthorization();

// 5. Rate Limiting (Brute-force & Abuse Protection)
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    // Strict limiter for Auth endpoints (10 attempts / min per IP)
    options.AddPolicy("auth", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    // Limiter for order creation, tracking, and reviews (25 requests / min per IP)
    options.AddPolicy("strict", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 25,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    // Limiter for AI concierge recommendations (15 requests / min per IP)
    options.AddPolicy("ai", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 15,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    // Global IP-based limiter (150 requests / min per IP)
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 150,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});

// 6. CORS (Restricted to trusted origins)
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? new[] { "http://localhost:5173", "http://localhost:3000", "https://localhost:5173" };

builder.Services.AddCors(options =>
{
    options.AddPolicy("TrustedOrigins", policy =>
    {
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

var app = builder.Build();

if (usingEphemeralJwtKey)
{
    app.Logger.LogWarning(
        "JwtSettings:Secret is not configured; using a random key for this run. Logins will not survive a restart. " +
        "Run `dotnet user-secrets set \"JwtSettings:Secret\" \"<random 32+ chars>\"` in src/LuminaBeauty.API to persist one.");
}

// 7. Seed Database on startup
// Demo catalog + demo accounts (with publicly documented passwords) only in Development unless
// explicitly overridden with Seed__DemoData. Production can bootstrap its first admin from config.
var seedOptions = new DbSeedOptions
{
    SeedDemoData = builder.Configuration.GetValue<bool?>("Seed:DemoData") ?? isDevelopment,
    BootstrapAdminEmail = builder.Configuration["Seed:BootstrapAdminEmail"],
    BootstrapAdminPassword = builder.Configuration["Seed:BootstrapAdminPassword"]
};

using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    try
    {
        var context = services.GetRequiredService<ApplicationDbContext>();
        var passwordHasher = services.GetRequiredService<IPasswordHasher>();
        await DbInitializer.SeedAsync(context, passwordHasher, services.GetRequiredService<ILogger<Program>>(), seedOptions);
    }
    catch (Exception ex)
    {
        var logger = services.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "An error occurred while seeding the database.");
    }
}

// 8. Configure HTTP request pipeline & Security Headers
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["X-XSS-Protection"] = "1; mode=block";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    await next();
});

app.UseMiddleware<ExceptionHandlingMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c => c.SwaggerEndpoint("/swagger/v1/swagger.json", "Lumina Beauty API v1"));
}
else
{
    app.UseHsts();
}

app.UseCors("TrustedOrigins");
app.UseRateLimiter();

app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

// Lightweight check that the API is up (also handy to wake a sleeping free-tier instance).
app.MapGet("/api/health", () => Results.Ok(new { status = "ok", time = DateTime.UtcNow }))
   .AllowAnonymous();

app.Run();
