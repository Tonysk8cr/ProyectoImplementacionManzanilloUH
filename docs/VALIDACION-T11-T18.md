# T11, T12 y T16–T18 — alcance de Sebastián Vega

Asignaciones según `asignaciones-board-INFO117.md`, conforme a la indicación del usuario. Los responsables visibles en las capturas no cambian este alcance. Trabajo en SebasV. La aceptación final y el estado del tablero corresponden al equipo de QA.

## T11 (AB#97, PBI AB#33): recetas

El alcance incluye interfaz MVC, además de la API. Desde el detalle de una atención, el veterinario regente abre `/ClinicalCare/Prescription`, registra la receta y regresa al detalle, donde el propietario autorizado puede consultarla. Campos obligatorios: medicamento (200), dosis (100), vía (50), frecuencia (100) y duración entre 1 y 365 días. La receta queda vinculada a la consulta y, mediante el expediente, a la mascota; no se edita ni elimina. Las correcciones usan adendas en el servicio existente.

| Criterio | Evidencia |
| --- | --- |
| CA01, CA05: alcance y flujo de interfaz | `ConnectedWorkflowTests.Clinic_to_reservation_reschedule_clinical_record_and_revocation_are_connected`: emisión y lectura desde formularios reales |
| CA02: vinculación correcta | `ClinicalServiceTests.Prescription_requires_authorized_vet_and_supports_addenda`; validación de mascota/consulta en controlador |
| CA03: datos completos | validación de servicio y ViewModel; el flujo conectado envía una receta incompleta y comprueba que no fue guardada |
| CA04: permisos | servicio valida regencia; `Prescription_requires_authorized_vet_and_supports_addenda` rechaza otro veterinario |

## T12 (AB#98): historial auditable

Consulta MVC `/AuditHistory`, enlace «Auditoría» solo para PlatformAdmin. Filtros exactos por tipo e identificador del recurso; páginas de 50, orden estable por fecha e identificador y hora de Costa Rica. Muestra actor (identificador de usuario), fecha, acción, recurso y resultado. No muestra Context ni datos de credenciales. No ofrece edición o eliminación. API existente `/api/audit` conserva su autorización de administrador.

Conjunto de eventos del alcance validado:

| Área | Eventos y recurso |
| --- | --- |
| Sesión y cuentas | creación, login permitido/denegado para cuenta suspendida, logout, suspensión y verificación (`User`) |
| Expediente | alta y consulta de mascota/expediente; consultas, recetas, vacunas y adendas; denegaciones clínicas |
| Citas | cambios de estado, cancelación por propietario y reprogramación (`Appointment`) |
| Regencia | asignación (`AccessGranted`) y revocación (`Delete`) sobre `AttendingVetRelationship` |
| Auditoría | consulta del registro (`Read`, `AuditLog`) atribuida al administrador |

Los eventos contienen actor, hora UTC, acción, identificador de recurso, organización cuando corresponde y resultado. No se pasan contraseñas, hashes, cookies ni tokens desde el flujo de autenticación. El registro de auditoría no debe recibir contenido clínico; los formularios no envían cuerpos de solicitudes a la auditoría.

| Criterio | Evidencia |
| --- | --- |
| CA01: eventos documentados | tabla anterior; llamadas a `IAuditService` en los servicios |
| CA02, CA03: metadatos y consulta autorizada | `T12AuditTests.CA02_CA03_Metadata_is_queryable_only_by_admin_and_read_is_audited` |
| CA03, CA04: acceso web y exposición limitada | `T12AuditWebTests` valida filtros, hora local, ausencia de contexto/contraseña y rechazo al propietario |
| CA05: inmutabilidad | `T12AuditTests.CA05_Audit_cannot_be_modified_or_deleted`, para actualización y eliminación; `AuditLog` implementa `IImmutableRecord` |

## T16 (AB#102, PBI AB#27): cancelación

El propietario cancela desde «Mis citas». Una cita Booked pasa a Cancelled y libera el turno; Completed/NoShow se rechazan. Repetir una cancelación devuelve éxito sin repetir el cambio ni la auditoría. El personal usa la agenda autorizada y sus transiciones existentes.

| Criterio | Evidencia |
| --- | --- |
| CA01, CA02: estado y agenda | `ClinicAppointmentServiceTests.Valid_transition_persists_refreshes_list_and_detail_and_suppresses_reminder`; `Pbi16AppointmentTests.Saved_confirmation_reflects_cancellation_instead_of_claiming_the_booking_is_active` |
| CA03: recordatorios | `ReminderServiceTests.Cancelled_appointment_does_not_send_reminder`; `Cancellation_during_dispatch_is_not_overwritten` |
| CA04: autorización | `BacklogCompletionTests.Reschedule_is_atomic_updates_reminders_and_rejects_other_owners` |
| CA05: repetición sin efectos duplicados | `BacklogCompletionTests.T16_CA05_Repeated_cancellation_preserves_slot_notifications_and_single_audit` |

## T17 (AB#103, PBI AB#27): reprogramación

Se conserva la implementación de «Mis citas»: nueva hora futura libre en la misma clínica, manteniendo el identificador de cita, mascota y propietario. Se libera el turno anterior y reserva el nuevo dentro de una transacción, cambia el veterinario al del turno elegido, cancela mensajes pendientes del horario anterior y crea el nuevo recordatorio. Un conflicto no libera la reserva vigente. Solo el propietario puede hacerlo. Repetir el mismo turno vigente no crea nuevas notificaciones.

Evidencia: `BacklogCompletionTests.Reschedule_is_atomic_updates_reminders_and_rejects_other_owners`, `Occupied_reschedule_target_does_not_release_the_existing_reservation` y `ConnectedWorkflowTests`. No se recibió captura con criterios completos de T17; este apartado documenta el comportamiento comprobado, sin inventar criterios del tablero.

## T18 (AB#104, PBI AB#32): regente y acceso

En el modelo actual, «regente» es la relación activa por mascota de un usuario con rol AttendingVet (veterinario tratante). El propietario de esa mascota autoriza con consentimiento explícito y puede revocar. El veterinario debe estar verificado, activo y pertenecer a una clínica activa. La asignación permite leer ese expediente y registrar consultas, recetas, vacunas y adendas autorizadas. No da administración de clínica ni acceso a otras mascotas. El regente anterior pierde ese permiso al cambiar la relación. Un permiso de emergencia independiente mantiene sus propias reglas y vencimiento.

Asignación, revocación, notificaciones y auditoría ahora participan en la misma transacción. Si falla la auditoría, se revierte el cambio de permisos. No se modifica el contenido previo del expediente.

| Criterio | Evidencia |
| --- | --- |
| CA01: roles y responsables | definición anterior y pantalla `/PetVet?petId=...` |
| CA02, CA03: acceso limitado | `T18RegencyTransactionTests.CA02_CA03_CA04_CA05_Access_is_scoped_revocable_and_owner_controlled` |
| CA04: revocación efectiva | misma prueba con una solicitud nueva; `ClinicalServiceTests.Revoked_regente_loses_write_access_and_only_one_active_regente_exists` |
| CA05: impedir cambios sin permiso | misma prueba rechaza asignación y revocación por el veterinario |
| Consistencia ante fallos | `T18RegencyTransactionTests.Audit_failure_rolls_back_relationship_change_and_notification`, para asignación y revocación |

## Base de datos y límites

Se reutiliza el modelo existente en SQL Server/Somee: no hay migración ni cambio de esquema en esta entrega. Las pruebas usan SQLite o bases temporales aisladas en LocalDB; no crean citas ni expedientes de prueba en Somee. No se enviaron correos ni se abrió navegador. Pendiente aceptación visual y funcional por QA; T17 requiere contrastar también su texto íntegro de criterios cuando esté disponible.
