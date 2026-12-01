using System.Net;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VetPlatform.Domain.Entities.Identity;
using VetPlatform.Domain.Entities.Marketplace;
using VetPlatform.Domain.Entities.Organizations;
using VetPlatform.Domain.Enums;
using VetPlatform.Infrastructure.Data;
using VetPlatform.Infrastructure.Security;

namespace VetPlatform.Web.Tests;

/// <summary>Feature #16 Marketplace, PBIs M1–M6, sobre HTTP real (cookie + antiforgery).</summary>
public class MarketplaceWebTests : IClassFixture<VetPlatformWebFactory>
{
    private readonly VetPlatformWebFactory _factory;
    public MarketplaceWebTests(VetPlatformWebFactory factory) => _factory = factory;

    private async Task<(HttpClient Client, Guid User, string Email)> Login(UserRole role, string name = "Cuenta QA")
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = new User { Email = $"mk-{Guid.NewGuid():N}@test.com", FullName = name, IsVerified = true,
            PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().Hash("Secreta1") };
        user.UserRoles.Add(new UserRoleAssignment { UserId = user.Id, Role = role });
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return (await LoginAs(user.Email), user.Id, user.Email);
    }

    private async Task<HttpClient> LoginAs(string email)
    {
        var client = WebTestHelpers.CreateClient(_factory);
        var (token, _) = await WebTestHelpers.GetFormAsync(client, "/Account/Login");
        Assert.Equal(HttpStatusCode.Redirect, (await client.PostAsync("/Account/Login", WebTestHelpers.Form(token,
            ("Email", email), ("Password", "Secreta1")))).StatusCode);
        return client;
    }

    /// <summary>Tienda activa del operador con un producto publicado.</summary>
    private async Task<(Guid Store, Guid Product)> SeedStore(Guid operatorId, int stock = 5, decimal price = 2500m, string name = "Croquetas QA")
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var store = new Store { Name = $"Tienda {Guid.NewGuid():N}"[..20], OperatorUserId = operatorId, Address = "Limón" };
        var product = new Product { StoreId = store.Id, Name = name, Price = price, IsPublished = true, StockOnHand = stock };
        db.Stores.Add(store); db.Products.Add(product);
        await db.SaveChangesAsync();
        return (store.Id, product.Id);
    }

    /// <summary>Texto de la página ya decodificado (Razor codifica las tildes como &amp;#xE1;).</summary>
    private static async Task<string> Page(HttpClient client, string url) => WebUtility.HtmlDecode(await client.GetStringAsync(url));
    private static async Task<string> Body(HttpResponseMessage response) => WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

    private T Db<T>(Func<AppDbContext, T> query)
    {
        using var scope = _factory.Services.CreateScope();
        return query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private static async Task<HttpResponseMessage> PostForm(HttpClient client, string formUrl, string action, params (string, string)[] fields)
    {
        var (token, _) = await WebTestHelpers.GetFormAsync(client, formUrl);
        return await client.PostAsync(action, WebTestHelpers.Form(token, fields));
    }

    private static async Task<(HttpResponseMessage Response, string Key)> PlaceOrder(HttpClient client, Guid store, Guid product, int qty, string? key = null)
    {
        var html = await Page(client, $"/Marketplace/Store/{store}");
        key ??= Regex.Match(html, "name=\"IdempotencyKey\" value=\"([^\"]+)\"").Groups[1].Value;
        var response = await client.PostAsync($"/Marketplace/Order/{store}", WebTestHelpers.Form(WebTestHelpers.AntiforgeryToken(html),
            ("IdempotencyKey", key), ("Items[0].ProductId", product.ToString()), ("Items[0].Quantity", qty.ToString()), ("Notes", "Tocar el timbre")));
        return (response, key);
    }

    private static Guid OrderIdFrom(HttpResponseMessage response) =>
        Guid.Parse(Regex.Match(response.Headers.Location!.ToString(), "/MyOrders/Details/([0-9a-f-]+)").Groups[1].Value);

    [Theory]
    [InlineData(UserRole.PetOwner, "/Marketplace")]
    [InlineData(UserRole.PetOwner, "/MyOrders")]
    [InlineData(UserRole.StoreOperator, "/StoreManagement")]
    [InlineData(UserRole.PlatformAdmin, "/StoreAdministration")]
    public async Task Each_marketplace_area_only_opens_for_its_role(UserRole allowed, string path)
    {
        foreach (var role in new[] { UserRole.PetOwner, UserRole.StoreOperator, UserRole.PlatformAdmin, UserRole.AttendingVet })
        {
            var (client, _, _) = await Login(role);
            using (client)
            {
                var response = await client.GetAsync(path);
                if (role == allowed) Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                else Assert.Contains("AccessDenied", response.Headers.Location!.ToString());
            }
        }
        var anonymous = await WebTestHelpers.CreateClient(_factory).GetAsync(path);
        Assert.Contains("/Account/Login", anonymous.Headers.Location!.ToString());
    }

    [Fact] // M1
    public async Task Admin_creates_a_store_with_its_operator_who_then_lands_on_the_store()
    {
        var (admin, _, _) = await Login(UserRole.PlatformAdmin);
        Assert.Contains("href=\"/StoreAdministration\"", await Page(admin, "/"));
        var email = $"op-{Guid.NewGuid():N}@test.com";
        var storeName = $"Patitas {Guid.NewGuid():N}"[..20];
        var created = await PostForm(admin, "/StoreAdministration/Create", "/StoreAdministration/Create",
            ("StoreName", storeName), ("Address", "Puerto Viejo"), ("OperatorFullName", "Operadora QA"), ("OperatorEmail", email), ("OperatorPassword", "Secreta1"));
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        Assert.Contains(storeName, await Page(admin, "/StoreAdministration"));

        // El mismo correo no crea otra tienda (la transacción no deja nada a medias).
        var duplicate = await PostForm(admin, "/StoreAdministration/Create", "/StoreAdministration/Create",
            ("StoreName", "Duplicada " + storeName), ("OperatorFullName", "Otra"), ("OperatorEmail", email), ("OperatorPassword", "Secreta1"));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Contains("ya está registrado", await Body(duplicate));
        Assert.Equal(0, Db(db => db.Stores.Count(s => s.Name == "Duplicada " + storeName)));

        var weak = await PostForm(admin, "/StoreAdministration/Create", "/StoreAdministration/Create",
            ("StoreName", "Débil"), ("OperatorFullName", "Otra"), ("OperatorEmail", $"weak-{Guid.NewGuid():N}@test.com"), ("OperatorPassword", "sinmayuscula"));
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);

        using var op = WebTestHelpers.CreateClient(_factory);
        var (token, _) = await WebTestHelpers.GetFormAsync(op, "/Account/Login");
        var login = await op.PostAsync("/Account/Login", WebTestHelpers.Form(token, ("Email", email), ("Password", "Secreta1")));
        Assert.Equal("/StoreManagement", login.Headers.Location!.ToString());
        var landing = await op.GetAsync("/StoreManagement");
        Assert.StartsWith("/StoreManagement/Products?storeId=", landing.Headers.Location!.ToString());
        Assert.Contains(storeName, await Page(op, landing.Headers.Location!.ToString()));
    }

    [Fact] // M1
    public async Task Suspended_store_disappears_for_owners_until_reactivated()
    {
        var (_, opId, _) = await Login(UserRole.StoreOperator);
        var (store, product) = await SeedStore(opId);
        var (admin, _, _) = await Login(UserRole.PlatformAdmin);
        var (owner, _, _) = await Login(UserRole.PetOwner);

        Assert.Equal(HttpStatusCode.Redirect, (await PostForm(admin, "/StoreAdministration", "/StoreAdministration/SetStatus",
            ("id", store.ToString()), ("status", "Suspended"))).StatusCode);
        Assert.DoesNotContain(store.ToString(), await Page(owner, "/Marketplace"));
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/Marketplace/Store/{store}")).StatusCode);

        await PostForm(admin, "/StoreAdministration", "/StoreAdministration/SetStatus", ("id", store.ToString()), ("status", "Active"));
        Assert.Equal(HttpStatusCode.Redirect, (await PlaceOrder(owner, store, product, 1)).Response.StatusCode);
    }

    [Fact] // M2 + M3
    public async Task Operator_creates_prices_stocks_and_publishes_a_product()
    {
        var (op, opId, _) = await Login(UserRole.StoreOperator);
        var (store, _) = await SeedStore(opId);
        var (owner, _, _) = await Login(UserRole.PetOwner);
        Assert.Contains("href=\"/StoreManagement\"", await Page(op, "/"));

        var invalid = await PostForm(op, $"/StoreManagement/CreateProduct?storeId={store}", $"/StoreManagement/CreateProduct?storeId={store}",
            ("Name", "Arena"), ("Price", "doce mil"));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Contains("Precio inválido", await Body(invalid));

        var created = await PostForm(op, $"/StoreManagement/CreateProduct?storeId={store}", $"/StoreManagement/CreateProduct?storeId={store}",
            ("Name", "Arena aglomerante"), ("Description", "10 kg"), ("Price", "12500,50"));
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        var inventoryUrl = created.Headers.Location!.ToString();
        var productId = Guid.Parse(inventoryUrl.Split('/').Last());
        Assert.Equal(12500.50m, Db(db => db.Products.Single(p => p.Id == productId).Price));
        Assert.DoesNotContain("Arena aglomerante", await Page(owner, $"/Marketplace/Store/{store}")); // borrador

        Assert.Equal(HttpStatusCode.BadRequest, (await PostForm(op, inventoryUrl, inventoryUrl, ("Quantity", "0"), ("Reason", "Nada"))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await PostForm(op, inventoryUrl, inventoryUrl, ("Quantity", "8"), ("Reason", "Compra al proveedor"))).StatusCode);
        Assert.Contains("Compra al proveedor", await Page(op, inventoryUrl));

        Assert.Equal(HttpStatusCode.Redirect, (await PostForm(op, $"/StoreManagement/Products?storeId={store}", "/StoreManagement/Publish",
            ("id", productId.ToString()), ("publish", "true"))).StatusCode);
        var catalog = await Page(owner, $"/Marketplace/Store/{store}");
        Assert.Contains("Arena aglomerante", catalog);
        Assert.Contains("max=\"8\"", catalog);

        var edited = await PostForm(op, $"/StoreManagement/EditProduct/{productId}", $"/StoreManagement/EditProduct/{productId}",
            ("Name", "Arena aglomerante"), ("Description", "10 kg"), ("Price", "13000"));
        Assert.Equal(HttpStatusCode.Redirect, edited.StatusCode);
        Assert.Equal(13000m, Db(db => db.Products.Single(p => p.Id == productId).Price));
    }

    [Fact] // M2 + M3: aislamiento entre tiendas
    public async Task Operator_cannot_touch_another_stores_products()
    {
        var (_, ownerOp, _) = await Login(UserRole.StoreOperator);
        var (store, product) = await SeedStore(ownerOp);
        var (intruder, intruderId, _) = await Login(UserRole.StoreOperator);
        await SeedStore(intruderId);
        var (_, ownerOfForm) = await SeedStore(intruderId, name: "Propio");
        var token = WebTestHelpers.AntiforgeryToken(await Page(intruder, $"/StoreManagement/EditProduct/{ownerOfForm}"));

        Assert.Equal(HttpStatusCode.NotFound, (await intruder.GetAsync($"/StoreManagement/Products?storeId={store}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await intruder.GetAsync($"/StoreManagement/Inventory/{product}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await intruder.PostAsync($"/StoreManagement/EditProduct/{product}",
            WebTestHelpers.Form(token, ("Name", "Hackeado"), ("Price", "1")))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await intruder.PostAsync($"/StoreManagement/Inventory/{product}",
            WebTestHelpers.Form(token, ("Quantity", "-5"), ("Reason", "Robo")))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await intruder.PostAsync("/StoreManagement/Publish",
            WebTestHelpers.Form(token, ("id", product.ToString()), ("publish", "false")))).StatusCode);
        Assert.Equal("Croquetas QA", Db(db => db.Products.Single(p => p.Id == product).Name));
    }

    [Fact] // M4
    public async Task Owner_orders_once_even_if_the_form_is_sent_twice_and_invalid_orders_are_explained()
    {
        var (_, opId, _) = await Login(UserRole.StoreOperator);
        var (store, product) = await SeedStore(opId, stock: 5, price: 2500m);
        var (owner, ownerId, _) = await Login(UserRole.PetOwner);
        Assert.Contains("href=\"/Marketplace\"", await Page(owner, "/"));
        Assert.Contains(store.ToString(), await Page(owner, "/Marketplace"));

        var none = await PlaceOrder(owner, store, product, 0);
        Assert.Equal(HttpStatusCode.BadRequest, none.Response.StatusCode);
        Assert.Contains("al menos un producto", await Body(none.Response));

        var excess = await PlaceOrder(owner, store, product, 6);
        Assert.Equal(HttpStatusCode.Conflict, excess.Response.StatusCode);
        Assert.Contains("Stock insuficiente", await Body(excess.Response));

        var (first, key) = await PlaceOrder(owner, store, product, 2);
        Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);
        var (again, _) = await PlaceOrder(owner, store, product, 2, key);
        Assert.Equal(first.Headers.Location, again.Headers.Location);
        Assert.Equal(1, Db(db => db.Orders.Count(o => o.BuyerUserId == ownerId)));
        Assert.Equal(2, Db(db => db.Products.Single(p => p.Id == product).ReservedStock));

        var details = await Page(owner, first.Headers.Location!.ToString());
        Assert.Contains("Pendiente", details);
        Assert.Contains("Tocar el timbre", details);
        Assert.Contains("Croquetas QA", details);
        Assert.Contains(first.Headers.Location!.ToString(), await Page(owner, "/MyOrders"));
    }

    [Fact] // M5 + M6
    public async Task Operator_moves_the_order_to_delivered_and_the_owner_follows_each_status()
    {
        var (op, opId, _) = await Login(UserRole.StoreOperator);
        var (store, product) = await SeedStore(opId, stock: 5);
        var (owner, _, _) = await Login(UserRole.PetOwner, "Laura Compradora");
        var orderId = OrderIdFrom((await PlaceOrder(owner, store, product, 2)).Response);

        Assert.Contains("Laura Compradora", await Page(op, $"/StoreOrders?storeId={store}"));
        var detailsUrl = $"/StoreOrders/Details/{orderId}";
        Assert.Equal(HttpStatusCode.Redirect, (await PostForm(op, detailsUrl, $"/StoreOrders/Accept/{orderId}")).StatusCode);
        Assert.Contains("Aceptado", await Page(owner, $"/MyOrders/Details/{orderId}"));
        // Saltar estados no está permitido.
        var skip = await PostForm(op, detailsUrl, $"/StoreOrders/SetStatus/{orderId}", ("status", "Delivered"));
        Assert.Equal(HttpStatusCode.Conflict, skip.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await PostForm(op, detailsUrl, $"/StoreOrders/SetStatus/{orderId}", ("status", "InPreparation"))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await PostForm(op, detailsUrl, $"/StoreOrders/SetStatus/{orderId}", ("status", "Delivered"))).StatusCode);

        Assert.Contains("Entregado", await Page(owner, $"/MyOrders/Details/{orderId}"));
        Assert.DoesNotContain("Cancelar pedido", await Page(owner, $"/MyOrders/Details/{orderId}"));
        Assert.Equal((3, 0), Db(db => db.Products.Where(p => p.Id == product).Select(p => new { p.StockOnHand, p.ReservedStock }).AsEnumerable()
            .Select(p => (p.StockOnHand, p.ReservedStock)).Single()));
    }

    [Fact] // M5 + M6
    public async Task Rejection_needs_a_reason_and_the_owner_can_cancel_only_pending_orders()
    {
        var (op, opId, _) = await Login(UserRole.StoreOperator);
        var (store, product) = await SeedStore(opId, stock: 10);
        var (owner, _, _) = await Login(UserRole.PetOwner);
        var rejectedId = OrderIdFrom((await PlaceOrder(owner, store, product, 1)).Response);
        var cancelledId = OrderIdFrom((await PlaceOrder(owner, store, product, 3)).Response);

        var noReason = await PostForm(op, $"/StoreOrders/Details/{rejectedId}", $"/StoreOrders/Reject/{rejectedId}", ("reason", ""));
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        Assert.Contains("motivo del rechazo", await Body(noReason));
        await PostForm(op, $"/StoreOrders/Details/{rejectedId}", $"/StoreOrders/Reject/{rejectedId}", ("reason", "Producto dañado en bodega"));
        var rejected = await Page(owner, $"/MyOrders/Details/{rejectedId}");
        Assert.Contains("Rechazado", rejected);
        Assert.Contains("Producto dañado en bodega", rejected);

        Assert.Equal(HttpStatusCode.Redirect, (await PostForm(owner, $"/MyOrders/Details/{cancelledId}", $"/MyOrders/Cancel/{cancelledId}")).StatusCode);
        Assert.Contains("Cancelado", await Page(owner, $"/MyOrders/Details/{cancelledId}"));
        Assert.Equal(0, Db(db => db.Products.Single(p => p.Id == product).ReservedStock));
        var twice = await PostForm(owner, "/MyOrders", $"/MyOrders/Cancel/{cancelledId}");
        Assert.Equal(HttpStatusCode.Conflict, twice.StatusCode);
    }

    [Fact] // M5 + M6: aislamiento de pedidos
    public async Task Orders_are_invisible_to_other_owners_and_other_stores()
    {
        var (_, opId, _) = await Login(UserRole.StoreOperator);
        var (store, product) = await SeedStore(opId);
        var (owner, _, _) = await Login(UserRole.PetOwner);
        var orderId = OrderIdFrom((await PlaceOrder(owner, store, product, 1)).Response);
        var (stranger, _, _) = await Login(UserRole.PetOwner);
        var (otherOp, otherOpId, _) = await Login(UserRole.StoreOperator);
        var (otherStore, _) = await SeedStore(otherOpId);

        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/MyOrders/Details/{orderId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostForm(stranger, "/MyOrders", $"/MyOrders/Cancel/{orderId}")).StatusCode);
        Assert.DoesNotContain(orderId.ToString(), await Page(stranger, "/MyOrders"));

        Assert.Equal(HttpStatusCode.NotFound, (await otherOp.GetAsync($"/StoreOrders?storeId={store}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherOp.GetAsync($"/StoreOrders/Details/{orderId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostForm(otherOp, $"/StoreOrders?storeId={otherStore}", $"/StoreOrders/Accept/{orderId}")).StatusCode);
        Assert.Equal("Pending", Db(db => db.Orders.Single(o => o.Id == orderId).Status.ToString()));
    }
}
