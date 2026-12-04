using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using VetPlatform.Application.Common;
using VetPlatform.Application.Features.Audit;
using VetPlatform.Application.Features.Clinical;
using VetPlatform.Application.Features.Emergency;
using VetPlatform.Application.Features.Identity;
using VetPlatform.Application.Features.Marketplace;
using VetPlatform.Application.Features.Organizations;
using VetPlatform.Application.Features.Owners;
using VetPlatform.Application.Features.Scheduling;
using VetPlatform.Domain.Interfaces.Repositories;
using VetPlatform.Infrastructure.Data;
using VetPlatform.Infrastructure.Repositories;
using VetPlatform.Infrastructure.Security;
using VetPlatform.Infrastructure.Services;

namespace VetPlatform.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var connectionString = config.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException(
                "Falta ConnectionStrings:DefaultConnection. Configúrela en appsettings.Production.json o en la variable ConnectionStrings__DefaultConnection (ver la sección 5 del README).");
        try
        {
            var connection = new SqlConnectionStringBuilder(connectionString);
            if (string.IsNullOrWhiteSpace(connection.DataSource) || string.IsNullOrWhiteSpace(connection.InitialCatalog))
                throw new ArgumentException();
        }
        catch (ArgumentException)
        {
            throw new InvalidOperationException("ConnectionStrings:DefaultConnection debe ser una conexión de SQL Server con servidor y base de datos. Para Somee, use la cadena privada configurada en User Secrets o variables de entorno.");
        }
        services.AddDbContext<AppDbContext>(o => o.UseSqlServer(connectionString));
        services.AddInfrastructureCore(config);

        var jwt = config.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
        if (string.IsNullOrWhiteSpace(jwt.Key) || jwt.Key.Length < 32)
            throw new InvalidOperationException("Jwt:Key debe tener al menos 32 caracteres.");

        // Las vistas MVC usan autenticación por cookie (sesión de navegador).
        // El login conserva el JWT en la respuesta por si se retoma una API, pero la sesión del navegador es la cookie.
        services.AddAuthentication(o =>
            {
                o.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                o.DefaultChallengeScheme = CookieAuthenticationDefaults.AuthenticationScheme;
            })
            .AddCookie(o =>
            {
                o.LoginPath = "/Account/Login";
                o.LogoutPath = "/Account/Logout";
                o.AccessDeniedPath = "/Account/AccessDenied";
                o.ExpireTimeSpan = TimeSpan.FromHours(8);
                o.SlidingExpiration = true;
                o.Cookie.HttpOnly = true;
                o.Cookie.SameSite = SameSiteMode.Lax;
                o.Events.OnValidatePrincipal = CookieSession.ValidateAsync; // logout y suspensión cortan copias de la cookie
            })
            .AddJwtBearer(o =>
            {
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromMinutes(1),
                };
            });
        services.AddAuthorization(AuthorizationPolicies.Configure);
        services.AddHostedService<NotificationDispatcherHostedService>();
        return services;
    }

    /// <summary>Registers repositories and services (without DbContext provider / auth) — reused by tests.</summary>
    public static IServiceCollection AddInfrastructureCore(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<JwtOptions>(config.GetSection("Jwt"));
        services.Configure<EmergencyAccessOptions>(config.GetSection("EmergencyAccess"));
        services.AddHttpContextAccessor();
        services.AddSingleton(TimeProvider.System);

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IClinicRepository, ClinicRepository>();
        services.AddScoped<IStoreRepository, StoreRepository>();
        services.AddScoped<IPetRepository, PetRepository>();
        services.AddScoped<IOwnerProfileRepository, OwnerProfileRepository>();
        services.AddScoped<IOwnerService, OwnerService>();
        services.AddScoped<IClinicalRecordRepository, ClinicalRecordRepository>();
        services.AddScoped<IConsultationRepository, ConsultationRepository>();
        services.AddScoped<IPrescriptionRepository, PrescriptionRepository>();
        services.AddScoped<IEmergencyAccessRepository, EmergencyAccessRepository>();
        services.AddScoped<IEmergencyAttendanceRepository, EmergencyAttendanceRepository>();
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<IInventoryMovementRepository, InventoryMovementRepository>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IAvailabilitySlotRepository, AvailabilitySlotRepository>();
        services.AddScoped<IAppointmentRepository, AppointmentRepository>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<IAuditLogRepository, AuditLogRepository>();
        services.AddScoped<IAttendingVetRelationshipRepository, AttendingVetRelationshipRepository>();

        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<JwtTokenGenerator>();
        services.AddScoped<ICurrentUserService, CurrentUserService>();
        services.AddScoped<ClinicalAccessGuard>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<INotificationSender, LoggingNotificationSender>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IClinicalService, ClinicalService>();
        services.AddScoped<IVaccinationService, VaccinationService>();
        services.AddScoped<IClinicService, ClinicService>();
        services.AddScoped<IClinicDirectoryService, ClinicDirectoryService>();
        services.AddScoped<IVetRelationshipService, VetRelationshipService>();
        services.AddScoped<IEmergencyService, EmergencyService>();
        services.AddScoped<IMarketplaceService, MarketplaceService>();
        services.AddScoped<ISchedulingService, SchedulingService>();
        services.AddScoped<IClinicAppointmentService, ClinicAppointmentService>();
        services.AddScoped<IAppointmentOperationsService, AppointmentOperationsService>();
        services.AddScoped<IReminderService, ReminderService>();
        services.AddScoped<VetPlatform.Application.Features.Reports.IReportService, ReportService>();
        return services;
    }
}
