# Revisión de PBIs y preparación para QA — 30/11/2026

Fuente funcional: `PBIs_Closed_INFO117.md` facilitado por el equipo. Se contrastó su contenido con el código de `SebasV`, después de integrar `origin/main` (`82541f1`) mediante el merge `f9413dd`. Esta revisión acredita código y pruebas locales; no cambia estados ni enlaces del tablero de Azure DevOps.

| PBI / ID | Evidencia en el proyecto | Resultado de revisión |
| --- | --- | --- |
| PBI-01 / 73 | `OwnerService`, `OwnerProfileController`, vistas de perfil, configuración EF y registro público | Persistencia real, obligatorios y operaciones de perfil implementados. Se corrigió la transacción del registro para no dejar cuentas incompletas si falla el perfil. |
| PBI-02 / 74 | `CreatePetAsync`, `PetViewModel`, formulario con especies y opción Otro; pruebas `Pbi02*` | Registro, fechas no futuras y máximo 40 años, expediente vacío e identificador QR único implementados. La vista muestra el identificador textual: si se requiere una imagen QR escaneable, falta acordar y cubrir ese alcance. |
| PBI-03 / 75 | Filtro por propietario, comprobación del actor y pruebas `Pbi03AsociarMascotaServiceTests` | Asociación al usuario autenticado y rechazo de mascota ajena verificados. La trazabilidad del PR en Azure DevOps debe completarla el equipo. |
| PBI-04 / 76 | Detalle de mascota, datos almacenados, edad e historial con control de acceso | Implementado; incluido en pruebas web y de servicios. |
| PBI-05 / 77 | Proyectos xUnit de aplicación y web; registro y consulta satisfactorios y fallidos | Implementado. No confundir este PBI con el ítem 22 de Sprint 003, gestión de citas por clínica. |
| PBI-06 / 23 | Pacientes, detalle de consulta, orden por fecha de atención, desempate estable y autorización clínica | Implementado; pruebas `ClinicalHistoryTests` y `ClinicalHistoryWebTests`. |
| PBI08 / 85 | Mismo flujo de historial y `docs/PBI08-verificacion.md` | Comparte implementación con el PBI-06. Mantener ambos identificadores como trazabilidad; no son dos funcionalidades distintas. |
| PBI-16 / 38 | `AppointmentsController`, selección de mascota/día/motivo y horario libre, reserva transaccional y confirmación | Implementado. Se invalidan horarios visibles al editar los filtros; la confirmación consulta el estado actual y no presenta una cita cancelada como vigente. El objetivo de menos de dos minutos requiere medición de usabilidad, no solo pruebas automáticas. |
| PBI-17 / 39 | Cola persistida, anticipación de 24 horas, comprobación de cancelación, reintentos, pantalla `MyReminders` y cuidados | Programación, cancelación y consulta dentro de la web implementadas. **Correo/SMS/push externo pendiente**: `LoggingNotificationSender` sigue siendo el proveedor configurado. No afirmar entrega externa real ni aceptación completa de ese canal. |

## Cambios de esta revisión

- Inicio y navegación según rol, sección activa, enlace para saltar al contenido y disposición adaptable a pantallas pequeñas.
- Contraste corregido en botones del menú, controles de contraseña accesibles y foco sobre los errores de validación.
- Retorno local después del login conservado; destinos externos descartados. El personal clínico entra a su agenda en lugar de una pantalla de propietario.
- Pantalla de recordatorios para propietarios con programación de cuidados, listado por usuario y cancelación; formularios con antifalsificación y validación de propiedad en el servicio.
- Registro de cuenta, perfil y auditoría en una única transacción, probado mediante un fallo simulado de persistencia.
- Configuración SQL Server validada al inicio. Credenciales de Somee en User Secrets o archivo local de producción ignorado por Git.
- Binarios, cachés `bin/` y `obj/` y configuración personal retirados del control de versiones. Los archivos locales no se borran.

## Base de datos y límites

La conexión y las columnas de Somee se verificaron el 30/11/2026 y se aplicó previamente `database/PBI05_Citas.sql` para las tres columnas faltantes de citas y recordatorios. Esta revisión de UI no agrega columnas ni ejecuta migraciones sobre Somee. Las pruebas escriben solo en SQLite o bases temporales de SQL Server LocalDB, nunca en la base compartida.

Las mejoras visuales iniciales se revisaron con una cuenta de propietario y un ancho móvil de 390 píxeles. La revisión posterior al merge y las nuevas pantallas se validaron únicamente en código, compilación y pruebas, siguiendo la instrucción de no abrir navegador. La aceptación visual final de QA sigue pendiente.

## Pendientes que no deben declararse resueltos

1. Configurar y verificar un proveedor externo si el PBI-17 exige correo, SMS o push. La pantalla de recordatorios permite consulta dentro de la aplicación.
2. Confirmar con QA si el QR debe entregarse como imagen escaneable además del identificador persistido.
3. Medir el tiempo real de agendamiento con usuarios.
4. Vincular los PR/commits correspondientes a los ítems 75, 38 y 39 en Azure DevOps. El documento recibido señala esa carencia; aquí no se modificó el tablero.
