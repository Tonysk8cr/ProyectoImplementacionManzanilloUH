# Validación T06–T10

Rama: SebasV. Criterios tomados de las tareas 92–96 compartidas por el equipo.
Esta evidencia corresponde a código y pruebas automatizadas; no sustituye la aceptación del QA ni implica cambiar estados en el tablero. No se abrió navegador.

## T06 — Historial y expediente

| Criterio | Evidencia automatizada |
| --- | --- |
| CA01: consultas de la mascota seleccionada | `ClinicalHistoryTests.History_only_contains_consultations_of_the_requested_patient`; `ClinicalHistoryWebTests.Switching_patient_does_not_keep_previous_history` |
| CA02: fecha y detalle de atención | `ClinicalHistoryWebTests.History_shows_dates_most_recent_first_with_detail_links_and_patient_identity`; `Consultation_detail_shows_full_information_and_patient` |
| CA03: estado vacío | `ClinicalHistoryWebTests.Patient_without_consultations_shows_empty_history` |
| CA04: acceso autorizado | `ClinicalHistoryWebTests.Vet_without_relationship_cannot_see_history_or_detail` |

## T07 — Agendamiento

| Criterio | Evidencia automatizada |
| --- | --- |
| CA01: mascota, clínica y horario correctos | `ConnectedWorkflowTests` recorre clínica, publicación de horarios y reserva; `SchedulingServiceTests.Owner_books_available_slot` |
| CA02: confirmación y consulta posterior | `Pbi16AppointmentTests.Owner_selects_pet_and_local_slot_then_receives_persisted_confirmation` |
| CA03: disponibilidad válida | `SchedulingServiceTests.Second_booking_of_same_slot_is_rejected_at_confirmation`; `Pbi16AppointmentTests.Occupied_slot_is_hidden_and_stale_confirmation_does_not_duplicate_booking` |
| CA04: mascota autorizada | `SchedulingServiceTests.Cannot_book_for_someone_elses_pet`; `Pbi16AppointmentTests.Foreign_pet_invalid_slot_and_missing_antiforgery_are_rejected` |

Los horarios reales deben ser publicados por personal autorizado. No se crean turnos ficticios en Somee para aparentar disponibilidad.

## T08 — Agenda de clínica

| Criterio | Evidencia automatizada |
| --- | --- |
| CA01: clínica autorizada | `ClinicAppointmentServiceTests.Active_member_can_filter_by_local_date_and_state_and_read_details` |
| CA02: datos de cada cita | `ClinicAppointmentsWebTests` valida listado y detalle; consultas del servicio recuperan mascota, horario y estado |
| CA03: altas, cancelaciones y reprogramaciones | `ConnectedWorkflowTests`; `ClinicAppointmentServiceTests.Valid_transition_persists_refreshes_list_and_detail_and_suppresses_reminder`; `BacklogCompletionTests.Reschedule_is_atomic_updates_reminders_and_rejects_other_owners` |
| CA04: impedir otra clínica | `ClinicAppointmentServiceTests.Owner_and_staff_from_another_clinic_cannot_read_or_change_appointments` |

## T09 — Recordatorios

Definición confirmada por el usuario: dentro de la aplicación, anticipación de 24 horas, revisión cada 30 segundos y máximo de 5 intentos. No se envían correos. Si la cita se crea dentro de esa ventana, es elegible en la siguiente revisión; los eventos vencidos se descartan. Tras agotar intentos queda en estado `Failed`, sin nuevos intentos automáticos.

| Criterio | Evidencia automatizada |
| --- | --- |
| CA01: elegibilidad y anticipación | `ReminderServiceTests.Appointment_reminder_is_sent_24_hours_before_and_only_once`; `Failed_reminder_stops_after_five_attempts` |
| CA02: datos y destinatario | reserva vincula propietario, mascota, motivo y fecha en `ReminderService.Create`; `ReminderUiTests` comprueba acceso a los recordatorios propios |
| CA03: cancelar pendientes | `ReminderServiceTests.Cancelled_appointment_does_not_send_reminder`; `Dispatch_rechecks_appointment_status_even_if_cancelled_elsewhere`; `Cancellation_during_dispatch_is_not_overwritten` |
| CA04: descartar horario anterior | `BacklogCompletionTests.Reschedule_is_atomic_updates_reminders_and_rejects_other_owners`; `ReminderServiceTests.Dispatch_suppresses_reminder_with_previous_appointment_time` |

Corrección: el despachador verifica propietario y hora del turno actual, y persiste el resultado mediante actualización condicional por estado y contador de intentos. Así no sobrescribe una cancelación concurrente. La lectura del lote no usa seguimiento de EF, evitando reutilizar estados antiguos al reintentar. Esto protege la entrega dentro de la aplicación; un futuro proveedor externo requeriría su propia estrategia de entrega e idempotencia.

## T10 — Consultas y adendas

| Criterio | Evidencia automatizada |
| --- | --- |
| CA01: consulta vinculada e historial | `ClinicalServiceTests.Attending_vet_registers_consultation_and_owner_is_notified`; `ClinicalHistoryTests.History_only_contains_consultations_of_the_requested_patient` |
| CA02: incompletas no se guardan | `ClinicalServiceTests.Incomplete_consultation_does_not_persist_or_notify` |
| CA03: adenda conserva original | `ClinicalServiceTests.Addendum_is_appended_and_original_consultation_is_unchanged`; `Modifying_a_confirmed_consultation_is_blocked_at_persistence_level` |
| CA04: permisos de escritura | `ClinicalServiceTests.Vet_without_relationship_is_denied_and_denial_is_audited`; `Revoked_regente_loses_write_access_and_only_one_active_regente_exists`; protección común de registro y adendas mediante `ClinicalAccessGuard` |

## Alcance de verificación

Las pruebas web ejecutan solicitudes HTTP reales sobre el servidor de pruebas y validan cookies, formularios y permisos. Las pruebas de servicios usan SQLite; el conjunto de recordatorios también se ejecuta sobre SQL Server LocalDB con bases aisladas que se eliminan al terminar. No se insertan datos de prueba en Somee. Esta corrección no requiere cambios de esquema.
