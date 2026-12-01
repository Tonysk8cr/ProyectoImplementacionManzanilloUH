using Microsoft.EntityFrameworkCore;
using VetPlatform.Application.Common;
using VetPlatform.Application.Features.Identity;
using VetPlatform.Application.Features.Owners;
using VetPlatform.Domain.Enums;
using VetPlatform.Infrastructure.Data;
using VetPlatform.Infrastructure.Security;
using Xunit;

namespace VetPlatform.Application.Tests;

/// <summary>T03 (#89): validación del registro de usuarios (PBI #73).</summary>
public class T03RegistroUsuariosTests
{
    private const string Clave = "Secreta1";

    private static RegisterOwnerCommand Comando(string email = "dueno@test.com", string cedula = "101230456",
        string password = Clave, string nombre = "María López", string telefono = "88887777") =>
        new(email, password, nombre, cedula, telefono, null);

    private static async Task<Result<UserDto>> Registrar(TestFixture f, RegisterOwnerCommand cmd)
    {
        using var s = f.NewScope();
        return await f.Get<IOwnerService>(s).RegisterOwnerAsync(cmd);
    }

    private static async Task<int> ContarUsuarios(TestFixture f)
    {
        using var s = f.NewScope();
        return await f.Get<AppDbContext>(s).Users.IgnoreQueryFilters().CountAsync();
    }

    // CA01 / TC01
    [Fact]
    public async Task Registro_valido_crea_una_cuenta_de_propietario_que_permite_iniciar_sesion()
    {
        using var f = new TestFixture();

        var r = await Registrar(f, Comando());

        Assert.True(r.Success, string.Join(" ", r.Errors));
        Assert.Equal(1, await ContarUsuarios(f));
        using var s = f.NewScope();
        var login = await f.Get<IAuthService>(s).LoginAsync(new LoginCommand("dueno@test.com", Clave));
        Assert.True(login.Success);
        Assert.Contains(nameof(UserRole.PetOwner), login.Value!.Roles);
    }

    [Fact]
    public async Task Correo_se_normaliza_y_el_login_no_depende_de_mayusculas_ni_espacios()
    {
        using var f = new TestFixture();
        await Registrar(f, Comando(email: "  Dueno@Test.COM "));

        using var s = f.NewScope();
        Assert.Equal("dueno@test.com", (await f.Get<AppDbContext>(s).Users.SingleAsync()).Email);
        Assert.True((await f.Get<IAuthService>(s).LoginAsync(new LoginCommand(" DUENO@test.com ", Clave))).Success);
    }

    // CA02 / TC02
    [Theory]
    [InlineData("", "101230456", Clave, "María", "88887777")]            // correo vacío
    [InlineData("no-es-correo", "101230456", Clave, "María", "88887777")] // correo inválido
    [InlineData("a@test.com", "101230456", "corta1A", "María", "88887777")] // < 8 caracteres
    [InlineData("a@test.com", "101230456", "sinmayuscula1", "María", "88887777")]
    [InlineData("a@test.com", "101230456", "SinNumeroX", "María", "88887777")]
    [InlineData("a@test.com", "101230456", Clave, "", "88887777")]       // nombre vacío
    [InlineData("a@test.com", "", Clave, "María", "88887777")]           // cédula vacía
    [InlineData("a@test.com", "12<script>", Clave, "María", "88887777")] // cédula con caracteres no permitidos
    [InlineData("a@test.com", "101230456", Clave, "María", "123")]       // teléfono inválido
    public async Task Datos_faltantes_o_invalidos_no_crean_la_cuenta_y_explican_el_error(
        string email, string cedula, string password, string nombre, string telefono)
    {
        using var f = new TestFixture();

        var r = await Registrar(f, Comando(email, cedula, password, nombre, telefono));

        Assert.False(r.Success);
        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.NotEmpty(r.Errors);
        Assert.All(r.Errors, e => Assert.False(string.IsNullOrWhiteSpace(e)));
        Assert.Equal(0, await ContarUsuarios(f));
    }

    [Fact]
    public async Task No_se_puede_registrar_un_rol_administrativo_por_registro_publico()
    {
        using var f = new TestFixture();
        using var s = f.NewScope();

        var r = await f.Get<IAuthService>(s).RegisterAsync(
            new RegisterUserCommand("admin@test.com", Clave, "Intruso", UserRole.PlatformAdmin));

        Assert.Equal(ErrorType.Validation, r.ErrorType);
        Assert.Equal(0, await ContarUsuarios(f));
    }

    // CA03 / TC03
    [Theory]
    [InlineData("dueno@test.com")]
    [InlineData("DUENO@Test.com")]
    [InlineData("  dueno@test.com  ")] // bug: antes pasaba la verificación y fallaba con 500 por el índice único
    public async Task Correo_duplicado_se_rechaza_con_conflicto(string duplicado)
    {
        using var f = new TestFixture();
        Assert.True((await Registrar(f, Comando())).Success);

        var r = await Registrar(f, Comando(email: duplicado, cedula: "202340567"));

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal(1, await ContarUsuarios(f));
    }

    [Fact]
    public async Task Cedula_duplicada_se_rechaza_aunque_cambien_mayusculas()
    {
        using var f = new TestFixture();
        Assert.True((await Registrar(f, Comando(cedula: "AB-12345"))).Success);

        var r = await Registrar(f, Comando(email: "otro@test.com", cedula: "ab-12345"));

        Assert.Equal(ErrorType.Conflict, r.ErrorType);
        Assert.Equal(1, await ContarUsuarios(f));
    }

    // CA04 / TC03
    [Fact]
    public async Task La_contrasena_se_guarda_como_hash_bcrypt_y_no_en_texto_plano()
    {
        using var f = new TestFixture();
        await Registrar(f, Comando());

        using var s = f.NewScope();
        var hash = (await f.Get<AppDbContext>(s).Users.SingleAsync()).PasswordHash;
        Assert.NotEqual(Clave, hash);
        Assert.DoesNotContain(Clave, hash);
        Assert.StartsWith("$2", hash);
        Assert.True(new PasswordHasher().Verify(Clave, hash));
    }

    [Fact]
    public void Dos_hashes_de_la_misma_contrasena_son_distintos_por_la_sal()
    {
        var hasher = new PasswordHasher();
        Assert.NotEqual(hasher.Hash(Clave), hasher.Hash(Clave));
        Assert.False(hasher.Verify("Otra1234", hasher.Hash(Clave)));
    }
}
