# T19 (#105) — Alcance de reportes, indicadores, emergencias y marketplace

Rama: `Task105`. Work items: #59, #60, features #13 y #16.
Decisión de alcance comunicada por el equipo (responsable del alcance / profesor) el 2026-12-01. Este documento no cambia estados en el tablero de Azure DevOps: los cambios de estado y enlaces se hacen a mano siguiendo la tabla final.

## Decisión (CA01, CA03)

| Elemento | Decisión | Estado resultante |
| --- | --- | --- |
| #59 Reporte de atenciones por período | **Incluido** | Implementado en esta rama, con pruebas por criterio |
| #60 Tablero de indicadores básicos | **Incluido** | Implementado en esta rama, con pruebas por criterio |
| #13 FT Emergencias veterinarias 911 | **Incluida** | Se crean PBIs E1–E3 (abajo) respaldados por el código y las pruebas existentes |
| #16 FT Marketplace | **Excluida** | Se documenta la exclusión; el código existente queda fuera del alcance |

## PBI #59 — Reporte de atenciones (`/Reports/Attentions`)

"Atención" = consulta confirmada (`Consultations.Status = Confirmed`), rutinaria o de emergencia. Los borradores no cuentan. El período se interpreta en días locales de Costa Rica (UTC-6), extremos incluidos. "Administrador" = rol `PlatformAdmin`.

| Criterio | Evidencia automatizada |
| --- | --- |
| CA01: reporte por período | `T19ReportServiceTests.Admin_gets_confirmed_attentions_inside_the_local_period_in_date_order`; `T19ReportsWebTests.Admin_filters_report_and_export_contains_the_same_rows` |
| CA02: filtros fecha, veterinario, especie | `T19ReportServiceTests.Filters_by_vet_and_species_return_only_matching_rows`; `Filter_options_list_vets_with_attentions_and_existing_species` |
| CA03: período vacío con mensaje claro | `T19ReportServiceTests.Period_without_attentions_returns_empty_list_and_inverted_period_is_rejected`; `T19ReportsWebTests.Period_without_attentions_shows_clear_message_and_invalid_period_is_rejected` |
| CA04: exportación con los mismos datos | `T19ReportServiceTests.Csv_contains_the_same_rows_escapes_commas_and_neutralizes_formulas`; `T19ReportsWebTests.Admin_filters_report_and_export_contains_the_same_rows` (CSV UTF-8, protegido contra inyección de fórmulas) |
| CA05: solo administradores | `T19ReportServiceTests.Non_platform_admins_are_forbidden`; `T19ReportsWebTests.Only_platform_admin_can_open_dashboard_report_and_export` |

## PBI #60 — Tablero de indicadores (`/Reports`)

Citas atendidas = `Completed`; citas pendientes = `Booked`; mascotas activas = `PetStatus.Active`. Se calcula en cada carga, sin caché.

| Criterio | Evidencia automatizada |
| --- | --- |
| CA01: tres indicadores | `T19ReportServiceTests.Dashboard_counts_real_data_and_reflects_changes_on_reload`; `T19ReportsWebTests.Admin_sees_the_three_indicators_and_nav_link` |
| CA02: datos reales, se actualizan al recargar | `T19ReportServiceTests.Dashboard_counts_real_data_and_reflects_changes_on_reload` |
| CA03: sin datos muestra 0 | `T19ReportServiceTests.Dashboard_shows_zero_when_there_is_no_data` |
| CA04: solo administradores | `T19ReportServiceTests.Non_platform_admins_are_forbidden`; `T19ReportsWebTests.Only_platform_admin_can_open_dashboard_report_and_export` |

## Feature #13 Emergencias — PBIs propuestos (CA04)

Los flujos se revisaron sobre `EmergencyController` (API `api/emergency`) y `EmergencyService`. Hoy no hay pantallas MVC: el flujo es solo por API. Por CA06, estos PBIs **no** se marcan como terminados solo porque el controlador existe. Pueden cerrarse cuando QA acepte los criterios con la evidencia indicada.

**E1 — Como veterinario de urgencias, quiero identificar una mascota por su QR para saber a quién atiendo.**
- CA01: con un QR válido se obtiene solo un resumen mínimo (identidad y si tiene regente), nunca el expediente.
- CA02: solo veterinarios autenticados pueden resolver un QR.
- Prueba: `EmergencyServiceTests.Resolve_by_qr_returns_only_minimal_summary`.

**E2 — Como veterinario de urgencias verificado, quiero un acceso temporal al expediente para atender una emergencia.**
- CA01: un veterinario verificado obtiene un acceso con vencimiento configurable (`EmergencyAccess:DefaultExpiryMinutes`, 120 por defecto) y puede leer el historial.
- CA02: se notifica al propietario.
- CA03: un veterinario no verificado es rechazado.
- CA04: al vencer el acceso, se bloquean la lectura y el registro de atenciones.
- Pruebas: `Verified_emergency_vet_gets_temporary_access_and_owner_is_notified`; `Unverified_emergency_vet_is_denied`; `Expired_access_blocks_reading_and_attendance_registration`.

**E3 — Como veterinario de urgencias, quiero registrar la atención de emergencia para que quede en el expediente.**
- CA01: la atención se registra sobre un acceso vigente.
- CA02: se notifica al propietario y al regente.
- CA03: la auditoría no guarda contenido clínico.
- CA04: con acceso vencido no se puede registrar.
- Pruebas: `Attendance_is_registered_with_notifications_to_owner_and_regente_then_dispatched`; `Expired_access_blocks_reading_and_attendance_registration`.

Pendiente para cerrar E1–E3: no hay pruebas web (HTTP) del API de emergencias. La aceptación de QA sigue pendiente.

## Feature #16 Marketplace — exclusión (CA05)

Marketplace queda **fuera del alcance aprobado** de esta entrega. Se deja constancia de que existe código fuera de alcance: `ProductsController`, `OrdersController` (API `api/products`, `api/orders`), `MarketplaceService`, las entidades `Product`, `Order`, `OrderItem`, `InventoryMovement`, `Store`, el rol `StoreOperator` y `MarketplaceServiceTests`. No se elimina para no alterar el esquema ya desplegado en Somee. No se crean PBIs ni se considera funcionalidad entregada (CA06).

## Acciones en el tablero (TC01–TC03)

1. #59 y #60: enlazar el PR de `Task105` y moverlos a revisión/QA con este documento como evidencia.
2. #13: crear los PBIs E1–E3 con los criterios anteriores, como hijos de la feature, en estado "New" o "Approved" (no "Done").
3. #16: registrar la exclusión con un comentario que enlace a este documento y retirarla del backlog activo.
4. Revisar que ningún elemento de estas features esté en "Done" sin evidencia de criterios y pruebas.
