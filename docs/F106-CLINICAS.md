# Feature #106 Clínicas y servicios veterinarios — PBI #21 (task #99) y PBI #25 (task #101)

Rama: `FEATURE106`. Plan: `docs/superpowers/plans/2026-12-03-f106-clinicas-servicios.md`.

## Decisiones (2026-12-03)

- **Filtros aprobados (T13 los dejaba pendientes):** texto en nombre o ubicación, servicio ofrecido y "solo con horarios disponibles". Se combinan con AND.
- **Solo clínicas:** las tiendas del Marketplace no aparecen en esta búsqueda.
- **Tablas normalizadas** para el horario y los servicios. Los profesionales salen de `ClinicMembers`.

## Punto de partida

`/Clinics` y `/Clinics/{id}` ya existían, pero la búsqueda solo aceptaba texto libre y filtraba en memoria. El perfil mostraba dirección y teléfono, sin horario, servicios ni profesionales, y una clínica inexistente devolvía un 404 vacío.

## Modelo de datos (migración `ClinicProfile`)

| Tabla / columna | Regla | Cómo se garantiza |
| --- | --- | --- |
| `ClinicServiceOfferings (ClinicId, Service)` | Un servicio no se repite por clínica | PK compuesta; índice `(Service, ClinicId)` para "clínicas que ofrecen X" |
| `ClinicOpeningHours (ClinicId, Day, Opens, Closes)` | Un tramo por día, como máximo 7 filas | PK compuesta `(ClinicId, Day)` |
| `Clinics.Email` | Contacto opcional | `nvarchar(256)` nullable |
| `Clinics.SearchText` | Búsqueda sin tildes ni mayúsculas, igual en SQLite y SQL Server | Propiedad calculada (`TextNormalizer`) que EF guarda en cada alta o cambio; índice |

El catálogo de servicios es el enum `VetServiceType`, guardado como int. La migración rellena `SearchText` en las clínicas que ya existían.

**Somee (2026-12-03):** el historial solo tenía `InitialCreate`, pero `PetReminders`, `AppointmentReason` y `VaccinationRecords` ya estaban aplicadas en la estructura (se verificaron columnas, tabla, índices y FKs). Se registraron en `__EFMigrationsHistory` y luego se aplicó `ClinicProfile` con `dotnet ef database update`.

## Pantallas

- `/Clinics?q=&service=&disponible=true&page=`: filtros en una columna en el celular y en grilla desde 768 px; tarjetas en 1, 2 o 3 columnas; conteo de resultados con `aria-live`; estado vacío con "Limpiar filtros"; paginación de 12 que conserva los filtros.
- `/Clinics/{id}`: contacto (teléfono `tel:`, correo `mailto:`), horario de lunes a domingo ("Cerrado" en los días sin horario), servicios, profesionales y el botón "Agendar cita" para el dueño. Los datos que faltan se muestran como "No disponible", y el estado técnico solo lo ve el personal.
- `/Clinics/{id}/profile`: el administrador de la clínica edita el contacto, el horario y los servicios.
- Una clínica inexistente o no visible responde **404** con "Clínica no disponible" y el botón "Volver a clínicas", sin mostrar el id ni errores internos.

## Criterios de aceptación → pruebas

Servicio: `F106ClinicDirectoryServiceTests`. Web: `F106ClinicDirectoryWebTests`.

| CA | Pruebas |
| --- | --- |
| #99-CA01 filtros aprobados | `CA01_CA02_filtra_por_texto_sin_tildes_ni_mayusculas`, `CA01_CA02_filtra_por_servicio`, `CA01_filtra_con_horarios_disponibles_futuros_y_libres`, `Filtros_se_combinan`; web `CA01_CA02_busqueda_por_texto_y_servicio_muestra_solo_coincidencias` |
| #99-CA02 resultados correctos | las mismas, más `Dueno_no_ve_clinicas_suspendidas_en_la_busqueda` y `Paginacion_de_12_estable_sin_repetidos` |
| #99-CA03 sin coincidencias | web `CA03_sin_coincidencias_muestra_mensaje_y_conserva_filtros` |
| #99-CA04 / #101-CA03 abrir el perfil | web `CA04_TC02_resultado_abre_el_perfil_de_la_clinica_seleccionada` |
| #99-CA05 entradas inválidas | `CA05_texto_largo_comodines_y_pagina_invalida_no_fallan`; web `CA05_entradas_invalidas_responden_200_sin_detalles_internos` |
| #25 visualización / #101-CA01-02 | `Admin_de_la_clinica_actualiza_y_el_perfil_trae_horario_servicios_y_profesionales`; web `TC01_perfil_completo_muestra_contacto_horario_servicios_profesionales_y_agendar` |
| #25 información no disponible | `Perfil_incompleto_devuelve_listas_vacias_y_email_null`; web `B_perfil_incompleto_dice_no_disponible_sin_campos_vacios` |
| #25 acceso al agendamiento | `Veterinario_no_puede_agendar_desde_el_perfil`; web `C_veterinario_no_ve_el_boton_agendar` y TC01 (enlace `/Appointments?clinicId=`) |
| #25 perfil no disponible / #101-CA04 | `Perfil_inexistente_o_suspendido_es_NotFound_para_el_dueno`; web `TC03_clinica_inexistente_o_suspendida_404_con_mensaje_y_volver` |
| Edición (datos para el perfil) | `Segunda_edicion_reemplaza_horario_y_servicios`, `Datos_invalidos_son_Validation` (3 casos), `Dia_repetido_es_Validation`; web `Admin_edita_el_perfil_y_se_refleja_en_el_perfil_publico`, `Horario_invalido_se_rechaza_con_mensaje` |

La suite completa da 307 de 307 (180 de servicios y 127 web). La de servicios también pasa 180 de 180 contra SQL Server LocalDB con las migraciones reales (`VETPLATFORM_TEST_SQLSERVER`).

## Bugs encontrados → pruebas de regresión

| Bug (pruebas manuales 2026-12-03) | Prueba |
| --- | --- |
| "CLINICA jose" no encontraba "Clínica … San José" (búsqueda por frase) | `CA01_CA02_filtra_por_texto_sin_tildes_ni_mayusculas` (palabras en cualquier orden) |
| Intento de edición denegado sin auditar (`Forbid()` con cookie es un 302) | `Veterinario_que_intenta_editar_queda_auditado_como_Denied_y_nada_cambia` |
| Navbar amontonado en celular | `Navbar_tiene_boton_de_menu_accesible_y_grupo_de_cuenta`, `Css_navbar_es_mobile_first_con_menu_plegable`, `Js_menu_se_cierra_con_escape_y_al_pasar_a_escritorio`, `Layout_marca_js_para_la_mejora_progresiva` |
| Cabecera fija que ocupaba dos filas en escritorio | `Css_cabecera_fija_solo_en_celular` |
| Botón "Volver a clínicas" descentrado | `Css_boton_de_estado_vacio_centrado` |
| Clínicas que ya estaban en Somee sin `SearchText` | `Migracion_ClinicProfile_rellena_SearchText_de_clinicas_existentes` |
| Paginación y etiqueta de horarios (pruebas 2.11 y 2.6) | `Paginacion_conserva_filtros_y_no_repite`, `Etiqueta_horarios_disponibles_solo_en_clinicas_con_cupo` |
| Errores sin página propia | `ErrorPageWebTests` (404 real, códigos 500/503, código inválido, `/api` sin HTML) |

## Integración continua

`.github/workflows/tests.yml` corre en cada push y en cada PR a `main`:

- **Pruebas (SQLite):** compila la solución y corre toda la suite.
- **Pruebas + migraciones (SQL Server):** levanta SQL Server 2022 en un contenedor y corre la suite de servicios aplicando las migraciones reales, con el mismo SQL que se aplica en Somee.

Los resultados `.trx` quedan como artefactos de cada corrida.

## Seguridad

- **Autorización:** la búsqueda y el perfil requieren sesión. El dueño solo ve clínicas activas y el personal, las suyas (regla existente `VisibleAsync`). Solo PlatformAdmin, el representante o el ClinicAdmin de esa clínica editan el perfil; el servicio lo vuelve a comprobar y el `ClinicId` sale de la ruta. Pruebas: `Admin_de_otra_clinica_no_puede_editar_y_nada_cambia`, `Dueno_y_veterinario_no_pueden_editar` y web `Admin_de_otra_clinica_y_dueno_no_pueden_editar`.
- **Validación en el servicio:** correo con `MailAddress`, teléfono con lista de caracteres permitidos, dirección de 200 caracteres como máximo, `Opens < Closes`, un tramo por día y servicios dentro del catálogo.
- **Entradas de búsqueda:** el texto se recorta a 100 caracteres y se normaliza; EF lo parametriza (los `%` y `_` se buscan literalmente). Un servicio o una página inválidos se ignoran. Razor codifica toda la salida.
- **Antiforgery** y `[Bind]` explícito en el POST (`POST_sin_antiforgery_es_400`).
- **Privacidad:** los profesionales se muestran solo por nombre. La auditoría registra `Clinic`/`Update` (Allowed y Denied) sin datos personales.
- **Intentos denegados auditados:** con autenticación por cookie, `Forbid()` responde con un 302 que el `AuditMiddleware` no registra. Por eso el POST denegado pasa primero por el servicio, que deja el registro `Denied`. Prueba: `Veterinario_que_intenta_editar_queda_auditado_como_Denied_y_nada_cambia`. El fallo se detectó en las pruebas manuales del 2026-12-03.

## Límites conocidos

- Un tramo de horario por día (no admite horarios partidos).
- "Cercanos" se resuelve por el texto de la ubicación, sin geolocalización.
- El filtro "con horarios disponibles" compara fechas en memoria (marcado como `shortcut:` en `ClinicDirectoryService`), porque SQLite no traduce comparaciones de `DateTimeOffset`.

## Navbar y diseño responsive (todo el sitio)

- **Celular y tablet (< 992 px):** marca y botón "Menú" (`aria-expanded`, `aria-controls`). El menú se despliega en columna con objetivos de 44 px y se cierra con Escape devolviendo el foco. El encabezado queda fijo arriba.
- **Escritorio (≥ 992 px):** marca y cuenta (usuario y "Cerrar sesión") en la primera fila; los enlaces de navegación en una segunda fila.
- **Sin JavaScript** el menú queda visible (mejora progresiva mediante la clase `.js`).
- **Revisión en el navegador:** a 360 px no hubo desborde horizontal en ninguna de las páginas del dueño, del personal ni de las públicas. Las tablas anchas se desplazan dentro de `.appointment-table-wrap`. También se revisó a 768, 991, 1024, 1280 y 1440 px. Prueba: `Navbar_tiene_boton_de_menu_accesible_y_grupo_de_cuenta`.
