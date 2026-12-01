# Feature #16 Marketplace — PBIs M1–M6

Rama: `FEATURE16`. Corrige la exclusión registrada en `docs/T19-ALCANCE.md`: el profesor pidió el Marketplace, así que la feature queda **incluida**.

## Punto de partida

El backend ya existía (`MarketplaceService`, entidades `Store`, `Product`, `Order`, `OrderItem`, `InventoryMovement`, API `api/products` y `api/orders`), pero solo por API JSON, sin pantallas ni PBIs. Igual que con Emergencias (#13), eso no cuenta como funcionalidad terminada (CA06 de T19). Esta rama agrega:

- pantallas MVC para los tres roles (`PlatformAdmin`, `StoreOperator`, `PetOwner`);
- en el servicio, las consultas que faltaban (tiendas, pedidos por tienda y por comprador, historial de inventario), la cancelación por el comprador y la suspensión de tiendas;
- validación de límites (`MarketplaceLimits`), para que un valor fuera de rango no llegue a la base como error 500.

**Base de datos:** no hay migración nueva. Las tablas ya están en `InitialCreate` y en Somee. La prueba `Migrations_snapshot_matches_the_current_model` sigue pasando. `database/TestObjects.sql` agrega la cuenta `tienda@vetdemo.test`, una tienda y 4 productos demo.

## Reglas de negocio

- Un pedido reserva stock en el momento (todo o nada). Rechazarlo o cancelarlo libera la reserva. Entregarlo la descuenta de bodega y lo deja en el historial de inventario.
- Estados: Pendiente → Aceptado → En preparación → Entregado. Rechazado solo desde Pendiente, y siempre con motivo. Cancelado desde Pendiente (lo puede hacer el comprador o el operador) o desde Aceptado / En preparación (solo el operador).
- Precio y nombre del producto se copian de la base al crear el pedido. Editar el producto después no cambia los pedidos ya hechos.
- Si el formulario se envía dos veces, se crea un solo pedido (clave de idempotencia por comprador).
- Los montos son en colones (₡), con hora de Costa Rica (UTC-6).

## PBIs

**M1. Como administrador de la plataforma, quiero dar de alta tiendas con su operador, para habilitar la venta.** (`/StoreAdministration`)
- CA01: solo `PlatformAdmin` crea tiendas. Se crea la cuenta del operador (verificada, rol `StoreOperator`) y la tienda en una sola transacción.
- CA02: un correo ya registrado o una contraseña débil se rechazan sin dejar nada creado.
- CA03: al iniciar sesión, el operador llega directamente a su tienda.
- CA04: una tienda suspendida desaparece del catálogo y no recibe pedidos; al reactivarla vuelve.
- Pruebas: `F16MarketplaceServiceTests.M1_only_admin_creates_stores_and_the_operator_must_be_an_active_store_operator`, `M1_suspended_store_leaves_the_catalog_and_rejects_new_orders`; web: `MarketplaceWebTests.Admin_creates_a_store_with_its_operator_who_then_lands_on_the_store`, `Suspended_store_disappears_for_owners_until_reactivated`.

**M2. Como operador de tienda, quiero gestionar mis productos, para ofrecerlos en el catálogo.** (`/StoreManagement`)
- CA01: crear y editar un producto con nombre (máx. 200), descripción opcional (máx. 2000) y precio entre ₡0,01 y ₡9 999 999. Acepta "12500.50" y "12500,50".
- CA02: el producto nace como borrador; solo los publicados aparecen en el catálogo, y se puede despublicar.
- CA03: el operador no puede ver ni modificar productos de otra tienda (responde 404).
- Pruebas: `M2_product_needs_valid_name_and_price_and_only_its_operator_can_manage_it`, `M2_buyers_only_see_published_products_without_internal_stock`; web: `Operator_creates_prices_stocks_and_publishes_a_product`, `Operator_cannot_touch_another_stores_products`.

**M3. Como operador de tienda, quiero registrar entradas y salidas de inventario, para que el stock sea real.** (`/StoreManagement/Inventory/{id}`)
- CA01: movimiento con cantidad distinta de cero (±100 000 como máximo) y motivo obligatorio; queda en un historial, del más reciente al más antiguo.
- CA02: un movimiento no puede dejar la bodega por debajo de lo reservado por pedidos.
- CA03: el operador ve, por producto, lo que hay en bodega, lo reservado y lo disponible.
- Pruebas: `M3_inventory_history_is_kept_and_stock_never_drops_below_reservations`; web: `Operator_creates_prices_stocks_and_publishes_a_product`.

**M4. Como propietario, quiero comprar productos de una tienda, para cuidar a mi mascota.** (`/Marketplace`)
- CA01: veo las tiendas activas y sus productos publicados con el stock disponible.
- CA02: hago un pedido con varias cantidades; se reserva el stock y se notifica a la tienda.
- CA03: sin cantidades, con más del stock disponible o con productos no publicados o de otra tienda, el pedido se rechaza con un mensaje claro y no reserva nada.
- CA04: enviar el formulario dos veces crea un solo pedido.
- Pruebas: `M4_order_uses_database_prices_reserves_stock_and_notifies_the_store`, `M4_drafts_products_of_other_stores_excess_and_non_owners_are_rejected`; web: `Owner_orders_once_even_if_the_form_is_sent_twice_and_invalid_orders_are_explained`.

**M5. Como operador de tienda, quiero atender los pedidos de mi tienda, para entregarlos.** (`/StoreOrders`)
- CA01: veo los pedidos de mi tienda con el nombre y correo del comprador.
- CA02: acepto o rechazo (con motivo) los pendientes, y avanzo los aceptados a En preparación y Entregado. No se pueden saltar estados.
- CA03: cada cambio se notifica al comprador.
- CA04: otro operador no ve ni modifica los pedidos de mi tienda.
- Pruebas: `M5_store_orders_are_only_visible_and_actionable_by_their_operator`, `M5_operator_follows_the_order_lifecycle_and_rejection_requires_a_reason`; web: `Operator_moves_the_order_to_delivered_and_the_owner_follows_each_status`, `Rejection_needs_a_reason_and_the_owner_can_cancel_only_pending_orders`, `Orders_are_invisible_to_other_owners_and_other_stores`.

**M6. Como propietario, quiero seguir mis pedidos, para saber cuándo llegan.** (`/MyOrders`)
- CA01: veo mis pedidos (los más recientes primero) con tienda, estado, productos y total; el motivo aparece si fue rechazado.
- CA02: puedo cancelar un pedido mientras siga pendiente; se libera el stock y se avisa a la tienda.
- CA03: no veo ni cancelo pedidos de otros propietarios (responde 404).
- Pruebas: `M6_buyer_sees_only_own_orders_and_cancels_only_while_pending`; web: `Rejection_needs_a_reason_and_the_owner_can_cancel_only_pending_orders`, `Orders_are_invisible_to_other_owners_and_other_stores`.

Control de acceso por rol para las cuatro áreas: `MarketplaceWebTests.Each_marketplace_area_only_opens_for_its_role`.

## Seguridad (revisión OWASP Top 10:2025)

- **A01 Control de acceso:** la autorización por recurso está en el servicio (operador ↔ tienda, comprador ↔ pedido). Un id ajeno responde 404, y lo cubren pruebas web.
- **Lógica de negocio:** el formulario no envía precio. El `ProductId` se valida contra la tienda y contra que el producto esté publicado. Rechazar exige motivo. Las transiciones de estado se validan en el dominio.
- **CSRF / mass assignment:** antiforgery en todos los POST y `[Bind]` en cada formulario.
- **Entrada:** límites de longitud, monto y cantidad compartidos entre los formularios y el servicio.
- **Auditoría:** se registran altas y suspensiones de tiendas, cambios de productos e inventario, y pedidos.
- **Riesgo conocido (bajo):** un propietario puede reservar stock con pedidos pendientes hasta que el operador los rechace. Mejora posible: limitar los pendientes por comprador o hacerlos vencer.

La aceptación de QA sigue pendiente.

## Acciones en el tablero

1. Crear los PBIs M1–M6 como hijos de #16 con los criterios anteriores, enlazar el PR de `FEATURE16` y pasarlos a revisión o QA.
2. Comentar en #16 y en #105 que la exclusión se revirtió a pedido del profesor, enlazando este documento.
3. Sacar #16 y la épica #108 del estado de exclusión y dejarlas activas.
