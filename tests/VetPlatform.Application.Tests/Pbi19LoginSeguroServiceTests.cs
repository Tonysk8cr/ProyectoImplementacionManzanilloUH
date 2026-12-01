using FluentValidation;
using Microsoft.EntityFrameworkCore;
using VetPlatform.Application.Common;
using VetPlatform.Application.Features.Audit;
using VetPlatform.Application.Features.Identity;
using VetPlatform.Domain.Entities.Audit;
using VetPlatform.Domain.Entities.Identity;
using VetPlatform.Domain.Enums;
using VetPlatform.Domain.Interfaces.Repositories;
using VetPlatform.Infrastructure.Data;
using VetPlatform.Infrastructure.Security;
using VetPlatform.Infrastructure.Services;
using Xunit;

namespace VetPlatform.Application.Tests;

/// <summary>PBI-02 (#19) Inicio de sesión seguro: casos de uso del servicio de autenticación (tareas #90 y #35).</summary>
public class Pbi19LoginSeguroServiceTests : IDisposable
{
    private const string Password = "Secreta123";
    private readonly TestFixture _f = new();
    public void Dispose() => _f.Dispose();

    private async Task<(Guid Id, string Email)> RegisterOwnerAsync()
    {
        var email = $"{Guid.NewGuid():N}@test.com";
        using var s = _f.NewScope();
        var result = await _f.Get<IAuthService>(s).RegisterAsync(new RegisterUserCommand(email, Password, "Dueña", UserRole.PetOwner));
        Assert.True(result.Success);
        return (result.Value!.Id, email);
    }

    private async Task<Result<LoginResponse>> LoginAsync(string email, string password)
    {
        using var s = _f.NewScope();
        return await _f.Get<IAuthService>(s).LoginAsync(new LoginCommand(email, password));
    }

    private async Task<User> LoadUserAsync(Guid id)
    {
        using var s = _f.NewScope();
        return await _f.Get<AppDbContext>(s).Users.Include(u => u.UserRoles).SingleAsync(u => u.Id == id);
    }

    private async Task SuspendAsync(Guid id)
    {
        using var s = _f.NewScope();
        var db = _f.Get<AppDbContext>(s);
        (await db.Users.SingleAsync(u => u.Id == id)).IsSuspended = true;
        await db.SaveChangesAsync();
    }

    private async Task<List<AuditLog>> AuditOfAsync(Guid userId, AuditAction action)
    {
        using var s = _f.NewScope();
        return await _f.Get<AppDbContext>(s).AuditLogs.Where(a => a.ActorUserId == userId && a.Action == action).ToListAsync();
    }

    // ---------- CA01: credenciales válidas → sesión del usuario correcto ----------

    [Fact]
    public async Task CA01_credenciales_validas_inician_sesion_del_usuario_correcto()
    {
        var (id, email) = await RegisterOwnerAsync();
        await RegisterOwnerAsync(); // otro usuario: la sesión no debe confundirse

        var result = await LoginAsync(email, Password);

        Assert.True(result.Success);
        Assert.Equal(id, result.Value!.UserId);
        Assert.Equal(email, result.Value.Email);
        Assert.Contains(nameof(UserRole.PetOwner), result.Value.Roles);
        Assert.False(string.IsNullOrWhiteSpace(result.Value.SessionStamp));
        Assert.Single(await AuditOfAsync(id, AuditAction.Login), a => a.Result == AuditLog.Results.Allowed);
    }

    [Fact]
    public async Task CA01_el_correo_no_distingue_mayusculas_ni_espacios()
    {
        var (id, email) = await RegisterOwnerAsync();

        var result = await LoginAsync($"  {email.ToUpperInvariant()} ", Password);

        Assert.True(result.Success);
        Assert.Equal(id, result.Value!.UserId);
    }

    [Fact]
    public async Task CA01_la_contrasena_se_guarda_con_hash_bcrypt_y_nunca_en_texto_plano()
    {
        var (id, _) = await RegisterOwnerAsync();

        var user = await LoadUserAsync(id);

        Assert.NotEqual(Password, user.PasswordHash);
        Assert.StartsWith("$2", user.PasswordHash);
        Assert.True(new PasswordHasher().Verify(Password, user.PasswordHash));
    }

    // ---------- CA02: credenciales incorrectas no autentican ----------

    [Fact]
    public async Task CA02_contrasena_incorrecta_no_autentica()
    {
        var (id, email) = await RegisterOwnerAsync();

        var result = await LoginAsync(email, "Incorrecta123");

        Assert.False(result.Success);
        Assert.Equal(ErrorType.Unauthorized, result.ErrorType);
        Assert.Null(result.Value);
        Assert.Empty(await AuditOfAsync(id, AuditAction.Login));
    }

    [Fact]
    public async Task CA02_correo_inexistente_no_autentica()
    {
        var result = await LoginAsync("noexiste@test.com", Password);

        Assert.False(result.Success);
        Assert.Equal(ErrorType.Unauthorized, result.ErrorType);
    }

    [Theory]
    [InlineData("", Password)]
    [InlineData("no-es-correo", Password)]
    [InlineData("a@test.com", "")]
    public async Task CA02_datos_vacios_o_mal_formados_se_rechazan_antes_de_consultar(string email, string password)
    {
        var result = await LoginAsync(email, password);

        Assert.False(result.Success);
        Assert.Equal(ErrorType.Validation, result.ErrorType);
    }

    // ---------- CA04: los errores no exponen contraseñas ni detalles internos ----------

    [Fact]
    public async Task CA04_correo_inexistente_y_contrasena_incorrecta_dan_el_mismo_mensaje_generico()
    {
        var (_, email) = await RegisterOwnerAsync();

        var wrongPassword = await LoginAsync(email, "Incorrecta123");
        var unknownEmail = await LoginAsync("noexiste@test.com", "Incorrecta123");

        Assert.Equal(wrongPassword.ErrorType, unknownEmail.ErrorType);
        Assert.Equal(wrongPassword.Errors, unknownEmail.Errors);
        Assert.Equal(new[] { "Credenciales inválidas." }, wrongPassword.Errors);
        Assert.DoesNotContain(wrongPassword.Errors, e => e.Contains("Incorrecta123") || e.Contains(email));
    }

    /// <summary>Bug corregido: con un correo inexistente no se ejecutaba bcrypt, así que la respuesta era
    /// mucho más rápida y permitía averiguar qué correos están registrados (enumeración por tiempo).</summary>
    [Fact]
    public async Task CA04_correo_inexistente_igual_verifica_un_hash_para_no_revelar_por_tiempo_si_existe()
    {
        var spy = new SpyHasher();
        using var s = _f.NewScope();
        var service = new AuthService(_f.Get<IUserRepository>(s), _f.Get<IUnitOfWork>(s), spy, _f.Get<JwtTokenGenerator>(s),
            _f.Get<IAuditService>(s), _f.Get<ICurrentUserService>(s), _f.Get<TimeProvider>(s),
            _f.Get<IValidator<RegisterUserCommand>>(s), _f.Get<IValidator<LoginCommand>>(s));

        var result = await service.LoginAsync(new LoginCommand("noexiste@test.com", Password));

        Assert.False(result.Success);
        Assert.Equal(1, spy.VerifyCalls);
        Assert.StartsWith("$2", spy.LastHash); // un hash bcrypt real, con el mismo costo que los de usuarios
    }

    // ---------- CA05: cuenta suspendida ----------

    [Fact]
    public async Task CA05_cuenta_suspendida_no_inicia_sesion_y_recibe_mensaje_comprensible()
    {
        var (id, email) = await RegisterOwnerAsync();
        await SuspendAsync(id);

        var result = await LoginAsync(email, Password);

        Assert.False(result.Success);
        Assert.Equal(ErrorType.Forbidden, result.ErrorType);
        Assert.Contains(result.Errors, e => e.Contains("suspendida"));
        Assert.Single(await AuditOfAsync(id, AuditAction.Login), a => a.Result == AuditLog.Results.Denied);
    }

    [Fact]
    public async Task CA05_con_contrasena_incorrecta_no_revela_que_la_cuenta_esta_suspendida()
    {
        var (id, email) = await RegisterOwnerAsync();
        await SuspendAsync(id);

        var result = await LoginAsync(email, "Incorrecta123");

        Assert.Equal(ErrorType.Unauthorized, result.ErrorType);
        Assert.DoesNotContain(result.Errors, e => e.Contains("suspendida"));
    }

    // ---------- CA06: cerrar sesión invalida la sesión ----------

    [Fact]
    public async Task CA06_logout_invalida_el_sello_de_sesion_emitido_en_el_login()
    {
        var (id, email) = await RegisterOwnerAsync();
        var login = await LoginAsync(email, Password);
        Assert.True(CookieSession.IsValid(await LoadUserAsync(id), login.Value!.SessionStamp));

        using (var s = _f.NewScope())
            await _f.Get<IAuthService>(s).LogoutAsync(id);

        Assert.False(CookieSession.IsValid(await LoadUserAsync(id), login.Value.SessionStamp));
        Assert.Single(await AuditOfAsync(id, AuditAction.Logout));
    }

    [Fact]
    public async Task CA06_un_nuevo_login_tras_el_logout_emite_un_sello_valido()
    {
        var (id, email) = await RegisterOwnerAsync();
        await LoginAsync(email, Password);
        using (var s = _f.NewScope())
            await _f.Get<IAuthService>(s).LogoutAsync(id);

        var again = await LoginAsync(email, Password);

        Assert.True(CookieSession.IsValid(await LoadUserAsync(id), again.Value!.SessionStamp));
    }

    [Fact]
    public async Task CA06_logout_de_un_usuario_inexistente_no_falla()
    {
        using var s = _f.NewScope();
        await _f.Get<IAuthService>(s).LogoutAsync(Guid.NewGuid());
    }

    // ---------- validación de la cookie en cada petición ----------

    [Fact]
    public async Task Sesion_valida_solo_si_el_usuario_existe_no_esta_suspendido_y_el_sello_coincide()
    {
        var (id, email) = await RegisterOwnerAsync();
        var stamp = (await LoginAsync(email, Password)).Value!.SessionStamp;
        var user = await LoadUserAsync(id);

        Assert.True(CookieSession.IsValid(user, stamp));
        Assert.False(CookieSession.IsValid(null, stamp));
        Assert.False(CookieSession.IsValid(user, null));
        Assert.False(CookieSession.IsValid(user, "otro-sello"));
        user.IsSuspended = true;
        Assert.False(CookieSession.IsValid(user, stamp));
    }

    private sealed class SpyHasher : IPasswordHasher
    {
        public int VerifyCalls { get; private set; }
        public string? LastHash { get; private set; }
        public string Hash(string password) => new PasswordHasher().Hash(password);
        public bool Verify(string password, string hash) { VerifyCalls++; LastHash = hash; return false; }
    }
}
