# Guía de pruebas manuales — VetPlatform

Paso a paso para probar a mano cada funcionalidad de la plataforma. Está pensada para todo el equipo: cada caso dice **qué hacer** y **qué debe pasar**. Si el resultado es distinto, es un bug: anota el número del caso, la cuenta usada, el ancho de pantalla y una captura.

Volver al [README](README.md).

## Contenido
0. [Preparación](#0-preparación)
1. [Cuenta y sesión](#1-cuenta-y-sesión)
2. [Propietario: perfil y mascotas](#2-propietario-perfil-y-mascotas)
3. [Clínicas: búsqueda y perfil](#3-clínicas-búsqueda-y-perfil)
4. [Administración de la clínica](#4-administración-de-la-clínica)
5. [Citas del propietario](#5-citas-del-propietario)
6. [Agenda de la clínica](#6-agenda-de-la-clínica)
7. [Veterinario regente y acceso](#7-veterinario-regente-y-acceso)
8. [Expediente clínico (veterinario)](#8-expediente-clínico-veterinario)
9. [Recordatorios](#9-recordatorios)
10. [Emergencias](#10-emergencias)
11. [Marketplace](#11-marketplace)
12. [Reportes, indicadores y auditoría](#12-reportes-indicadores-y-auditoría)
13. [Seguridad](#13-seguridad)
14. [Responsive y mobile first](#14-responsive-y-mobile-first)
15. [Accesibilidad básica](#15-accesibilidad-básica)

---

## 0. Preparación

### 0.1 Dónde probar
- **Local (recomendado):** usa una base LocalDB desechable para no ensuciar Somee, que comparte todo el equipo.
  ```powershell
  $env:ConnectionStrings__DefaultConnection = 'Server=(localdb)\MSSQLLocalDB;Database=VetPlatformQA;Trusted_Connection=True;TrustServerCertificate=True'
  $env:Database__ApplyMigrationsOnStartup = 'true'
  dotnet run --project src/VetPlatform.API --launch-profile http
  ```
  En otra terminal, con la app ya arrancada (las migraciones crean las tablas), carga los datos demo:
  ```powershell
  sqlcmd -S "(localdb)\MSSQLLocalDB" -d VetPlatformQA -C -I -b -f 65001 -i database/TestObjects.sql
  ```
  La variable de entorno tiene prioridad sobre los User Secrets, así que la app **no** toca Somee. Abre http://localhost:5295. Al terminar, borra la base: `sqlcmd -S "(localdb)\MSSQLLocalDB" -C -Q "DROP DATABASE VetPlatformQA"`.
- **Somee:** http://manzanillouhnet.somee.com. Lo que crees ahí lo ven todos; no dejes datos basura.

### 0.2 Cuentas demo (`database/TestObjects.sql`)
La contraseña se comparte por el grupo privado. En una base local desechable puedes poner `test123` a todas las cuentas demo:
```powershell
sqlcmd -S "(localdb)\MSSQLLocalDB" -d VetPlatformQA -C -I -Q "UPDATE Users SET PasswordHash=N'`$2a`$11`$vp7oyOuINZ5A2yxny.LimO3TpMsXvilAHJt0WmDn9elc881s/aoTm' WHERE Email LIKE '%@vetdemo.test'"
```
(Es el mismo hash de `database/ResetAdminPassword.sql`. Nunca lo hagas en Somee.)

| Cuenta | Rol | Qué tiene |
|---|---|---|
| `admin@vetdemo.test` | PlatformAdmin | Todo lo administrativo |
| `clinica@vetdemo.test` | ClinicAdmin | Representante de "Clínica Veterinaria Manzanillo" |
| `dra.solis@vetdemo.test` | AttendingVet | Regente de Firulais y Luna |
| `dr.mora@vetdemo.test` | AttendingVet | Regente de Rocky |
| `urgencias@vetdemo.test` | EmergencyVet | Veterinario de urgencias, miembro de la clínica |
| `maria.lopez@vetdemo.test` | PetOwner | Firulais (perro) y Luna (gato), con consultas |
| `carlos.rojas@vetdemo.test` | PetOwner | Rocky (perro) |
| `ana.vargas@vetdemo.test` | PetOwner | Kiwi (ave), sin regente |
| `tienda@vetdemo.test` | StoreOperator | "Tienda Patitas Manzanillo" con 4 productos |

Consejo: abre una ventana normal y otra de incógnito para tener dos sesiones a la vez (por ejemplo, propietario y clínica).

### 0.3 Datos que no trae el script
- **Horarios disponibles:** la base demo no trae horarios. Antes de probar citas, publícalos con el caso [4.3](#43-publicar-horarios-disponibles).
- **Hora:** toda la app muestra la hora de Costa Rica (UTC-6), aunque la computadora esté en otra zona.

---

## 1. Cuenta y sesión

| # | Pasos | Resultado esperado |
|---|---|---|
| 1.1 | En la portada pulsa **Crear cuenta**. Completa nombre, correo nuevo, contraseña y confirmación. Envía. | Entras con sesión iniciada como propietario. El menú muestra tu nombre y **Cerrar sesión**. |
| 1.2 | Repite 1.1 con un correo que ya existe (`maria.lopez@vetdemo.test`). | Mensaje de error claro; no se crea otra cuenta. |
| 1.3 | Registro con contraseña débil o con confirmación distinta. | Mensaje junto al campo; el foco va al primer error. |
| 1.4 | Botón **Mostrar** en el campo de contraseña. | Muestra u oculta el texto; el botón cambia a **Ocultar**. |
| 1.5 | **Iniciar sesión** con una cuenta demo. | Cada rol llega a su inicio: propietario a sus mascotas, personal clínico a su agenda, operador a su tienda. |
| 1.6 | Inicia sesión con una contraseña incorrecta. | "Credenciales inválidas", sin decir si el correo existe. |
| 1.7 | Sin sesión, abre `/Pets`. Inicia sesión. | Te pide login y luego vuelve a `/Pets`. |
| 1.8 | Abre `/Account/Login?returnUrl=https://google.com` e inicia sesión. | Te quedas en la app; nunca te manda a un sitio externo. |
| 1.9 | **Cerrar sesión** y pulsa Atrás en el navegador. Recarga. | La página protegida pide login de nuevo. |
| 1.10 | Falla el login 11 veces seguidas en menos de un minuto. | Desde el intento 11 sale la página **"Demasiados intentos"** (429). Al minuto se puede volver a intentar. |

## 2. Propietario: perfil y mascotas
Cuenta: `maria.lopez@vetdemo.test` (o una nueva de 1.1).

| # | Pasos | Resultado esperado |
|---|---|---|
| 2.1 | **Mi perfil** → crear perfil con cédula, teléfono y dirección. | Se guarda y se muestra. Con una cuenta nueva el perfil empieza vacío. |
| 2.2 | Crea un perfil con una cédula que ya usa otro propietario. | Se rechaza con mensaje. |
| 2.3 | **Editar** el perfil y luego **Eliminar**. | Los cambios se reflejan; al eliminar desaparece (borrado lógico). |
| 2.4 | **Mis mascotas → Registrar mascota**: nombre, especie (o "Otro" con texto), raza, fecha de nacimiento. | Aparece en la lista. Su ficha muestra la edad calculada y un código QR. |
| 2.5 | Registra una mascota con fecha de nacimiento futura o de hace más de 40 años. | Se rechaza con mensaje. |
| 2.6 | Registra otra vez la misma mascota (mismo nombre y especie, aunque cambien mayúsculas o espacios). | "Ya existe un expediente para esta mascota". |
| 2.7 | En la ficha de **Firulais**, revisa el historial. | Consultas de la más reciente a la más antigua, con enlace al detalle (notas, recetas y adendas). |
| 2.8 | Descarga el QR de la mascota y escanéalo con el celular. | El QR se lee y contiene el código único de la mascota. |
| 2.9 | Copia la URL de la ficha de una mascota de María y ábrela con `carlos.rojas@vetdemo.test`. Prueba también con un id inventado. | En los dos casos sale "Mascota no encontrada" (404) con el botón **Volver a mis mascotas**; no se ve nada de la mascota ajena ni una lista vacía. |
| 2.10 | Ficha de Firulais → **Vacunas**. | Lista de solo lectura; el propietario no ve botón para registrar. |

## 3. Clínicas: búsqueda y perfil
Cualquier cuenta con sesión.

| # | Pasos | Resultado esperado |
|---|---|---|
| 3.1 | **Clínicas** → busca `clinica jose` (sin tildes, desordenado). | Aparece "Clínica Veterinaria Manzanillo" (San José). |
| 3.2 | Filtra por servicio y marca "solo con horarios disponibles". | Solo salen clínicas que cumplen todo. Sin horarios publicados no sale ninguna. |
| 3.3 | Busca algo que no exista (`zzzz`). | Mensaje "sin resultados", los filtros se conservan y hay **Limpiar filtros**. |
| 3.4 | Busca `%`, `_`, `' OR 1=1 --` o un texto de 500 caracteres. | Responde normal (sin error 500 ni detalles técnicos); `%` y `_` se buscan como texto literal. |
| 3.5 | Abre una clínica desde los resultados. | Perfil con contacto (teléfono y correo clicables), horario de lunes a domingo ("Cerrado" los días sin horario), servicios y profesionales. Lo que falta dice "No disponible". |
| 3.6 | Como propietario, pulsa **Agendar cita** en el perfil. | Abre el agendamiento con esa clínica seleccionada. Un veterinario no ve ese botón. |
| 3.7 | Abre `/Clinics/00000000-0000-0000-0000-000000000000`. | 404 "Clínica no disponible" con botón **Volver a clínicas**. |

## 4. Administración de la clínica

### 4.1 Crear clínica y veterinario (PlatformAdmin)
| # | Pasos | Resultado esperado |
|---|---|---|
| 4.1.1 | `admin@vetdemo.test` → **Clínicas → Registrar clínica**: nombre, representante, dirección y teléfono. | La clínica se crea y aparece en la búsqueda. |
| 4.1.2 | **Registrar veterinario**: nombre, correo, contraseña y casilla de verificado. | Se crea la cuenta con rol de veterinario. Una cuenta de propietario nunca pasa a personal por sí sola. |

### 4.2 Integrantes y perfil (ClinicAdmin)
| # | Pasos | Resultado esperado |
|---|---|---|
| 4.2.1 | `clinica@vetdemo.test` → **Administrar veterinarios** → agrega y quita un integrante. | La lista se actualiza. Quien se quita deja de ver la agenda de la clínica. |
| 4.2.2 | Perfil de la clínica → **Editar perfil**: correo, teléfono, horario por día y servicios. | El perfil público (3.5) muestra los cambios. |
| 4.2.3 | Pon un horario con cierre antes de la apertura, o un correo inválido. | Se rechaza con mensaje y no se guarda nada. |
| 4.2.4 | Con `dra.solis@vetdemo.test` abre `/Clinics/{id}/profile` de la clínica. | Acceso denegado; queda registrado en la auditoría como `Denied`. |

### 4.3 Publicar horarios disponibles
| # | Pasos | Resultado esperado |
|---|---|---|
| 4.3.1 | `clinica@vetdemo.test` → perfil de la clínica → formulario de disponibilidad: veterinario, inicio y fin (hora de Costa Rica). Publica 2 o 3 horarios de mañana. | Se guardan y aparecen como disponibles. |
| 4.3.2 | Publica un horario en el pasado, uno que se solape con otro del mismo veterinario o con fin antes del inicio. | Se rechaza con mensaje. |

## 5. Citas del propietario
Cuenta: `maria.lopez@vetdemo.test`. Requiere horarios de 4.3.

| # | Pasos | Resultado esperado |
|---|---|---|
| 5.1 | **Agendar cita** → mascota, día y motivo (Consulta, Vacunas, Revisión u otro) → **Ver horarios disponibles**. | Solo horarios futuros y libres, con clínica y veterinario. |
| 5.2 | Después de ver los horarios, cambia el día o la mascota. | Los horarios se ocultan y aparece un aviso para volver a consultarlos (evita reservar con datos viejos). |
| 5.3 | Elige un horario → **Confirmar cita**. | "Cita guardada correctamente" y un resumen con mascota, fecha, hora, motivo y clínica. |
| 5.4 | En el resumen, recarga la página (F5). | No se crea otra cita. |
| 5.5 | Abre el mismo horario en dos sesiones (María y Carlos). Confirma en una y luego en la otra. | La segunda recibe "ya no está disponible" y puede elegir otro sin perder mascota, fecha ni motivo. |
| 5.6 | **Mis citas → Reprogramar** a otro horario libre de la misma clínica. | La cita conserva su identificador, libera el horario anterior y ocupa el nuevo. |
| 5.7 | **Mis citas → Cancelar**. Pulsa cancelar de nuevo (otra pestaña o Atrás). | Pasa a Cancelada y el horario vuelve a estar libre; repetir no duplica nada. |
| 5.8 | Una cuenta sin mascotas abre **Agendar cita**. | Ofrece registrar una mascota. |
| 5.9 | Abre `/Appointments/Confirmation/{id}` de una cita de María con la cuenta de Carlos. | 404 o acceso denegado. |

## 6. Agenda de la clínica
Cuentas: `clinica@vetdemo.test` o `dra.solis@vetdemo.test`.

| # | Pasos | Resultado esperado |
|---|---|---|
| 6.1 | **Gestión de citas** → elige la clínica. | Por defecto muestra hoy (hora de Costa Rica), con fecha, hora, mascota, cliente, veterinario, motivo, estado y acciones. |
| 6.2 | Filtra por fecha y estado; deja la fecha vacía. | Los filtros se aplican; sin fecha muestra todos los días. Una cita a las 19:00 de Costa Rica aparece en su día local, no en el siguiente. |
| 6.3 | **Ver detalle** de una cita reservada futura. | Solo permite **Cancelar**. |
| 6.4 | En una cita cuya hora ya empezó: **Completada** o **Ausente**. | El estado se guarda y ya no hay acciones. |
| 6.5 | Abre la misma cita en dos sesiones; cambia el estado en una y luego intenta otra acción en la otra. | La segunda se rechaza sin sobrescribir el estado guardado. |
| 6.6 | Con `maria.lopez@vetdemo.test` abre `/ClinicAppointments`. | Acceso denegado. |

## 7. Veterinario regente y acceso
Cuenta: `ana.vargas@vetdemo.test` (Kiwi no tiene regente).

| # | Pasos | Resultado esperado |
|---|---|---|
| 7.1 | Ficha de Kiwi → **Veterinario regente y acceso** → elige un veterinario **sin** marcar el consentimiento. | Se rechaza: el consentimiento es obligatorio. |
| 7.2 | Repite marcando el consentimiento. | Queda asignado; el veterinario lo ve en **Mis pacientes**. |
| 7.3 | Cambia de regente. | El anterior pierde el acceso y su historial no se borra. |
| 7.4 | **Revocar**. Con la cuenta del veterinario, recarga la ficha de Kiwi. | El veterinario ya no puede ver ni escribir en el expediente. |

## 8. Expediente clínico (veterinario)
Cuenta: `dra.solis@vetdemo.test` (regente de Firulais y Luna).

| # | Pasos | Resultado esperado |
|---|---|---|
| 8.1 | **Mis pacientes** | Solo Firulais y Luna (no Rocky, que es de otro regente). |
| 8.2 | Paciente → **Registrar atención**: fecha, notas e indicaciones. | Aparece en el historial, y el propietario la ve en su ficha. |
| 8.3 | Registra una atención con campos vacíos o fecha futura. | Se rechaza y no se guarda. |
| 8.4 | Detalle de la atención → **Receta**: medicamento, dosis, vía, frecuencia y duración (1–365 días). | La receta queda en el detalle; el propietario la ve. Una receta incompleta no se guarda. |
| 8.5 | **Adenda** sobre la atención (motivo y contenido). | Se agrega debajo; la atención original no cambia. No hay forma de editar ni borrar atenciones ni recetas. |
| 8.6 | **Vacunas → Registrar**: vacuna, lote, dosis, fecha de aplicación, próxima dosis y observaciones. | Aparece en el historial de vacunas; la próxima dosis genera un recordatorio para el dueño. |
| 8.7 | **Nuevo expediente**: cédula o correo de un dueño existente (`ana.vargas@vetdemo.test`), datos de la mascota y confirmación de que el dueño está presente. | Se crea la mascota con su expediente único y el veterinario queda como regente. El dueño recibe una notificación. |
| 8.8 | Nuevo expediente con una cédula inexistente, o duplicando una mascota del dueño. | Se rechaza con mensaje. |
| 8.9 | Con `dr.mora@vetdemo.test` abre `/ClinicalCare/Create?petId=<id de Firulais>`. | Acceso denegado; queda auditado. |

## 9. Recordatorios
Cuenta: `maria.lopez@vetdemo.test`.

| # | Pasos | Resultado esperado |
|---|---|---|
| 9.1 | **Recordatorios** | Lista citas, cuidados y próximas dosis con su estado. Una cita reservada genera un recordatorio 24 h antes. |
| 9.2 | Programa un cuidado: mascota, motivo y fecha futura. | Aparece como pendiente. Con fecha pasada o sin motivo se rechaza. |
| 9.3 | Cancela un cuidado pendiente. | Pasa a cancelado. |
| 9.4 | Cancela una cita (5.7) y vuelve a Recordatorios. | El recordatorio de esa cita queda cancelado. |

El canal es dentro de la aplicación; no se envían correos. "Disponible" significa que el recordatorio ya se procesó y se puede leer en la app.

## 10. Emergencias
Cuenta: `urgencias@vetdemo.test`. Necesitas el código QR de una mascota (ficha de la mascota o la columna `QrCode` de la tabla `Pets`).

| # | Pasos | Resultado esperado |
|---|---|---|
| 10.1 | **Urgencias** → escribe el código QR. | Solo un resumen mínimo: nombre, especie, raza y si tiene regente. Nunca el expediente. |
| 10.2 | Código inexistente. | "Mascota no encontrada". |
| 10.3 | **Solicitar acceso** con un motivo de menos de 10 caracteres. | Se rechaza y no se crea el acceso. |
| 10.4 | Solicita acceso con un motivo válido. | Acceso temporal (120 min por defecto); puedes leer el expediente. El dueño recibe una notificación. |
| 10.5 | **Registrar atención**: fecha, hallazgos, acciones e indicaciones. | Queda en el expediente; se notifica al dueño y al regente. Sin hallazgos o con fecha futura se rechaza. |
| 10.6 | Un veterinario de urgencias **no verificado** (desmarca `IsVerified` en la base local) solicita acceso. | Se rechaza. |
| 10.7 | Con otra cuenta de urgencias, abre `/EmergencyCare/Attend/{accessId}` de un acceso ajeno. | No se puede usar. |

## 11. Marketplace

### 11.1 Tiendas (PlatformAdmin)
| # | Pasos | Resultado esperado |
|---|---|---|
| 11.1.1 | **Tiendas → Crear tienda**: nombre, dirección y datos del operador (nombre, correo y contraseña). | Se crean la tienda y la cuenta del operador. Al entrar, el operador llega directo a su tienda. |
| 11.1.2 | Crea una tienda con un correo de operador ya registrado. | Se rechaza y no queda nada creado. |
| 11.1.3 | **Suspender** la tienda demo y revisa el Marketplace como propietario. **Reactivar**. | Suspendida desaparece del catálogo y no recibe pedidos; reactivada vuelve. |

### 11.2 Productos e inventario (`tienda@vetdemo.test`)
| # | Pasos | Resultado esperado |
|---|---|---|
| 11.2.1 | **Crear producto** con precio `12500,50` (también prueba `12500.50`). | Se acepta y nace como borrador (no sale en el catálogo). |
| 11.2.2 | Precio 0, negativo o mayor a ₡9 999 999; nombre vacío. | Se rechaza con mensaje; los montos del mensaje usan el mismo formato que la pantalla (₡9 999 999,00). |
| 11.2.3 | **Publicar** y luego **Despublicar**. | Aparece y desaparece del catálogo del propietario. |
| 11.2.4 | **Inventario**: entrada de +10 con motivo; luego una salida mayor que lo disponible. | La entrada queda en el historial (más reciente primero). La salida que dejaría el stock por debajo de lo reservado se rechaza. |

### 11.3 Compra y pedidos
| # | Pasos | Resultado esperado |
|---|---|---|
| 11.3.1 | `maria.lopez@vetdemo.test` → **Marketplace** → tienda → cantidades → **Hacer pedido**. | El pedido queda Pendiente con el total en colones; el stock disponible baja (reservado). |
| 11.3.2 | Pedido sin cantidades, o con más de lo disponible. | Mensaje claro; no reserva nada. |
| 11.3.3 | **Doble clic rápido** en **Hacer pedido**. | Un solo pedido en **Mis pedidos**. |
| 11.3.4 | Operador → **Pedidos** → **Aceptar** → **En preparación** → **Entregado**. | Cada paso se notifica al comprador. Al entregar, el stock se descuenta de bodega. No se pueden saltar estados. |
| 11.3.5 | **Rechazar** sin motivo y luego con motivo. | Sin motivo no deja; con motivo libera la reserva y el comprador ve el motivo. |
| 11.3.6 | Propietario → **Mis pedidos** → **Cancelar** uno pendiente; intenta cancelar uno aceptado. | El pendiente se cancela y libera el stock; el aceptado no se puede cancelar. |
| 11.3.7 | Abre `/MyOrders/Details/{id}` de María con la cuenta de Carlos. | 404. |

## 12. Reportes, indicadores y auditoría
Cuenta: `admin@vetdemo.test`.

| # | Pasos | Resultado esperado |
|---|---|---|
| 12.1 | **Reportes** (tablero) | Tres indicadores: citas atendidas, citas pendientes y mascotas activas. Sin datos, muestran 0. Cambian al recargar después de completar una cita (6.4). |
| 12.2 | **Reporte de atenciones**: rango de fechas, veterinario y especie. | Consultas confirmadas y atenciones de urgencia dentro del período (días de Costa Rica, extremos incluidos). |
| 12.3 | Período sin atenciones; período con la fecha final antes de la inicial. | Mensaje claro; el período invertido se rechaza. |
| 12.4 | **Exportar CSV** y ábrelo en Excel. | Las mismas filas que en pantalla, con tildes correctas. Un texto que empiece con `=` no se ejecuta como fórmula. |
| 12.5 | **Auditoría**: filtra por tipo de recurso (`Appointment`, `User`, `Clinic`…). | Actor, fecha (hora de Costa Rica), acción, recurso y resultado. Nunca contraseñas ni contenido clínico. No hay opción de editar ni borrar. |
| 12.6 | Con cualquier otra cuenta, abre `/Reports`, `/Reports/Export` y `/AuditHistory`. | Acceso denegado. |

## 13. Seguridad

| # | Pasos | Resultado esperado |
|---|---|---|
| 13.1 | **Doble clic** rápido en el botón de cualquier formulario que crea algo: registrar mascota, atención, receta, adenda, vacuna, cuidado, producto, movimiento de inventario, cita, pedido. | Se crea **un solo** registro. Después del primer clic, el botón queda deshabilitado mientras se envía. |
| 13.2 | Después de 13.1, pulsa **Atrás** en el navegador. | El formulario vuelve a estar usable (los botones no quedan muertos). |
| 13.2b | Pulsa un botón rojo: **Cancelar cita**, **Cancelar pedido**, **Revocar acceso de regencia**, **Retirar de la clínica**, **Suspender** o **Cancelar cuidado**. Elige "Cancelar" en el diálogo. | Aparece un diálogo de confirmación; si lo cancelas, no pasa nada. Solo al aceptar se ejecuta la acción. |
| 13.3 | **Inyección SQL:** escribe `' OR '1'='1' --` o `'; DROP TABLE Users; --` en la búsqueda de clínicas, en el login y en campos de texto (nombre de mascota, notas). | Se trata como texto normal: sin error 500 ni datos ajenos. Toda la app consulta con Entity Framework (consultas parametrizadas) y no hay SQL armado a mano. |
| 13.4 | **XSS:** registra una mascota llamada `<script>alert(1)</script>` o `<img src=x onerror=alert(1)>` y abre su ficha. | Se ve el texto literal; no aparece ninguna alerta. |
| 13.5 | **Acceso por URL (IDOR):** con una cuenta, copia el id de un recurso (mascota, cita, pedido, producto) y ábrelo con otra cuenta sin permiso. | 404 o acceso denegado, sin mostrar datos. |
| 13.6 | **Rol equivocado:** como propietario abre `/ClinicAdministration/Create`, `/StoreManagement` o `/Reports`. | Acceso denegado. |
| 13.7 | **CSRF:** en las herramientas de desarrollo, borra el campo oculto `__RequestVerificationToken` de un formulario y envíalo. | Error 400; no se guarda nada. |
| 13.8 | **Fuerza bruta:** ver 1.10. | 429 "Demasiados intentos". |
| 13.9 | **Errores:** abre `/no-existe` y `/Home/Error?code=999`. | Páginas de error propias, sin trazas ni detalles internos. |
| 13.10 | **Cabeceras:** herramientas de desarrollo → Red → cualquier página → cabeceras de respuesta. | `X-Frame-Options: DENY`, `X-Content-Type-Options: nosniff` y `Referrer-Policy`. La cookie de sesión es `HttpOnly`. |

## 14. Responsive y mobile first
El CSS parte de celular y agrega reglas desde 768 px (tablet) y 992 px (escritorio).

**Cómo probar:** Chrome → F12 → icono de dispositivo (Ctrl+Shift+M). Prueba en **360 px** (Android chico), **390 px** (iPhone), **768 px**, **1024 px** y **1440 px**. Si puedes, prueba también en un celular real.

En **cada pantalla** de los casos anteriores revisa:

| # | Qué revisar | Resultado esperado |
|---|---|---|
| 14.1 | Desplazamiento horizontal | Nunca hay scroll horizontal de la página. Las tablas anchas (agenda, productos, auditoría) se desplazan **dentro** de su recuadro, sin partir palabras ni montos. |
| 14.2 | Menú en < 992 px | Marca y botón **Menú**. Al abrirlo, los enlaces salen en columna; se cierra con Escape y el foco vuelve al botón. La cabecera queda fija arriba. |
| 14.3 | Menú en ≥ 992 px | Marca y cuenta en la primera fila, enlaces en la segunda; no hay botón Menú. |
| 14.4 | Abrir el menú en celular y agrandar la ventana a escritorio | El menú no queda trabado. |
| 14.5 | Tamaño de botones y enlaces | Se pueden tocar con el dedo (unos 44 px de alto) sin pegar a otro elemento. |
| 14.6 | Formularios | Una columna y campos al 100 % del ancho en celular. El teclado del celular no tapa el botón de envío (se puede desplazar). |
| 14.7 | Textos | Sin texto cortado ni encimado; los nombres largos (clínica, producto) hacen salto de línea. |
| 14.8 | Tarjetas (clínicas, mascotas, productos) | 1 columna en celular, 2 en tablet y 3 en escritorio. |
| 14.9 | Zoom del navegador al 200 % | Todo sigue usable; nada se superpone. |
| 14.10 | Sin JavaScript (F12 → Ctrl+Shift+P → "Disable JavaScript") | El menú se ve completo y los formularios funcionan. |

## 15. Accesibilidad básica

| # | Pasos | Resultado esperado |
|---|---|---|
| 15.1 | Navega solo con **Tab** desde la carga de la página. | El primer Tab muestra "Saltar al contenido". El foco siempre es visible y sigue un orden lógico. |
| 15.2 | Envía un formulario con errores. | El foco va al resumen de errores o al primer campo inválido; cada error está asociado a su campo. |
| 15.3 | Contraste | Los textos y botones se leen bien, también los del menú. |
| 15.4 | Resultados de búsqueda de clínicas | El conteo de resultados se anuncia (región `aria-live`). |

---

**Al terminar:** borra los datos de prueba que hayas creado en Somee y reporta cada bug con el número de caso, la cuenta, el ancho de pantalla, los pasos y una captura.
