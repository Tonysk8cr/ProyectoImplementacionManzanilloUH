# Feature #41 Creación y registro del expediente — PBI #109 (tasks #43, #44, #45)

Rama: `FEATURE41`. Épica #40 (Expediente Veterinario Único). Consolida la feature #42 (removida): cada mascota pertenece a un único dueño y un dueño puede tener varias mascotas.

## Punto de partida

El dueño ya podía registrar su mascota (PBI-02), y el sistema creaba en ese momento su `ClinicalRecord`. Faltaba que el **personal veterinario** pudiera registrar el expediente de una mascota nueva y asociarlo a un dueño.

## Task #43 — Modelo de datos

No hace falta una migración nueva. El modelo ya cumple el PBI:

| Tabla | Regla | Cómo se garantiza |
| --- | --- | --- |
| `Pets` | Pertenece a un único dueño (`OwnerId` obligatorio) | Columna `NOT NULL` + índice `IX_Pets_OwnerId` |
| `ClinicalRecords` | Un solo expediente por mascota | Índice único `IX_ClinicalRecords_PetId` |
| `AttendingVetRelationships` | Un solo regente activo por mascota | Índice único filtrado `IX_AttendingVetRelationships_PetId WHERE IsActive = 1` |
| `OwnerProfiles` | Cédula única por dueño | Índice único filtrado `IdentificationNumber` |

Qué cuenta como misma mascota (T45): mismo dueño, nombre y especie, sin distinguir mayúsculas y sin espacios al inicio o al final. La regla se valida en el servicio (`IPetRepository.ExistsForOwnerAsync`), no con un índice, porque un índice nuevo podría fallar en Somee si ya hay datos repetidos.

## Task #44 — Formulario de alta

`/Pets/NewRecord`: enlace **Nuevo expediente** en el menú y botón en **Mis pacientes**.

- Diseño mobile-first: una sola columna dentro de `form-card`, con campos al 100 % del ancho, secciones Dueño y Mascota (`fieldset`/`legend`) y casilla de 1.25 rem que se ajusta bien en pantallas angostas. En escritorio, la tarjeta se centra con un máximo de 500 px.
- Los campos de la mascota están en el parcial `Views/Pets/_PetFields.cshtml`, que comparten el alta del dueño y la del veterinario, con las mismas reglas de validación.
- Para encontrar al dueño, el veterinario ingresa su cédula o su correo. El dueño debe tener una cuenta registrada con el rol `PetOwner` y no estar suspendido.
- El veterinario confirma que el dueño está presente y autoriza el acceso. Así se mantiene el modelo de consentimiento de la regencia (`PetVet`).

## Task #45 — Validación de duplicados

Si ya existe la misma mascota, el sistema responde **409** con el mensaje: "Ya existe un expediente para esta mascota". La regla aplica en los dos caminos de alta: el del veterinario y el del dueño.

## Criterios de aceptación → pruebas

| CA | Regla | Pruebas |
| --- | --- | --- |
| CA01 | Una mascota nueva tiene un único expediente | `F41ExpedienteServiceTests.CA01_CA02_crea_mascota_y_un_unico_expediente_asociado_al_dueno_por_cedula`; web `Veterinario_registra_expediente_y_ve_el_detalle_y_su_paciente` |
| CA02 | No se guarda sin un dueño válido | `CA02_no_se_guarda_si_el_dueno_no_existe_o_no_es_tutor`, `CA02_no_se_asocia_a_un_dueno_suspendido`, `El_dueno_tambien_se_encuentra_por_correo_sin_importar_mayusculas` |
| CA03 | Nombre, especie y dueño son obligatorios | `CA03_rechaza_si_falta_dueno_nombre_o_especie` (4 casos); web `Duplicado_y_datos_faltantes_se_rechazan_con_mensaje` |
| CA04 | No hay un segundo expediente para la misma mascota | `CA04_T45_no_permite_un_segundo_expediente_para_la_misma_mascota`, `T45_mismo_nombre_con_otra_especie_u_otro_dueno_no_es_duplicado`, `T45_el_alta_del_tutor_tambien_rechaza_duplicados` |
| CA05 | Solo el veterinario autorizado | `CA05_un_tutor_no_puede_crear_expedientes_y_queda_auditado`, `CA05_veterinario_sin_clinica_activa_no_esta_autorizado`, `CA05_veterinario_no_verificado_o_suspendido_no_esta_autorizado`; web `Solo_el_veterinario_autorizado_accede_y_el_formulario_exige_antiforgery` |

## Seguridad

- **Autorización en dos capas:** `[Authorize(Roles = AttendingVet)]` en el controlador. Además, el servicio comprueba en la base que el veterinario esté verificado, no esté suspendido y sea integrante vigente de una clínica activa.
- **Antiforgery** en el POST. El `OwnerId` nunca llega desde el formulario: lo resuelve el servidor.
- **Auditoría:** se registran el alta (`ClinicalRecord`/`Create`, con el dueño en el contexto), los accesos denegados y las búsquedas de dueño fallidas (`OwnerLookup`/`AccessDenied`). En la auditoría no se guarda la cédula ni el correo consultado.
- **Control del dueño:** el dueño recibe una notificación y puede revocar la regencia desde `/PetVet`.
- **Límite conocido:** dos envíos idénticos y simultáneos podrían saltarse la validación de duplicados (está marcado como `shortcut:` en `ClinicalService`). Si llega a ocurrir, la solución es un índice único filtrado `(OwnerId, Name, Species)`.
