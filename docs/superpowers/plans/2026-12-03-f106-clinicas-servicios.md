# F106 Clínicas y servicios veterinarios — Plan de implementación

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Completar la búsqueda de clínicas (PBI #21 / Task #99) y el perfil de la clínica (PBI #25 / Task #101) sobre el `/Clinics` existente, con horario de atención, servicios y profesionales.

**Architecture:** Se reutiliza el MVC actual: `ClinicDirectoryController` (`/Clinics`, `/Clinics/{id}`) → `IClinicDirectoryService` (Application) → `ClinicDirectoryService` (Infrastructure, EF Core). Se agregan dos tablas normalizadas (`ClinicOpeningHours`, `ClinicServiceOfferings`), una columna `SearchText` normalizada para buscar sin depender de la collation, y una pantalla para que el administrador de la clínica edite su perfil. La búsqueda y la paginación pasan del controlador (en memoria) a la consulta SQL.

**Tech Stack:** ASP.NET Core 8 MVC + Razor, EF Core (SQL Server en producción, SQLite en pruebas), xUnit (`VetPlatform.Application.Tests`, `VetPlatform.Web.Tests`).

**Spec:** Azure Boards #106, #21, #25, #99, #101 (criterios copiados abajo) y las decisiones del 2026-12-03: filtros = texto + servicio + "con horarios disponibles"; solo clínicas (no tiendas); tablas normalizadas.

## Criterios a cubrir

| ID | Criterio (resumen literal) |
| --- | --- |
| #99-CA01 | La búsqueda permite usar los campos y filtros aprobados. |
| #99-CA02 | Los resultados corresponden a los criterios introducidos. |
| #99-CA03 | Sin coincidencias → mensaje claro y permite modificar criterios. |
| #99-CA04 | Los resultados permiten acceder al perfil de la clínica. |
| #99-CA05 | Entradas inválidas sin errores no controlados ni información interna. |
| #25-A | Perfil: nombre, ubicación, contacto, horario de atención y servicios registrados (y profesionales, según la descripción). |
| #25-B | Dato no registrado → "No disponible" u omitido; nunca datos inventados ni campos técnicos vacíos. |
| #25-C | Si la clínica permite agendar → opción para iniciar el agendamiento. |
| #25-D / #101-CA04 | Clínica inexistente o no disponible → mensaje informativo y opción de regresar, sin errores internos. |
| #101-CA01..03 | Vista accesible; datos de la clínica seleccionada; el resultado abre la clínica correcta. |

## Global Constraints

- Mantener las capas: entidades en `VetPlatform.Domain`, DTO/interfaces en `VetPlatform.Application`, EF y servicios en `VetPlatform.Infrastructure`, controladores/vistas en `VetPlatform.API`.
- Textos de UI en español; horas en Costa Rica (UTC-6), igual que `Details.cshtml`.
- Todo POST lleva `[ValidateAntiForgeryToken]` y `[Bind(...)]` explícito.
- Sin dependencias NuGet nuevas.
- Migración nueva nombrada `ClinicProfile`; no debe romper datos existentes en Somee (columnas nuevas nullable o con default).
- Toda tarea entrega pruebas xUnit (memoria del proyecto: siempre pruebas).
- Mobile-first: estilos base para una columna; `@media (min-width: 768px)` para la grilla. Reusar clases existentes (`card`, `grid`, `form-group`, `empty-state`, `summary-fields`, `action-row`).

## Review Focus

1. `q` muy largo (5 000 caracteres) o con `%`, `_`, `<script>` → 200, sin excepción, sin reflejar HTML sin codificar; `q` se recorta a 100 caracteres. Prueba en Task 3.
2. `service=999` (valor fuera del enum) o `page=-1` / `page=abc` → se ignora el filtro inválido / se usa la página 1, con 200. Prueba en Task 3.
3. Búsqueda con tildes y mayúsculas distintas ("CLINICA" encuentra "Clínica") en SQLite y SQL Server. Prueba en Task 2.
4. Dueño abre `/Clinics/{id}` de una clínica suspendida o un GUID inexistente → 404 con la vista amigable y enlace "Volver a clínicas", no la página en blanco actual. Prueba en Task 4.
5. Un ClinicAdmin de la clínica A envía el POST de perfil de la clínica B (cambiando el id en la URL) → 403 y nada se guarda. Prueba en Task 5.

---

## Archivos

| Archivo | Acción | Responsabilidad |
| --- | --- | --- |
| `src/VetPlatform.Domain/Enums/VetServiceType.cs` | Crear | Catálogo cerrado de servicios |
| `src/VetPlatform.Domain/Entities/Organizations/ClinicOpeningHours.cs` | Crear | Un tramo de horario por día |
| `src/VetPlatform.Domain/Entities/Organizations/ClinicServiceOffering.cs` | Crear | Servicio que ofrece una clínica |
| `src/VetPlatform.Domain/Entities/Organizations/Clinic.cs` | Modificar | `Email`, `SearchText`, colecciones |
| `src/VetPlatform.Application/Common/TextNormalizer.cs` | Crear | Minúsculas + quitar tildes |
| `src/VetPlatform.Infrastructure/Data/Configurations/ClinicConfiguration.cs` | Crear | Claves, índices y longitudes |
| `src/VetPlatform.Infrastructure/Data/Migrations/*_ClinicProfile.cs` | Generar | Migración + relleno de `SearchText` |
| `src/VetPlatform.Application/Features/Organizations/IClinicDirectoryService.cs` | Modificar | Búsqueda paginada + perfil + edición |
| `src/VetPlatform.Infrastructure/Services/ClinicDirectoryService.cs` | Modificar | Implementación |
| `src/VetPlatform.Infrastructure/Services/ClinicService.cs` | Modificar | Llenar `SearchText` al crear |
| `src/VetPlatform.API/Controllers/ClinicDirectoryController.cs` | Modificar | Index con filtros, Details, Edit perfil |
| `src/VetPlatform.API/ViewModels/ClinicSearchViewModel.cs` | Crear | Filtros + resultados paginados |
| `src/VetPlatform.API/ViewModels/ClinicProfileFormViewModel.cs` | Crear | Formulario de edición |
| `src/VetPlatform.API/ViewModels/ClinicPageViewModel.cs` | Modificar | Usa `ClinicProfileDto` |
| `src/VetPlatform.API/Views/ClinicDirectory/Index.cshtml` | Modificar | Filtros, resultados, estado vacío, paginación |
| `src/VetPlatform.API/Views/ClinicDirectory/Details.cshtml` | Modificar | Horario, servicios, profesionales |
| `src/VetPlatform.API/Views/ClinicDirectory/NotAvailable.cshtml` | Crear | Perfil no disponible |
| `src/VetPlatform.API/Views/ClinicDirectory/EditProfile.cshtml` | Crear | Edición del perfil |
| `src/VetPlatform.API/wwwroot/css/site.css` | Modificar | Estilos mobile-first del directorio |
| `tests/VetPlatform.Application.Tests/F106ClinicDirectoryServiceTests.cs` | Crear | Pruebas de servicio |
| `tests/VetPlatform.Web.Tests/F106ClinicDirectoryWebTests.cs` | Crear | Pruebas MVC |
| `docs/F106-CLINICAS.md` | Crear | CA → pruebas, como `docs/F41-EXPEDIENTE.md` |

---

### Task 1: Modelo de datos y migración (estructuras de datos)

**Files:** Domain (enum, 2 entidades, `Clinic.cs`), `TextNormalizer.cs`, `ClinicConfiguration.cs`, `AppDbContext.cs` (2 `DbSet`), migración, `ClinicService.cs`. Test: `F106ClinicDirectoryServiceTests.cs`.

**Interfaces — Produces:**
- `enum VetServiceType { Consulta = 1, Vacunacion = 2, Cirugia = 3, Emergencias = 4, Laboratorio = 5, Imagenologia = 6, Odontologia = 7, Estetica = 8, Hospitalizacion = 9 }` (valores explícitos: se guardan como int).
- `class ClinicOpeningHours : BaseEntity { Guid ClinicId; DayOfWeek Day; TimeOnly Opens; TimeOnly Closes; }`
- `class ClinicServiceOffering { Guid ClinicId; VetServiceType Service; }` (sin `BaseEntity`: la PK es compuesta).
- `Clinic`: `string? Email` (máx. 256), `string SearchText` (máx. 400, default `""`), `ICollection<ClinicOpeningHours> OpeningHours`, `ICollection<ClinicServiceOffering> Services`.
- `static class TextNormalizer { static string Normalize(string? s); }`: `FormD`, quitar `NonSpacingMark`, `ToLowerInvariant`, recortar y colapsar espacios.
- `Clinic.RefreshSearchText()` → `SearchText = TextNormalizer.Normalize(Name + " " + Address)`.

**Decisiones de estructura:**
- `ClinicServiceOfferings`: PK `(ClinicId, Service)` → un servicio no se repite, y el índice sirve para `EXISTS` del filtro. Índice extra `(Service, ClinicId)` para "clínicas que ofrecen X".
- `ClinicOpeningHours`: índice único `(ClinicId, Day)` → como máximo 7 filas por clínica, un tramo por día (alcance mínimo; los horarios partidos quedan fuera, en una línea de la doc).
- `SearchText` con índice: la búsqueda queda como `SearchText.Contains(normalizado)` y se comporta igual en SQLite y en SQL Server, sin depender de la collation.
- Relleno de `SearchText`: la migración corre `UPDATE Clinics SET SearchText = LOWER(Name + ' ' + Address)`, y además un arranque idempotente en `ClinicService` normaliza las filas que tengan tildes (`shortcut:` documentado).

- [ ] **Step 1: Prueba que falla** — `TextNormalizer_quita_tildes_y_mayusculas`: `Assert.Equal("clinica san jose", TextNormalizer.Normalize("  Clínica  SAN José "))`; `CreateClinic_llena_SearchText`: después de `CreateClinicAsync(new("Clínica Ñandú", admin, "Heredia", "555"))`, `db.Clinics.Single().SearchText == "clinica nandu heredia"`; `Servicio_duplicado_rechazado_por_la_PK`: agregar dos `ClinicServiceOffering` iguales → `DbUpdateException`.
- [ ] **Step 2:** `dotnet test --filter F106` → FAIL (no compila).
- [ ] **Step 3:** Implementar entidades, configuración y `RefreshSearchText()`, llamado en `ClinicService.CreateClinicAsync`.
- [ ] **Step 4:** `dotnet ef migrations add ClinicProfile -p src/VetPlatform.Infrastructure -s src/VetPlatform.API` (con la cadena LocalDB por variable de entorno, ver memoria) y agregar el `UPDATE` de relleno en `Up`.
- [ ] **Step 5:** `dotnet test --filter F106` → PASS; `DatabaseIntegrationTests` → PASS.
- [ ] **Step 6:** Commit `F106 (AB#106): modelo de horario, servicios y búsqueda normalizada de clínicas`.

### Task 2: Servicio de búsqueda y perfil (#99-CA01/02, #25-A/B/C)

**Files:** `IClinicDirectoryService.cs`, `ClinicDirectoryService.cs`. Test: `F106ClinicDirectoryServiceTests.cs`.

**Interfaces — Consumes:** Task 1. **Produces:**
- `record ClinicSearchQuery(string? Text, VetServiceType? Service, bool WithAvailability, int Page = 1)`; `const int PageSize = 12`; `const int MaxTextLength = 100`.
- `record ClinicSearchItemDto(Guid Id, string Name, string Address, string Phone, IReadOnlyList<VetServiceType> Services, bool HasAvailability, bool CanManageAppointments)`.
- `record OpeningHoursDto(DayOfWeek Day, TimeOnly Opens, TimeOnly Closes)`.
- `record ClinicProfileDto(ClinicDirectoryDto Clinic, string? Email, IReadOnlyList<OpeningHoursDto> Hours, IReadOnlyList<VetServiceType> Services, IReadOnlyList<ClinicVeterinarianDto> Professionals, bool CanBook, bool CanEditProfile)`.
- `Task<Result<PagedResult<ClinicSearchItemDto>>> SearchAsync(ClinicSearchQuery query, CancellationToken ct = default)`.
- `Task<Result<ClinicProfileDto>> GetProfileAsync(Guid id, CancellationToken ct = default)`.
- `GetClinicsAsync` se deja como está (lo usan otras pantallas).

**Reglas:**
- Parte de `VisibleAsync` (el dueño ve solo clínicas activas; el personal, las suyas). Así se mantiene la regla de visibilidad que ya prueba `BacklogCompletionTests`.
- El texto se recorta a `MaxTextLength` y se normaliza; vacío → sin filtro. Un `Page < 1` se toma como 1. Un `Service` fuera de `Enum.IsDefined` se ignora.
- `WithAvailability` = `db.AvailabilitySlots.Any(s => s.ClinicId == c.Id && !s.IsBooked && s.StartTime > now)`, donde `now = TimeProvider.GetUtcNow()` (se inyecta `TimeProvider` como ya hace el resto; las pruebas usan `TestClock`).
- Orden por `Name`, luego `Id` (paginación estable). `Count` + `Skip/Take` en SQL.
- `Professionals` = misma consulta que `GetVeterinariansAsync`, pero visible para cualquiera que vea la clínica (solo `Id` y `FullName`; nunca correo ni cédula).
- `CanBook` = el usuario es `PetOwner` y la clínica está `Active`. `CanEditProfile` = el mismo cálculo que `CanPublishSlots`.
- `Hours` ordenadas lunes → domingo (`(int)Day + 6) % 7`).

- [ ] **Step 1: Pruebas que fallan:**
  - `CA01_CA02_filtra_por_texto_sin_tildes`: con las clínicas "Clínica Norte" (Heredia) y "Vet Sur" (Cartago), `Text="CLINICA"` → solo "Clínica Norte"; `Text="cartago"` → solo "Vet Sur".
  - `CA01_CA02_filtra_por_servicio`: solo la clínica con `Cirugia` aparece con `Service=Cirugia`.
  - `CA01_filtra_con_horarios_disponibles`: una clínica con un horario libre futuro, otra con uno reservado y otra con uno pasado → solo la primera.
  - `Combina_filtros_con_AND`.
  - `Pagina_de_12_estable`: 13 clínicas → página 1 con 12, página 2 con 1, `TotalCount == 13`, sin repetidos.
  - `CA05_texto_largo_y_pagina_invalida_no_fallan`: `Text = new string('a', 5000)`, `Page = -3` → `Success`, `Page == 1`.
  - `Dueno_no_ve_clinicas_suspendidas_en_busqueda`.
  - `Perfil_completo_trae_horario_servicios_y_profesionales`: los profesionales excluyen al veterinario suspendido y al que ya salió (`LeftAt`).
  - `Perfil_incompleto_devuelve_listas_vacias_y_email_null`.
  - `Perfil_CanBook_solo_para_dueno_y_clinica_activa`.
  - `Perfil_de_clinica_inexistente_o_suspendida_es_NotFound`.
- [ ] **Step 2:** `dotnet test --filter F106ClinicDirectoryService` → FAIL.
- [ ] **Step 3:** Implementar `SearchAsync` y `GetProfileAsync`.
- [ ] **Step 4:** `dotnet test` (completo) → PASS.
- [ ] **Step 5:** Commit `F106 (AB#99, AB#101): búsqueda paginada con filtros y perfil de clínica`.

### Task 3: Pantalla de búsqueda mobile-first (#99-CA01..05)

**Files:** `ClinicDirectoryController.Index`, `ClinicSearchViewModel.cs`, `Views/ClinicDirectory/Index.cshtml`, `site.css`. Test: `F106ClinicDirectoryWebTests.cs`.

**Interfaces — Consumes:** `SearchAsync`. **Produces:** `GET /Clinics?q=&service=&disponible=true&page=` (la ruta no cambia, así siguen pasando las pruebas de `ConnectedWorkflowTests`, que usan `/Clinics?q=clinica`).

- Firma: `Index([FromQuery] string? q, [FromQuery] VetServiceType? service, [FromQuery] bool disponible, [FromQuery] int page = 1, CancellationToken ct)`. Un valor de enum inválido falla el binding → `ModelState` se ignora y queda `service = null`. Se quita el filtro en memoria actual.
- Formulario `GET` (sin antiforgery, no cambia nada): `input type=search maxlength=100`, `select` de servicios con nombres en español (`Vacunación`, `Imagenología`…, con un helper `VetServiceType.ToDisplay()` en el ViewModel), casilla "Solo con horarios disponibles", botones "Buscar" y "Limpiar filtros".
- Resultados como tarjetas: nombre, ubicación, hasta 3 servicios como etiquetas, la insignia "Horarios disponibles" y un enlace "Ver perfil" (`asp-route-id`).
- Estado vacío: `role="status"`, el texto "No encontramos clínicas con esos criterios." y un enlace "Limpiar filtros". El formulario queda arriba con los valores conservados (CA03).
- Encabezado con aviso de resultados `aria-live="polite"`: "N clínicas encontradas".
- Paginación con `<nav aria-label="Paginación">` y enlaces Anterior/Siguiente que conservan los filtros (`asp-all-route-data`).
- CSS: `.clinic-filters` en una columna; desde 768px, una grilla de 3 columnas. `.clinic-results` en 1 → 2 → 3 columnas (768px / 1100px). `.tag` para los servicios. Objetivos táctiles ≥ 44px.

- [ ] **Step 1: Pruebas web que fallan:**
  - `CA01_busqueda_por_servicio_muestra_solo_coincidencias`.
  - `CA03_sin_coincidencias_muestra_mensaje_y_conserva_filtros`: el HTML contiene "No encontramos clínicas" y `value="zzz"`.
  - `CA04_resultado_enlaza_al_perfil_correcto`: el HTML contiene `href="/Clinics/{id}"` de la clínica buscada y no el de otra.
  - `CA05_entradas_invalidas_responden_200_sin_detalles`: `q=<script>alert(1)</script>` + `service=999` + `page=abc` → 200, el HTML no contiene `<script>alert` y tampoco contiene "Exception" ni "at VetPlatform".
  - `Anonimo_es_redirigido_al_login`.
- [ ] **Step 2:** `dotnet test --filter F106ClinicDirectoryWeb` → FAIL.
- [ ] **Step 3:** Implementar el controlador, el ViewModel, la vista y el CSS.
- [ ] **Step 4:** `dotnet test` → PASS. Revisión manual a 360px y a 1280px con la skill `run` y capturas.
- [ ] **Step 5:** Commit `F106 (AB#21, AB#99): pantalla de búsqueda de clínicas con filtros`.

### Task 4: Perfil de la clínica y estado "no disponible" (#25-A..D, #101-CA01..04)

**Files:** `ClinicDirectoryController.Details`, `ClinicPageViewModel.cs`, `Details.cshtml`, `NotAvailable.cshtml`, `site.css`. Test: `F106ClinicDirectoryWebTests.cs`.

**Interfaces — Consumes:** `GetProfileAsync`. `ClinicPageViewModel` agrega `ClinicProfileDto Profile` y se mantiene `Clinic` (= `Profile.Clinic`), para que `Publish` siga funcionando sin cambios.

- `Details`: si `GetProfileAsync` no tiene éxito → `Response.StatusCode = 404; return View("NotAvailable");`. El mensaje es "Esta clínica no existe o no está disponible en este momento." con un botón "Volver a clínicas" y un enlace `history.back()` como mejora progresiva. Nunca se muestran el id ni el error del servicio. El mismo trato se da a `Publish` cuando la clínica no existe.
- Secciones del perfil, en este orden (móvil, una columna): encabezado (nombre + botón "Agendar cita" si `CanBook`, que reutiliza el enlace actual a `Appointments/Index?clinicId=`), Contacto (`dl`: dirección, teléfono, correo como `mailto:`), Horario de atención (tabla de 7 días; si un día no está, "Cerrado"; si no hay ninguna fila, el párrafo "Horario no disponible"), Servicios (lista de etiquetas o "Servicios no disponibles"), Profesionales (lista de nombres u omitir la sección), Próximos horarios libres (sección existente).
- Desde 900px: dos columnas (Contacto + Horario | Servicios + Profesionales).
- `#25-B`: no se muestra ningún `dt` con un valor vacío, ni el estado técnico ("Active") al dueño. El estado se muestra solo si `CanManageAppointments`.

- [ ] **Step 1: Pruebas web que fallan:**
  - `TC01_perfil_completo_muestra_datos_de_esa_clinica`: nombre, dirección, correo, "Lunes 08:00–17:00", "Vacunación", el nombre del veterinario y un enlace `Agendar cita` a `/Appointments?clinicId={id}`.
  - `TC02_desde_busqueda_abre_la_clinica_seleccionada`: GET a la búsqueda, extraer el `href` del primer resultado, GET a ese href → contiene ese nombre y no el de la otra clínica.
  - `B_perfil_incompleto_dice_no_disponible_sin_campos_vacios`: contiene "Horario no disponible" y no contiene `<dd></dd>`.
  - `C_veterinario_no_ve_boton_agendar`.
  - `TC03_clinica_inexistente_404_con_mensaje_y_volver`: `/Clinics/{Guid.NewGuid()}` → 404, contiene "no está disponible" y `href="/Clinics"`.
  - `TC03_clinica_suspendida_para_dueno_404_amigable`.
- [ ] **Step 2:** FAIL. **Step 3:** Implementar. **Step 4:** `dotnet test` → PASS, revisión visual a 360px y a 1280px.
- [ ] **Step 5:** Commit `F106 (AB#25, AB#101): perfil de clínica con horario, servicios y profesionales`.

### Task 5: Edición del perfil por la clínica (para que existan datos que mostrar)

Sin esta pantalla, el horario y los servicios quedarían vacíos en todas las clínicas y #25-A no se podría demostrar.

**Files:** `IClinicDirectoryService.cs`, `ClinicDirectoryService.cs`, `ClinicDirectoryController` (`GET/POST /Clinics/{id}/profile`), `ClinicProfileFormViewModel.cs`, `EditProfile.cshtml`. Test: ambos archivos F106.

**Interfaces — Produces:**
- `record UpdateClinicProfileCommand(Guid ClinicId, string? Email, string Phone, string Address, IReadOnlyList<OpeningHoursDto> Hours, IReadOnlyList<VetServiceType> Services)`.
- `Task<Result<bool>> UpdateProfileAsync(UpdateClinicProfileCommand cmd, CancellationToken ct = default)`.

**Seguridad y validación (en el servicio, no solo en la vista):**
- Autorización: `GetClinicAsync(id).Value.CanPublishSlots` (PlatformAdmin, representante o ClinicAdmin de esa clínica); si no → `Forbidden`. El `ClinicId` se toma de la ruta, nunca del cuerpo.
- `Email` opcional, se valida con `MailAddress` y máx. 256; `Phone` máx. 30 con `^[0-9 +()-]{7,30}$`; `Address` máx. 200.
- Horario: `Opens < Closes`; un día solo aparece una vez; los días repetidos → `Validation`. Servicios: `Distinct()` + `Enum.IsDefined`.
- Se reemplazan las colecciones (borrar e insertar) dentro de una sola `SaveChangesAsync`; se llama a `RefreshSearchText()`.
- Auditoría con `IAuditService.LogAsync(actor, AuditAction.Update, "Clinic", id, ...)`, igual que `ClinicalService`: Allowed al guardar y Denied en Forbidden, sin datos personales en el contexto.
- Vista: 7 filas (día, casilla "Abierto", `input type=time` apertura y cierre), casillas de servicios en una grilla de 1 → 3 columnas, `[Bind("Email,Phone,Address,Days,Services")]` y antiforgery. El botón "Editar perfil" solo se muestra si `CanEditProfile`.

- [ ] **Step 1: Pruebas que fallan:**
  - `Admin_de_la_clinica_actualiza_horario_y_servicios`: después de guardar, `GetProfileAsync` refleja los cambios.
  - `Admin_de_otra_clinica_recibe_Forbidden_y_no_cambia_nada` (Review Focus 5).
  - `Dueno_y_veterinario_reciben_Forbidden`.
  - `Horario_con_cierre_antes_de_apertura_es_Validation`.
  - `Servicio_fuera_del_catalogo_es_Validation`.
  - `Email_invalido_es_Validation`.
  - Web: `POST_sin_antiforgery_es_400`.
  - Web: `POST_a_clinica_ajena_es_403`.
  - Web: `GET_profile_de_dueno_es_403`.
- [ ] **Step 2:** FAIL. **Step 3:** Implementar. **Step 4:** `dotnet test` → PASS.
- [ ] **Step 5:** Commit `F106 (AB#25): edición del perfil de clínica por su administración`.

### Task 6: Documentación y cierre

**Files:** `docs/F106-CLINICAS.md` (tabla CA → pruebas, decisiones y límites, con el formato de `docs/F41-EXPEDIENTE.md`), `docs/IMPLEMENTACION-BACKLOG.md` (filas #21 y #25), `README.md` (una línea).

- [ ] **Step 1:** Escribir el doc. Límites que incluye: un tramo de horario por día; sin geolocalización ("cercanos" = texto de ubicación); las tiendas quedan fuera por decisión del 2026-12-03.
- [ ] **Step 2:** `dotnet test` completo → PASS. Pegar el resumen en el doc.
- [ ] **Step 3:** Commit `F106 (AB#106): documentación de criterios y pruebas`. Abrir un PR desde la rama `FEATURE106` hacia `main`.
