# Flujos conectados del backlog — 30/11/2026

Implementación en `SebasV`, basada en los dos documentos de revisión facilitados. Los criterios detallados de algunos PBIs no estaban incluidos; se cubrió el flujo funcional descrito sin modificar el tablero de Azure DevOps ni eliminar historias duplicadas.

## Ruta operativa

1. Un administrador de plataforma entra a **Clínicas → Registrar clínica** y asigna su representante. Puede registrar profesionales mediante **Registrar veterinario**, confirmando su verificación. Una cuenta de propietario no se convierte automáticamente en personal.
2. El administrador de esa clínica abre **Administrar veterinarios**, asigna profesionales verificados y publica un turno por cita, con inicio y fin en hora de Costa Rica. Los horarios pasados, solapados, de otra clínica o de profesionales no habilitados se rechazan.
3. El propietario busca clínicas por nombre o ubicación, consulta su perfil y selecciona **Agendar en esta clínica**. Elige mascota, día, motivo y un horario realmente libre.
4. En **Mis citas** consulta sus reservas, cancela o reprograma dentro de la misma clínica. La reprogramación conserva el identificador, libera el turno anterior, ocupa el nuevo y sustituye los recordatorios pendientes en una transacción.
5. En el expediente de su mascota, el dueño abre **Veterinario regente y acceso**. Solo con su consentimiento puede asignarse un veterinario verificado de una clínica activa. Cambiarlo o revocarlo retira el acceso anterior sin borrar el historial.
6. El regente accede a **Mis pacientes**, registra atenciones, recetas, adendas y vacunas. Cada operación vuelve a comprobar la relación y los permisos. Los propietarios consultan esos registros, pero no los escriben.
7. Los recordatorios de citas, cuidados y próximas dosis se consultan en **Recordatorios**. Por instrucción del usuario, el canal es la aplicación: no se incorporó envío de correos.

## Cobertura añadida

| Ítem | Pantallas o flujo implementado |
| --- | --- |
| #21 — búsqueda de servicios | `/Clinics`: texto (nombre o ubicación, sin tildes), servicio y "con horarios disponibles", paginada. Ver `docs/F106-CLINICAS.md`. |
| #25 — perfil de veterinaria | `/Clinics/{id}`: contacto, horario, servicios, profesionales y agendar; `/Clinics/{id}/profile` para editarlo. Ver `docs/F106-CLINICAS.md`. |
| #22 / #30 — citas y agenda | Agenda por clínica existente, administración de integrantes y publicación real de disponibilidad. |
| #27 — cancelar/reprogramar | `/MyAppointments`, cancelación y cambio de turno con protección de concurrencia. |
| #31 / #48 — registrar atención/actualizar expediente | `/ClinicalCare/Create`, registro web dentro del expediente y adendas sin sobrescribir la atención original. |
| #33 — recetas | `/ClinicalCare/Prescription`, receta vinculada a la consulta y paciente correcto. |
| #24 — vacunas | `/Vaccinations`, registro estructurado, lote, dosis, aplicación, próxima dosis y observaciones; historial de solo lectura para propietario. |
| #32 — compartir con nuevo regente | `/PetVet`, asignación y revocación del acceso por el propietario con autorización explícita. |
| QR de mascotas | SVG escaneable y descargable generado a partir del identificador único persistido; la imagen requiere permiso de lectura del expediente. |

## Somee y migraciones

- La aplicación conserva `UseSqlServer` y las credenciales fuera de Git.
- La migración `VaccinationRecords` crea `Vaccinations`, índices y claves foráneas hacia mascotas y veterinarios. Se valida en bases temporales administradas por EF.
- En Somee, administrado previamente mediante scripts, se aplicó `database/BacklogCompletion.sql` de forma aditiva. La comprobación posterior encontró todas las columnas del modelo.
- El script no inventa usuarios, citas, turnos ni registros clínicos. No mezcla el historial de EF con el esquema administrado manualmente.
- El diagnóstico real encontró una clínica, tres integrantes y cero horarios. Para reservar debe publicarse disponibilidad con una cuenta autorizada y fechas reales. Una lista vacía no equivale a un fallo de conexión.

## Verificación y límites

Se agregaron pruebas de servicios para reprogramación, aislamiento entre propietarios, asignación administrativa sin depender de claims organizacionales de la cookie, vacunas inmutables, recordatorios y bloqueo de veterinarios suspendidos. La prueba web conectada recorre desde la creación de la clínica hasta la atención, receta, vacuna, QR y revocación del regente. Esas pruebas usan datos ficticios en bases aisladas; Somee recibe únicamente los cambios de esquema autorizados.

No se abrió navegador durante esta implementación. La aceptación visual y los criterios completos de cada PBI siguen correspondiendo a QA. No se implementaron reportes, indicadores ni nuevas funcionalidades de Marketplace/Emergencias a partir de ítems huérfanos; requieren alcance explícito.

El objetivo de agendar en menos de dos minutos necesita una medición con usuarios. Los correos se excluyeron expresamente y no se necesitan credenciales SMTP.

## Validación T11, T12 y T16–T18 (Sebastián Vega)

La evidencia por criterio, el alcance MVC de recetas, el conjunto de eventos auditables y la definición de permisos del regente están en [VALIDACION-T11-T18.md](VALIDACION-T11-T18.md). Se añadió `/AuditHistory` para administradores, se evitó duplicar la auditoría al repetir una cancelación y se hicieron transaccionales los cambios de regencia con sus notificaciones y auditoría. No requiere migración en Somee. La captura de criterios de T17 sigue pendiente; se documenta y prueba el comportamiento existente de reprogramación.
