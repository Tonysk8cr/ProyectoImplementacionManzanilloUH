# T19 (#105) — Alcance de reportes, indicadores, emergencias y marketplace

Rama: `Task105`. Work items: #59, #60, features #13 y #16.
Decisión de alcance comunicada por el equipo (responsable del alcance / profesor) el 2026-12-01. Este documento no cambia estados en el tablero de Azure DevOps: los cambios de estado y enlaces se hacen a mano siguiendo la tabla final.

## Decisión (CA01, CA03)

| Elemento | Decisión | Estado resultante |
| --- | --- | --- |
| #59 Reporte de atenciones por período | **Incluido** | Implementado en esta rama, con pruebas por criterio |
| #60 Tablero de indicadores básicos | **Incluido** | Implementado en esta rama, con pruebas por criterio |
| #13 FT Emergencias veterinarias 911 | **Incluida** | PBIs E1–E3 implementados con pantallas MVC y pruebas por criterio |
| #16 FT Marketplace | **Excluida** | Se documenta la exclusión; el código existente queda fuera del alcance |

## PBI #59 — Reporte de atenciones (`/Reports/Attentions`)

"Atención" = consulta confirmada (`Consultations.Status = Confirmed`) o atención de urgencia (`EmergencyAttendances`, que el flujo de emergencias guarda aparte). Ambas fuentes usan los mismos filtros. Los borradores no cuentan. El período se interpreta en días locales de Costa Rica (UTC-6), extremos incluidos. "Administrador" = rol `PlatformAdmin`.

| Criterio | Evidencia automatizada |
| --- | --- |
| CA01: reporte por período | `T19ReportServiceTests.Admin_gets_confirmed_attentions_inside_the_local_period_in_date_order`; `Report_includes_attendances_registered_through_the_real_emergency_flow`; `T19ReportsWebTests.Admin_filters_report_and_export_contains_the_same_rows` |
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

## Feature #13 Emergencias — PBIs E1–E3 (CA04)

Al revisar el flujo se comprobó que el API existente (`EmergencyController`, `api/emergency`) **no funcionaba de punta a punta**:
- la cookie de sesión no lleva el claim `verified` que exige la política `RequireEmergencyAccess`, así que pedir acceso o registrar una atención siempre daba 403;
- el JWT sí lo lleva, pero ningún endpoint lo entrega y el esquema por defecto es la cookie;
- los POST chocan con el filtro global de antiforgery.

Por CA06, ese controlador no cuenta como funcionalidad terminada. El flujo se entrega con pantallas MVC (`/EmergencyCare`), igual que el resto de la app. La verificación del veterinario se comprueba contra la base en `EmergencyService`, no en la cookie. El API queda sin cambios y sin uso.

**E1 — Como veterinario de urgencias, quiero identificar una mascota por su QR para saber a quién atiendo.** (`/EmergencyCare?code=`)
- CA01: con un QR válido se muestra solo un resumen mínimo (nombre, especie, raza y si tiene regente), nunca el expediente.
- CA02: solo veterinarios de urgencias autenticados acceden; un código inexistente muestra "Mascota no encontrada".
- Pruebas: `EmergencyServiceTests.Resolve_by_qr_returns_only_minimal_summary`; `EmergencyCareWebTests.Qr_lookup_shows_only_minimal_summary_and_unknown_code_is_reported`; `Only_emergency_vets_can_open_the_emergency_pages`.

**E2 — Como veterinario de urgencias verificado, quiero un acceso temporal al expediente para atender una emergencia.** (`POST /EmergencyCare/RequestAccess`)
- CA01: un veterinario verificado, con un motivo de al menos 10 caracteres, obtiene un acceso con vencimiento configurable (`EmergencyAccess:DefaultExpiryMinutes`, 120 por defecto) y puede leer el expediente.
- CA02: se notifica al propietario.
- CA03: un veterinario no verificado es rechazado y no se crea acceso.
- CA04: al vencer el acceso se bloquean la lectura y el registro de atenciones; el acceso de otro veterinario no es visible.
- Pruebas: `Verified_emergency_vet_gets_temporary_access_and_owner_is_notified`; `Unverified_emergency_vet_is_denied`; `Short_reason_is_rejected_and_no_access_is_created`; `Get_access_returns_own_access_hides_others_and_reports_expiration`; `Expired_access_blocks_reading_and_attendance_registration`; web: `Verified_vet_requests_access_registers_attendance_and_it_appears_in_the_record`, `Unverified_vet_is_denied_and_no_access_is_created`, `Expired_or_foreign_access_cannot_be_used`.

**E3 — Como veterinario de urgencias, quiero registrar la atención de emergencia para que quede en el expediente.** (`/EmergencyCare/Attend/{accessId}`)
- CA01: la atención (fecha, hallazgos, acciones e indicaciones) se registra sobre un acceso vigente y aparece en el expediente de la mascota; hallazgos y acciones son obligatorios y la fecha no puede ser futura.
- CA02: se notifica al propietario y al regente.
- CA03: la auditoría no guarda contenido clínico.
- CA04: con acceso vencido no se puede registrar.
- Pruebas: `Attendance_is_registered_with_notifications_to_owner_and_regente_then_dispatched`; `Expired_access_blocks_reading_and_attendance_registration`; web: `Verified_vet_requests_access_registers_attendance_and_it_appears_in_the_record`, `Expired_or_foreign_access_cannot_be_used`.

La aceptación de QA sigue pendiente.

## Feature #16 Marketplace — exclusión (CA05)

Marketplace queda **fuera del alcance aprobado** de esta entrega. Se deja constancia de que existe código fuera de alcance: `ProductsController`, `OrdersController` (API `api/products`, `api/orders`), `MarketplaceService`, las entidades `Product`, `Order`, `OrderItem`, `InventoryMovement`, `Store`, el rol `StoreOperator` y `MarketplaceServiceTests`. No se elimina para no alterar el esquema ya desplegado en Somee. No se crean PBIs ni se considera funcionalidad entregada (CA06).

## Acciones en el tablero (TC01–TC03)

1. #59 y #60: enlazar el PR de `Task105` y moverlos a revisión/QA con este documento como evidencia.
2. #13: crear los PBIs E1–E3 con los criterios anteriores, como hijos de la feature, enlazar el PR y pasarlos a revisión/QA.
3. #16: registrar la exclusión con un comentario que enlace a este documento y retirarla del backlog activo.
4. Revisar que ningún elemento de estas features esté en "Done" sin evidencia de criterios y pruebas.
