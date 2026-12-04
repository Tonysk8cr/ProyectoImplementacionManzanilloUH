# Plataforma Centralizada de Servicios Veterinarios (VetPlatform)

**Universidad Hispanoamericana - Escuela de Ingenieria Informatica - INFO-117: Desarrollo de Aplicaciones**
Profesor: Ing. Edgar Alberto Ugalde Saborio. Estado: en desarrollo academico.

Expediente clinico digital unificado para mascotas: centraliza registros medicos, citas, vacunas, recetas y recordatorios, facilita la continuidad del historial entre clinicas y permite un acceso rapido y controlado en emergencias.

> **Para probar la plataforma a mano** (paso a paso, por rol, con resultados esperados, seguridad y responsive): ver [`GUIA-PRUEBAS-MANUALES.md`](GUIA-PRUEBAS-MANUALES.md).

### Funcionalidades
| Area | Que permite | Roles |
|---|---|---|
| Cuentas | Registro de propietarios, login con limite de intentos, perfil del propietario (cedula, telefono, direccion) | Todos |
| Mascotas y QR | Registro de mascotas con edad calculada y codigo QR unico (SVG descargable); deteccion de duplicados | PetOwner, AttendingVet |
| Expediente clinico | Historial ordenado, consultas, recetas, adendas (sin editar ni borrar el original) y vacunas; alta de expediente por el veterinario | AttendingVet (escribe), PetOwner (lee) |
| Veterinario regente | El dueno asigna, cambia o revoca al regente con consentimiento explicito; un solo regente activo por mascota | PetOwner |
| Clinicas | Busqueda sin tildes por texto, servicio y horarios disponibles; perfil con contacto, horario, servicios y profesionales; edicion del perfil | Todos / ClinicAdmin |
| Administracion | Alta de clinicas y veterinarios, integrantes de la clinica, publicacion de horarios | PlatformAdmin, ClinicAdmin |
| Citas | Agendar por dia y motivo, confirmar, cancelar y reprogramar; agenda de la clinica con cambios de estado y control de concurrencia | PetOwner / personal de clinica |
| Recordatorios | Recordatorio de cita 24 h antes, cuidados programados y proximas dosis, dentro de la app (sin correo) | PetOwner |
| Emergencias | Identificar mascota por QR (resumen minimo), acceso temporal con motivo y registro de atencion de urgencia | EmergencyVet |
| Marketplace | Tiendas, productos, inventario con reservas, pedidos con ciclo de estados y notificaciones | PlatformAdmin, StoreOperator, PetOwner |
| Reportes | Tablero de indicadores, reporte de atenciones por periodo con exportacion CSV | PlatformAdmin |
| Auditoria | Historial inmutable de operaciones y accesos denegados, sin datos clinicos ni credenciales | PlatformAdmin |

## Contenido
1. [Sitio publicado y URLs](#1-sitio-publicado-y-urls)
2. [Tecnologias y arquitectura](#2-tecnologias-y-arquitectura)
3. [Requisitos previos](#3-requisitos-previos)
4. [Obtener y compilar el proyecto](#4-obtener-y-compilar-el-proyecto)
5. [Configuracion](#5-configuracion)
6. [Base de datos](#6-base-de-datos)
7. [Ejecutar el proyecto](#7-ejecutar-el-proyecto)
8. [Roles y cuentas de prueba](#8-roles-y-cuentas-de-prueba)
9. [Paginas web (MVC)](#9-paginas-web-mvc)
10. [Endpoints de la API REST](#10-endpoints-de-la-api-rest)
11. [Pruebas automatizadas](#11-pruebas-automatizadas)
12. [Despliegue (CI/CD a Somee)](#12-despliegue-cicd-a-somee)
13. [Solucion de problemas](#13-solucion-de-problemas)
14. [Decisiones de diseno](#14-decisiones-de-diseno)
15. [Documentacion adicional](#15-documentacion-adicional)
16. [Integrantes](#16-integrantes)

---

## 1. Sitio publicado y URLs

El proyecto esta hosteado en **Somee.com** (hosting ASP.NET sobre IIS) con base de datos **MS SQL Server en Somee**. Se publica automaticamente con GitHub Actions en cada push a `main` (ver [seccion 12](#12-despliegue-cicd-a-somee)).

| Que | URL |
|---|---|
| Sitio en produccion | http://manzanillouhnet.somee.com |
| Estado de la app y la base de datos | http://manzanillouhnet.somee.com/health |
| Iniciar sesion | http://manzanillouhnet.somee.com/Account/Login |
| Registrarse | http://manzanillouhnet.somee.com/Account/Register |
| Repositorio | https://github.com/Tonysk8cr/ProyectoImplementacionManzanilloUH |
| Ejecuciones del despliegue | https://github.com/Tonysk8cr/ProyectoImplementacionManzanilloUH/actions |

Notas:
- El plan de Somee usado sirve el sitio por **HTTP**; HTTPS no esta disponible en ese dominio.
- `/health` responde `{"status":"ok","database":"ok"}` cuando la app y la base estan arriba, y `503` con `"database":"unreachable"` si la app no llega a la base.

URLs locales (ver [seccion 7](#7-ejecutar-el-proyecto)):

| Perfil | URL | Entorno |
|---|---|---|
| `https` | https://localhost:7221 y http://localhost:5295 | Development |
| `http` | http://localhost:5295 | Development |
| `somee` | http://localhost:5299 (abre `/health`) | Production |
| `IIS Express` | http://localhost:30554 y https://localhost:44332 | Development |

---

## 2. Tecnologias y arquitectura

- **.NET 8**, ASP.NET Core MVC (vistas Razor) y controladores API en el mismo proceso.
- **Entity Framework Core 8** con **SQL Server**: LocalDB en desarrollo, Somee en produccion.
- Autenticacion por **cookie** (8 horas, renovacion deslizante). Contrasenas con **BCrypt**.
- **FluentValidation** para validar comandos.
- **QRCoder** para el codigo QR de cada mascota.
- Pruebas: **xUnit**, FluentAssertions, Moq, `WebApplicationFactory`, SQLite en memoria.
- CI/CD: **GitHub Actions** + FTP a Somee.

### Estructura (monolito modular, Clean Architecture)
```
VetPlatform.sln
src/
  VetPlatform.Domain           Entidades, enums, excepciones, interfaces de repositorio
  VetPlatform.Application      Commands, DTOs, Result<T>, interfaces de servicio, validadores
  VetPlatform.Infrastructure   EF Core (AppDbContext, configuraciones, migraciones), repositorios,
                               servicios, seguridad (politicas, hash, JWT), notificaciones
  VetPlatform.API              Proyecto ejecutable: Program.cs, controladores MVC y API,
                               vistas Razor, middleware, wwwroot
tests/
  VetPlatform.Application.Tests   Pruebas de servicios (SQLite en memoria u opcionalmente SQL Server)
  VetPlatform.Web.Tests           Pruebas de integracion web (pipeline MVC completo)
database/                      Scripts SQL para Somee (esquema, datos de prueba, actualizaciones)
.github/workflows/tests.yml    Pruebas en cada push y PR (SQLite y SQL Server con migraciones reales)
.github/workflows/deploy.yml   Pipeline de publicacion a Somee
GUIA-PRUEBAS-MANUALES.md       Guia de pruebas manuales para el equipo
```

Dependencias entre capas: `API -> Infrastructure -> Application -> Domain`. El dominio no depende de nada.

### Pipeline HTTP (Program.cs)
1. Manejo de excepciones: pagina de desarrollador en Development, `/Home/Error` + HSTS en Production.
2. `ExceptionHandlingMiddleware`: convierte excepciones de `/api` en `ProblemDetails` JSON.
3. Migraciones al iniciar (solo si `Database:ApplyMigrationsOnStartup = true`).
4. Cabeceras de seguridad (`X-Frame-Options: DENY`, `X-Content-Type-Options: nosniff`, `Referrer-Policy`).
5. HTTPS redirection, archivos estaticos, routing y limite de intentos (`credentials`: 10 POST por minuto por IP en login y registro; el exceso recibe 429).
6. Autenticacion, `AuditMiddleware` (audita respuestas 401/403), autorizacion.
7. Ruta MVC por defecto `{controller=Home}/{action=Index}/{id?}` y `GET /health`.
8. Filtro global `AutoValidateAntiforgeryToken`: todo POST/PUT/DELETE exige token antifalsificacion.

---

## 3. Requisitos previos

| Herramienta | Version | Como comprobarla |
|---|---|---|
| .NET SDK | 8.0.x (puede convivir con SDKs mas nuevos) | `dotnet --list-sdks` |
| Visual Studio 2022 o posterior con la carga "ASP.NET y desarrollo web" (recomendado) | - | Incluye SQL Server LocalDB |
| SQL Server LocalDB | Incluido con Visual Studio | `sqllocaldb info` debe mostrar `MSSQLLocalDB` |
| Git | Reciente | `git --version` |
| Herramienta EF Core | 8.0.8 | `dotnet ef --version` |

Instalar la herramienta EF Core (una sola vez):
```powershell
dotnet tool install --global dotnet-ef --version 8.0.8
```

Para trabajar contra la base de Somee se necesita ademas el archivo `.txt` con el connection string que el administrador (Anthony) comparte por el grupo privado del equipo.

---

## 4. Obtener y compilar el proyecto

```powershell
git clone https://github.com/Tonysk8cr/ProyectoImplementacionManzanilloUH.git
cd ProyectoImplementacionManzanilloUH
dotnet restore
dotnet build
```
`dotnet build` debe terminar con `0 Error(s)`.

En Visual Studio: *File > Open > Project/Solution* > `VetPlatform.sln`. El proyecto de inicio es **`VetPlatform.API`**.

Todos los comandos de esta guia se ejecutan desde la carpeta raiz del repositorio (la que contiene `VetPlatform.sln`).

---

## 5. Configuracion

### 5.1 Claves de configuracion

| Clave | Variable de entorno | Valor por defecto | Descripcion |
|---|---|---|---|
| `ConnectionStrings:DefaultConnection` | `ConnectionStrings__DefaultConnection` | vacio (LocalDB en Development) | Conexion a SQL Server. Obligatoria: sin ella la app no arranca |
| `Jwt:Key` | `Jwt__Key` | vacio (clave de desarrollo en Development) | Secreto HMAC, minimo 32 caracteres. Obligatorio |
| `Jwt:Issuer` | `Jwt__Issuer` | `VetPlatform` | Emisor del token |
| `Jwt:Audience` | `Jwt__Audience` | `VetPlatform` | Audiencia del token |
| `Jwt:ExpiryMinutes` | `Jwt__ExpiryMinutes` | `60` | Duracion del token |
| `EmergencyAccess:DefaultExpiryMinutes` | `EmergencyAccess__DefaultExpiryMinutes` | `120` | Duracion de un acceso de emergencia |
| `Database:ApplyMigrationsOnStartup` | `Database__ApplyMigrationsOnStartup` | `false` | Aplica migraciones EF al iniciar |

### 5.2 Orden en que se lee la configuracion
Cada fuente reemplaza a las anteriores:

| Orden | Fuente | En git | Contenido |
|---|---|---|---|
| 1 | `src/VetPlatform.API/appsettings.json` | Si | Valores por defecto; conexion y clave vacias a proposito |
| 2 | `src/VetPlatform.API/appsettings.Development.json` | Si | LocalDB + clave JWT solo para desarrollo |
| 2 | `src/VetPlatform.API/appsettings.Production.json` | No (ignorado) | Conexion de Somee y clave JWT real. Vive solo en el servidor |
| 3 | User Secrets (solo Development) | No | Connection string de Somee para trabajar localmente contra la base compartida |
| 4 | Variables de entorno | No | Alternativa puntual |

### 5.3 Conectarse a Somee desde tu equipo (User Secrets)
1. Guarda el `.txt` del grupo privado **fuera** del repositorio.
2. Copia la linea del connection string (empieza con `workstation id=` o `data source=`).
3. Configuralo (comillas simples para que PowerShell no interprete el `$` de la contrasena):
   ```powershell
   dotnet user-secrets set "ConnectionStrings:DefaultConnection" '<connection string>' --project src/VetPlatform.API
   dotnet user-secrets list --project src/VetPlatform.API
   ```
   O en Visual Studio: clic derecho en `VetPlatform.API` > **Manage User Secrets** y pega:
   ```json
   { "ConnectionStrings:DefaultConnection": "<connection string>" }
   ```
4. Ejecuta la app y abre `/health`: debe responder `"database":"ok"`.

Para volver a LocalDB: `dotnet user-secrets clear --project src/VetPlatform.API`.

### 5.4 Reglas de seguridad
- Nunca pegues el connection string ni la clave JWT en un archivo versionado.
- No muestres el `.txt` ni `secrets.json` en capturas, videos ni issues.
- La base de Somee es compartida por todo el equipo: lo que hagas queda visible para los demas.
- `.gitignore` ya protege `appsettings.Production.json`, `secrets.json`, `*.local.md`, `*credenciales*.txt` y `somee*.txt`.

---

## 6. Base de datos

### 6.1 Migraciones EF Core
Ubicadas en `src/VetPlatform.Infrastructure/Data/Migrations`:

| Migracion | Contenido |
|---|---|
| `20261113210941_InitialCreate` | Esquema base (usuarios, roles, clinicas, mascotas, expediente, consultas, recetas, emergencias, marketplace, agenda, auditoria, notificaciones) |
| `20261114112328_PetReminders` | Campos de recordatorios en notificaciones |
| `20261114113712_AppointmentReason` | Motivo de la cita |
| `20261201022240_VaccinationRecords` | Tabla de vacunas |
| `20261203153314_ClinicProfile` | Horario (`ClinicOpeningHours`), servicios (`ClinicServiceOfferings`), correo y `SearchText` normalizado de la clinica; rellena `SearchText` de las clinicas existentes |

### 6.2 LocalDB (desarrollo individual)
Sin User Secrets configurados:
```powershell
dotnet ef database update -p src/VetPlatform.Infrastructure -s src/VetPlatform.API
sqlcmd -S "(localdb)\MSSQLLocalDB" -d VetPlatform -C -I -b -f 65001 -i database/TestObjects.sql
```
El segundo comando (opcional) carga los datos de prueba. Es idempotente.

### 6.3 Somee (base compartida)
La base de Somee la administra Anthony mediante scripts SQL. No es necesario ejecutar nada para empezar. Scripts en `database/`:

| Script | Uso |
|---|---|
| `DatabaseSchema.sql` | Esquema completo, idempotente. Generado con `dotnet ef migrations script --idempotent` |
| `TestObjects.sql` | Datos de prueba: 9 cuentas `@vetdemo.test` (incluye operador de tienda), una tienda con 4 productos, una clinica, mascotas, consultas, recetas y adenda. Idempotente |
| `PBI05_Citas.sql` | Actualizacion aditiva: motivo de cita y campos de recordatorio |
| `BacklogCompletion.sql` | Actualizacion aditiva: tabla de vacunas y columnas restantes del backlog |
| `ResetAdminPassword.sql` | Pone la contrasena `test123` a `admin@vetdemo.test` (solo cuentas de prueba) |
| `RepairMojibake.sql` | Repara tildes danadas por cargar un script como ANSI |

Comprobar el esquema contra las migraciones (con User Secrets apuntando a Somee):
```powershell
dotnet ef migrations list -p src/VetPlatform.Infrastructure -s src/VetPlatform.API
```
Ninguna migracion debe aparecer como `(Pending)`. Si alguna lo esta, avisa al administrador antes de aplicarla: una sola persona debe actualizar la base compartida.

### 6.4 Crear una migracion nueva
```powershell
dotnet ef migrations add <Nombre> -p src/VetPlatform.Infrastructure -s src/VetPlatform.API -o Data/Migrations
```
La prueba `Migrations_snapshot_matches_the_current_model` falla si se cambia una entidad sin crear su migracion.

### 6.5 Diagrama de la base de datos
Linea continua (`||--o{`): llave foranea real en SQL Server. Linea punteada (`||..o{`): referencia logica (columna `Guid` sin restriccion en la base; la integridad la controlan los servicios). Todas las tablas tienen `Id` (uniqueidentifier) e `IsDeleted` (borrado logico).

```mermaid
erDiagram
    Users ||--o{ UserRoleAssignments : "UserId (FK)"
    Users ||..o| OwnerProfiles : "UserId"
    Users ||..o{ Pets : "OwnerId"
    Pets ||--|| ClinicalRecords : "PetId (FK)"
    ClinicalRecords ||--o{ Consultations : "ClinicalRecordId (FK)"
    Consultations ||--o{ Addenda : "ConsultationId (FK)"
    Consultations ||--o{ Prescriptions : "ConsultationId (FK)"
    Prescriptions ||--o{ PrescriptionAddenda : "PrescriptionId (FK)"
    Pets ||..o{ Vaccinations : "PetId"
    Pets ||..o{ AttendingVetRelationships : "PetId"
    Users ||..o{ AttendingVetRelationships : "VetUserId"
    Clinics ||--o{ ClinicMembers : "ClinicId (FK)"
    Clinics ||--o{ ClinicOpeningHours : "ClinicId (FK)"
    Clinics ||--o{ ClinicServiceOfferings : "ClinicId (FK)"
    Clinics ||..o{ AvailabilitySlots : "ClinicId"
    AvailabilitySlots ||..o| Appointments : "SlotId"
    Pets ||..o{ Appointments : "PetId"
    Pets ||..o{ EmergencyAccesses : "PetId"
    EmergencyAccesses ||..o{ EmergencyAttendances : "EmergencyAccessId"
    Users ||..o{ Stores : "OperatorUserId"
    Stores ||..o{ Products : "StoreId"
    Products ||..o{ InventoryMovements : "ProductId"
    Stores ||..o{ Orders : "StoreId"
    Orders ||--o{ OrderItems : "OrderId (FK)"
    Users ||..o{ Notifications : "RecipientUserId"
    Users ||..o{ AuditLogs : "ActorUserId"
```

Reglas que el diagrama no muestra:
- **Un solo regente activo por mascota:** indice unico filtrado `[IsActive] = 1` en `AttendingVetRelationships.PetId`.
- **Una sola cita activa por horario:** indice unico filtrado `[Status] = 'Booked'` en `Appointments.SlotId`.
- **Un expediente por mascota:** indice unico en `ClinicalRecords.PetId`.
- **Cedula y perfil unicos** entre los no eliminados (indices filtrados en `OwnerProfiles`); correo unico en `Users`.
- **Registros inmutables:** `Consultations`, `Prescriptions`, `Addenda`, `PrescriptionAddenda`, `EmergencyAttendances`, `Vaccinations` y `AuditLogs` no admiten `UPDATE` ni `DELETE` desde la aplicacion.
- **Concurrencia optimista:** `Products.Version` y `AvailabilitySlots.Version`.

---

## 7. Ejecutar el proyecto

Solo hay un proyecto ejecutable: **`VetPlatform.API`** (web y API en el mismo proceso).

Visual Studio: elige el perfil `https` y presiona F5.

Terminal:
```powershell
dotnet run --project src/VetPlatform.API --launch-profile https
```

| Perfil | URL | Entorno | Base de datos |
|---|---|---|---|
| `https` | https://localhost:7221 y http://localhost:5295 | Development | Somee si hay User Secrets; si no, LocalDB |
| `http` | http://localhost:5295 | Development | Igual que `https` |
| `somee` | http://localhost:5299 | Production | Lee `appsettings.Production.json` (administracion y pruebas de publicacion) |

Comprobar que inicio bien:
1. La consola muestra `Now listening on: https://localhost:7221` y `Hosting environment: Development`.
2. https://localhost:7221/health responde `{"status":"ok","database":"ok"}`.
3. https://localhost:7221 muestra la portada.

Publicar manualmente (equivalente a lo que hace el pipeline):
```powershell
dotnet publish src/VetPlatform.API/VetPlatform.API.csproj -c Release -o out
```

---

## 8. Roles y cuentas de prueba

### Roles
| Rol | Descripcion |
|---|---|
| `PetOwner` | Propietario. Es el rol que recibe quien se registra desde la web |
| `AttendingVet` | Veterinario regente: atiende pacientes, registra consultas, recetas, adendas y vacunas |
| `EmergencyVet` | Veterinario de urgencias: acceso temporal a expedientes en emergencias (requiere estar verificado) |
| `ExternalVet` | Veterinario externo: consulta agenda de la clinica |
| `ClinicAdmin` | Administrador de clinica: miembros, horarios y citas de su clinica |
| `StoreOperator` | Operador de tienda del marketplace: productos, inventario y pedidos |
| `PlatformAdmin` | Administrador de la plataforma: crea clinicas, veterinarios y tiendas, consulta auditoria |

`PlatformAdmin` y `ClinicAdmin` no se pueden auto-registrar. Para asignar el primer administrador en la base:
```sql
SET QUOTED_IDENTIFIER ON;
INSERT INTO [UserRoleAssignments] ([Id],[UserId],[Role],[OrganizationId],[GrantedAt],[RevokedAt],[IsDeleted])
VALUES (NEWID(), '<userId>', 'PlatformAdmin', NULL, SYSDATETIMEOFFSET(), NULL, 0);
```

### Cuentas de prueba (`database/TestObjects.sql`)
| Correo | Rol |
|---|---|
| `admin@vetdemo.test` | PlatformAdmin |
| `clinica@vetdemo.test` | ClinicAdmin |
| `dra.solis@vetdemo.test` | AttendingVet |
| `dr.mora@vetdemo.test` | AttendingVet |
| `urgencias@vetdemo.test` | EmergencyVet |
| `maria.lopez@vetdemo.test` | PetOwner |
| `carlos.rojas@vetdemo.test` | PetOwner |
| `ana.vargas@vetdemo.test` | PetOwner |
| `tienda@vetdemo.test` | StoreOperator (Tienda Patitas Manzanillo) |

La contrasena de estas cuentas **no esta en el repositorio**: pidela en el grupo privado.

---

## 9. Paginas web (MVC)

Todas las paginas exigen sesion salvo las marcadas como publicas. Las rutas siguen el patron `/{Controlador}/{Accion}/{id?}`.

### Publicas
| Metodo | Ruta | Descripcion |
|---|---|---|
| GET | `/` | Portada |
| GET | `/health` | Estado de la app y la base (JSON) |
| GET/POST | `/Account/Register` | Registro de propietario |
| GET/POST | `/Account/Login` | Inicio de sesion |
| GET | `/Account/AccessDenied` | Acceso denegado |
| GET | `/Home/Error` | Pagina de error |
| POST | `/Account/Logout` | Cerrar sesion (requiere sesion) |

### Propietario (`PetOwner`)
| Metodo | Ruta | Descripcion |
|---|---|---|
| GET | `/Pets` | Mis mascotas |
| GET/POST | `/Pets/Create` | Registrar mascota |
| GET | `/Pets/Details/{id}` | Ficha, edad, QR e historial clinico |
| GET | `/Pets/{id}/qr` | Imagen SVG del codigo QR |
| GET | `/Pets/{id}/Consultations/{consultationId}` | Detalle de una consulta |
| GET | `/Vaccinations?petId={id}` | Vacunas de la mascota |
| GET | `/PetVet?petId={id}` | Veterinario regente de la mascota |
| POST | `/PetVet/Assign` | Asignar regente (requiere consentimiento) |
| POST | `/PetVet/Revoke` | Revocar regente |
| GET | `/OwnerProfile` | Mi perfil |
| GET/POST | `/OwnerProfile/Create` | Crear perfil |
| GET/POST | `/OwnerProfile/Edit` | Editar perfil |
| GET/POST | `/OwnerProfile/Delete` | Eliminar perfil (borrado logico) |
| GET | `/Appointments` | Agendar cita (filtros: mascota, fecha, motivo, clinica) |
| POST | `/Appointments/Confirm` | Confirmar la cita |
| GET | `/Appointments/Confirmation/{id}` | Comprobante de la cita |
| GET | `/MyAppointments` | Mis citas |
| POST | `/MyAppointments/Cancel/{id}` | Cancelar cita |
| GET/POST | `/MyAppointments/Reschedule/{id}` | Reprogramar cita |
| GET | `/MyReminders` | Recordatorios |
| POST | `/MyReminders/Schedule` | Programar recordatorio de cuidado |
| POST | `/MyReminders/Cancel/{id}` | Cancelar recordatorio |

### Personal de clinica
| Metodo | Ruta | Rol | Descripcion |
|---|---|---|---|
| GET | `/Clinics` | Cualquier usuario autenticado | Busqueda de clinicas: `?q=` nombre o ubicacion, `&service=`, `&disponible=true`, `&page=` (F106) |
| GET | `/Clinics/{id}` | Cualquier usuario autenticado | Perfil: contacto, horario, servicios, profesionales y agendar (F106) |
| GET/POST | `/Clinics/{id}/profile` | Administracion de la clinica | Editar contacto, horario de atencion y servicios (F106) |
| POST | `/Clinics/{clinicId}/availability` | Administracion de la clinica | Publicar horario disponible |
| GET | `/Pets/Patients` | AttendingVet | Mis pacientes |
| GET/POST | `/Pets/NewRecord` | AttendingVet (miembro de clinica activa) | Nuevo expediente: registra la mascota y su expediente unico asociado al dueno (F41) |
| GET/POST | `/ClinicalCare/Create?petId={id}` | AttendingVet | Registrar consulta |
| GET/POST | `/ClinicalCare/Prescription?petId={id}&consultationId={id}` | AttendingVet | Registrar receta |
| GET/POST | `/ClinicalCare/Addendum?petId={id}&consultationId={id}` | AttendingVet | Registrar adenda |
| GET/POST | `/Vaccinations/Create?petId={id}` | AttendingVet | Registrar vacuna |
| GET | `/ClinicAppointments` | PlatformAdmin, ClinicAdmin, AttendingVet, EmergencyVet, ExternalVet | Agenda de la clinica (filtros: clinica, fecha, estado) |
| GET | `/ClinicAppointments/Details/{id}` | Igual | Detalle de cita |
| POST | `/ClinicAppointments/ChangeStatus/{id}` | Igual | Cambiar estado de la cita |
| GET | `/EmergencyCare?code={qr}` | EmergencyVet | Urgencias: identificar mascota por QR (resumen mínimo) |
| POST | `/EmergencyCare/RequestAccess` | EmergencyVet verificado | Solicitar acceso urgente temporal (motivo obligatorio) |
| GET/POST | `/EmergencyCare/Attend/{accessId}` | EmergencyVet (dueño del acceso vigente) | Registrar atención de urgencia |
| GET | `/Reports` | PlatformAdmin | Tablero de indicadores: citas atendidas, pendientes y mascotas activas (PBI #60) |
| GET | `/Reports/Attentions?from=&to=&vetId=&species=` | PlatformAdmin | Reporte de atenciones por periodo (PBI #59) |
| GET | `/Reports/Export?from=&to=&vetId=&species=` | PlatformAdmin | Exportar el reporte a CSV |
| GET/POST | `/ClinicAdministration/Create` | PlatformAdmin | Crear clinica |
| GET/POST | `/ClinicAdministration/CreateVet` | PlatformAdmin | Crear cuenta de veterinario |
| GET | `/ClinicAdministration/Members?clinicId={id}` | PlatformAdmin, ClinicAdmin | Miembros de la clinica |
| POST | `/ClinicAdministration/AddMember` | PlatformAdmin, ClinicAdmin | Agregar miembro |
| POST | `/ClinicAdministration/RemoveMember` | PlatformAdmin, ClinicAdmin | Quitar miembro |

### Marketplace (Feature #16)
| Metodo | Ruta | Rol | Descripcion |
|---|---|---|---|
| GET | `/StoreAdministration` | PlatformAdmin | Tiendas registradas; suspender o reactivar (M1) |
| GET/POST | `/StoreAdministration/Create` | PlatformAdmin | Crear tienda y la cuenta de su operador (M1) |
| POST | `/StoreAdministration/SetStatus/{id}` | PlatformAdmin | Suspender o reactivar una tienda (M1) |
| GET | `/StoreManagement` | StoreOperator | Mis tiendas (redirige a la tienda si solo hay una) |
| GET | `/StoreManagement/Products?storeId={id}` | StoreOperator | Productos con stock en bodega, reservado y disponible (M2) |
| GET/POST | `/StoreManagement/CreateProduct?storeId={id}`, `/StoreManagement/EditProduct/{id}` | StoreOperator | Crear o editar producto (M2) |
| POST | `/StoreManagement/Publish` | StoreOperator | Publicar o despublicar (M2) |
| GET/POST | `/StoreManagement/Inventory/{id}` | StoreOperator | Movimientos de inventario e historial (M3) |
| GET | `/StoreOrders?storeId={id}`, `/StoreOrders/Details/{id}` | StoreOperator | Pedidos de la tienda (M5) |
| POST | `/StoreOrders/Accept/{id}`, `/StoreOrders/Reject/{id}`, `/StoreOrders/SetStatus/{id}` | StoreOperator | Aceptar, rechazar (con motivo) o avanzar un pedido (M5) |
| GET | `/Marketplace`, `/Marketplace/Store/{id}` | PetOwner | Tiendas activas y catálogo (M4) |
| POST | `/Marketplace/Order/{id}` | PetOwner | Hacer pedido (M4) |
| GET | `/MyOrders`, `/MyOrders/Details/{id}` | PetOwner | Mis pedidos (M6) |
| POST | `/MyOrders/Cancel/{id}` | PetOwner | Cancelar pedido pendiente (M6) |

---

## 10. Endpoints de la API REST

Todos los endpoints estan bajo `/api`, intercambian JSON y exigen sesion. Los errores se devuelven como `ProblemDetails`.

**Autenticacion de la API:** la API usa la misma cookie de sesion que la web. Primero se inicia sesion en `/Account/Login`; luego las llamadas incluyen esa cookie. Por el filtro antifalsificacion global, los `POST`, `PUT` y `DELETE` tambien deben enviar el token antiforgery (header `RequestVerificationToken`). Sin sesion la respuesta es una redireccion a `/Account/Login`; sin el rol requerido, a `/Account/AccessDenied`.

### Clinicas y regentes
| Metodo | Ruta | Rol | Descripcion |
|---|---|---|---|
| POST | `/api/clinics` | PlatformAdmin | Crear clinica (201) |
| GET | `/api/clinics/{id}` | Autenticado | Obtener clinica |
| POST | `/api/clinics/{id}/members` | ClinicAdmin, PlatformAdmin | Agregar miembro. Cuerpo: `{ "userId" }` |
| DELETE | `/api/clinics/{id}/members/{userId}` | ClinicAdmin, PlatformAdmin | Quitar miembro |
| POST | `/api/clinics/{id}/attending-vet` | PetOwner | Asignar veterinario regente. Cuerpo: `{ "petId", "vetUserId" }` |
| DELETE | `/api/pets/{petId}/attending-vet` | PetOwner | Revocar veterinario regente |

### Expediente clinico
| Metodo | Ruta | Rol | Descripcion |
|---|---|---|---|
| POST | `/api/consultations` | AttendingVet | Registrar consulta (201) |
| GET | `/api/consultations/{id}` | Autenticado con acceso al expediente | Obtener consulta |
| POST | `/api/consultations/{id}/addenda` | AttendingVet | Agregar adenda. Cuerpo: `{ "reason", "content" }` |
| POST | `/api/prescriptions` | AttendingVet | Registrar receta (201) |
| GET | `/api/prescriptions/{id}` | Autenticado con acceso al expediente | Obtener receta |
| POST | `/api/prescriptions/{id}/addenda` | AttendingVet | Agregar adenda a receta. Cuerpo: `{ "reason", "content" }` |

### Emergencias
| Metodo | Ruta | Rol | Descripcion |
|---|---|---|---|
| GET | `/api/emergency/resolve/{qrOrId}` | AttendingVet, EmergencyVet, ExternalVet | Resolver mascota por QR o id |
| POST | `/api/emergency/access` | EmergencyVet verificado | Solicitar acceso de emergencia (201) |
| POST | `/api/emergency/attendance` | EmergencyVet verificado | Registrar atencion de emergencia (201) |

### Agenda y recordatorios
| Metodo | Ruta | Rol | Descripcion |
|---|---|---|---|
| POST | `/api/availability` | ClinicAdmin, PlatformAdmin | Crear horario disponible (201) |
| GET | `/api/availability?clinicId=&vetId=&date=` | Autenticado | Consultar horarios disponibles |
| POST | `/api/appointments` | PetOwner | Reservar cita (201) |
| GET | `/api/appointments?petId=` | Autenticado | Citas de una mascota |
| DELETE | `/api/appointments/{id}` | Autenticado (duenio) | Cancelar cita |
| GET | `/api/reminders` | Autenticado | Mis recordatorios |
| POST | `/api/care-schedules` | Autenticado | Programar cuidado / recordatorio (201) |
| DELETE | `/api/care-schedules/{id}` | Autenticado | Cancelar cuidado programado |

### Marketplace
| Metodo | Ruta | Rol | Descripcion |
|---|---|---|---|
| POST | `/api/stores` | PlatformAdmin | Crear tienda (201) |
| POST | `/api/products` | StoreOperator | Crear producto (201) |
| GET | `/api/products?storeId=` | Autenticado | Listar productos de una tienda |
| PUT | `/api/products/{id}` | StoreOperator | Actualizar producto. Cuerpo: `{ "name", "description", "price" }` |
| POST | `/api/products/{id}/publish` | StoreOperator | Publicar producto |
| POST | `/api/products/{id}/unpublish` | StoreOperator | Despublicar producto |
| POST | `/api/inventory/movements` | StoreOperator | Registrar movimiento de inventario (201) |
| POST | `/api/orders` | PetOwner | Crear pedido (201). Header opcional `Idempotency-Key` |
| GET | `/api/orders/{id}` | Autenticado | Obtener pedido |
| POST | `/api/orders/{id}/accept` | StoreOperator | Aceptar pedido |
| POST | `/api/orders/{id}/reject` | StoreOperator | Rechazar pedido. Cuerpo: `{ "reason" }` (obligatorio) |
| POST | `/api/orders/{id}/status` | StoreOperator | Cambiar estado. Cuerpo: `{ "status" }` |

### Auditoria
| Metodo | Ruta | Rol | Descripcion |
|---|---|---|---|
| GET | `/AuditHistory?resourceType=&resourceId=&page=` | PlatformAdmin | Historial MVC de operaciones, filtros por recurso y hora de Costa Rica (T12) |
| GET | `/api/audit?resourceType=&resourceId=&from=&...` | PlatformAdmin | Buscar registros de auditoria (paginado) |

Los cuerpos de los `POST` de creacion corresponden a los commands de `src/VetPlatform.Application/Features/*/*Commands.cs` (por ejemplo `RegisterConsultationCommand`, `BookAppointmentCommand`, `CreateOrderCommand`).

---

## 11. Pruebas automatizadas

```powershell
dotnet test
```
Las pruebas no usan Somee: las de servicios corren en SQLite en memoria y las web levantan la app completa con SQLite.

| Proyecto | Tipo | Resultado esperado |
|---|---|---|
| `tests/VetPlatform.Application.Tests` | Pruebas de servicios: clinico, emergencias, agenda, recordatorios, marketplace, clinicas, auditoria, regencia, registro de propietarios, migraciones | `Passed! - Failed: 0, Passed: 187` |
| `tests/VetPlatform.Web.Tests` | Integracion web: navegacion, flujos completos, citas, historial clinico, urgencias, reportes, marketplace, clinicas, seguridad (doble envio, limite de intentos, cabeceras), paginas de error, health check | `Passed! - Failed: 0, Passed: 136` |

Los nombres de las pruebas siguen los criterios de aceptacion (`CA01_...`, `M4_...`, `T16_CA05_...`), asi que filtrar por el ID del PBI muestra su evidencia.

Filtrar por grupo:
```powershell
dotnet test --filter "FullyQualifiedName~ClinicalHistory"
dotnet test --filter "FullyQualifiedName~DatabaseIntegrationTests"
```

Contra SQL Server real (LocalDB): cada prueba crea una base temporal, aplica las migraciones y la borra al terminar.
```powershell
$env:VETPLATFORM_TEST_SQLSERVER = 'Server=(localdb)\MSSQLLocalDB;Trusted_Connection=True;TrustServerCertificate=True'
dotnet test tests/VetPlatform.Application.Tests
Remove-Item Env:VETPLATFORM_TEST_SQLSERVER
```
No apuntes esta variable a Somee: las pruebas crean y borran bases.

**Integracion continua:** [`.github/workflows/tests.yml`](.github/workflows/tests.yml) corre en cada push y en cada PR a `main`: la suite completa sobre SQLite y la de servicios sobre SQL Server 2022 (contenedor) aplicando las migraciones reales. Los `.trx` quedan como artefactos.

Pruebas manuales: [`GUIA-PRUEBAS-MANUALES.md`](GUIA-PRUEBAS-MANUALES.md).

---

## 12. Despliegue (CI/CD a Somee)

Archivo: [`.github/workflows/deploy.yml`](.github/workflows/deploy.yml). Se ejecuta en cada push a `main` y manualmente desde la pestana *Actions* (`workflow_dispatch`). Nunca corren dos despliegues a la vez.

Pasos:
1. Checkout y .NET 8.
2. `dotnet publish src/VetPlatform.API/VetPlatform.API.csproj -c Release -o out`.
3. Sube `app_offline.htm` por FTP para detener la app en IIS (libera las DLL).
4. Sube `out/` a `/www.ManzanilloUHNET.somee.com/` con `SamKirkland/FTP-Deploy-Action`.
5. Borra `app_offline.htm` (se ejecuta aunque un paso anterior falle).

No se suben ni se borran en el servidor: `appsettings.Development.json`, `appsettings.Production.json`, `appsettings.Production.example.json`, archivos `.pdb`, `.git*` y `README*`.

### Secrets del repositorio (Settings > Secrets and variables > Actions)
| Secret | Contenido |
|---|---|
| `FTP_SERVER` | Servidor FTP de Somee |
| `FTP_USER` | Usuario FTP |
| `FTP_PASS` | Contrasena FTP |

### Configuracion en el servidor
`appsettings.Production.json` vive **solo en Somee**, junto a las DLL. Se crea una vez a partir de `src/VetPlatform.API/appsettings.Production.example.json`:
```json
{
  "ConnectionStrings": { "DefaultConnection": "<connection string de Somee>" },
  "Jwt": { "Key": "<clave aleatoria de 32+ caracteres>" }
}
```
Generar una clave aleatoria en PowerShell:
```powershell
[Convert]::ToBase64String((1..48 | ForEach-Object { Get-Random -Maximum 256 }))
```
Despues de cada despliegue, verifica http://manzanillouhnet.somee.com/health.

---

## 13. Solucion de problemas

| Sintoma | Causa probable | Solucion |
|---|---|---|
| `/health` responde 503 `"database":"unreachable"` | La app no llega a la base | Revisa la consola o los logs; verifica el connection string |
| `Login failed for user '...'` | Contrasena del login SQL incorrecta o cambiada | Copia de nuevo el connection string del `.txt` mas reciente |
| `A network-related or instance-specific error` | Servidor mal copiado, sin internet o puerto 1433 bloqueado | Verifica `data source=...mssql.somee.com` y prueba otra red |
| `Keyword not supported` | Connection string cortado o con comillas sobrantes | Pegalo en una sola linea, entre comillas simples en PowerShell |
| La contrasena con `$` llega cortada | PowerShell interpreto `$...` (comillas dobles) | Usa comillas simples o *Manage User Secrets* |
| `Falta ConnectionStrings:DefaultConnection` | Production sin configuracion | Usa el perfil `https`/`http` o crea `appsettings.Production.json` |
| `Jwt:Key debe tener al menos 32 caracteres` | Falta la clave JWT en Production | Agrega `Jwt:Key` en `appsettings.Production.json` |
| La app usa LocalDB y no Somee | No hay User Secrets | `dotnet user-secrets list --project src/VetPlatform.API` y repite 5.3 |
| `Cannot open database "VetPlatform"` | No se creo la base local | `dotnet ef database update -p src/VetPlatform.Infrastructure -s src/VetPlatform.API` |
| `Invalid object name 'Users'` | El esquema no existe en esa base | En LocalDB, `dotnet ef database update`; en Somee, avisa al administrador |
| `dotnet ef` no se reconoce | Falta la herramienta EF | `dotnet tool install --global dotnet-ef --version 8.0.8` |
| `The current .NET SDK does not support targeting .NET 8.0` | Falta el SDK 8 | Instala el .NET 8 SDK |
| `MSB3027`/`MSB3021` archivo bloqueado | La app sigue ejecutandose | Detenla (Shift+F5) y vuelve a compilar |
| Falla `Migrations_snapshot_matches_the_current_model` | Entidad cambiada sin migracion | Crea la migracion (seccion 6.4) |
| Error 1934 `QUOTED_IDENTIFIER` al insertar a mano | Tablas con indices filtrados | Empieza el script con `SET QUOTED_IDENTIFIER ON;` (`sqlcmd -I`) |
| Acentos raros despues de `sqlcmd` (ej. `JosÃ©`) | Archivo leido como ANSI | Los scripts ya llevan BOM UTF-8; si usas otro archivo agrega `-f 65001`. Para reparar datos ya danados: `database/RepairMojibake.sql` |
| El sitio muestra "Actualizando, vuelve en un minuto" | Despliegue en curso o fallido a medias | Espera; si persiste, revisa la ejecucion en *Actions* y borra `app_offline.htm` por FTP |
| `POST` a la API devuelve 400 | Falta el token antiforgery | Envia el header `RequestVerificationToken` |

---

## 14. Decisiones de diseno

- **Denegacion por defecto:** toda peticion exige autenticacion; la autorizacion por recurso (duenio, regente activo, acceso de emergencia vigente) esta en `ClinicalAccessGuard`.
- **Inmutabilidad clinica:** consultas, recetas, adendas, atenciones de emergencia y auditoria no se modifican ni se eliminan; `AppDbContext` lo impide. Las correcciones se registran como adendas.
- **Regente unico:** indice unico filtrado (`[IsActive] = 1`) mas revocacion transaccional del anterior.
- **Stock y agenda:** tokens de concurrencia optimista (`Version`) y transacciones explicitas.
- **Borrado logico:** las entidades usan `IsDeleted`; el perfil de propietario se elimina de forma logica.
- **Auditoria:** solo metadatos, nunca contenido clinico; los 401 y 403 se auditan automaticamente.
- **Notificaciones:** un servicio en segundo plano (`NotificationDispatcherHostedService`) revisa la cola cada 30 segundos, con 5 intentos como maximo. El proveedor actual (`LoggingNotificationSender`) entrega dentro de la app; para correo o SMS hay que implementar `INotificationSender`.
- **Hora de Costa Rica:** fechas guardadas en UTC y mostradas en UTC-6; los filtros por dia usan el dia local.
- **Envio unico:** `site.js` bloquea el segundo envio de un formulario POST (doble clic). Los botones `.btn-danger` (cancelar cita o pedido, revocar regente, retirar integrante, suspender tienda) piden confirmacion antes de enviar. Ademas, en el servidor: clave de idempotencia en pedidos, indice unico por horario en citas, correo unico en registro y deteccion de mascotas duplicadas.
- **Seguridad web:** sin SQL armado a mano (solo EF Core parametrizado), Razor codifica toda la salida, antiforgery global, `[Bind]` explicito en cada formulario, limite de intentos en login y registro, cabeceras anti-clickjacking y retorno de login solo a URLs locales. Una mascota ajena o inexistente responde el mismo 404 ("Mascota no encontrada"), sin revelar cuales existen.

### Reglas de negocio principales
- **Citas:** solo horarios futuros, libres, de clinicas activas y veterinarios con membresia vigente. Reprogramar conserva el id de la cita, libera el horario anterior y reemplaza los recordatorios en una transaccion. La agenda permite Completada/Ausente solo desde la hora de inicio.
- **Regencia:** el dueno asigna con consentimiento explicito un veterinario verificado de una clinica activa. Cambiar o revocar quita el acceso anterior sin borrar historial.
- **Expediente:** misma mascota = mismo dueno, nombre y especie (sin distinguir mayusculas ni espacios). El veterinario solo crea expedientes si esta verificado, activo y es miembro de una clinica activa.
- **Emergencias:** el QR solo revela un resumen minimo. El acceso temporal exige motivo (10+ caracteres), dura `EmergencyAccess:DefaultExpiryMinutes` (120) y notifica al dueno; la atencion notifica al dueno y al regente.
- **Marketplace:** el pedido reserva stock (todo o nada) con precios tomados de la base. Estados: Pendiente → Aceptado → En preparacion → Entregado; Rechazado solo desde Pendiente y con motivo; el comprador cancela solo si esta Pendiente. Entregar descuenta de bodega. Montos en colones.
- **Reportes:** "atencion" = consulta confirmada o atencion de urgencia; citas atendidas = `Completed`, pendientes = `Booked`. El CSV neutraliza formulas.

### Limites conocidos
- Un tramo de horario por dia en el perfil de la clinica (sin horarios partidos); "cercanos" se resuelve por texto, sin geolocalizacion.
- Dos altas de expediente identicas y simultaneas podrian saltarse la deteccion de duplicados (`shortcut:` en `ClinicalService`); la solucion seria un indice unico filtrado `(OwnerId, Name, Species)`.
- Un propietario puede reservar stock con pedidos pendientes hasta que el operador los rechace.
- Consultas, recetas, adendas y vacunas no tienen clave de idempotencia en el servidor: el doble clic se frena en el navegador, pero un reenvio manual del formulario crearia un duplicado.
- En celular, las tablas anchas (agenda de la clinica, productos, auditoria) se desplazan dentro de su recuadro; no tienen version en tarjetas.
- Algunos controladores MVC (`AppointmentsController`, `ClinicAdministrationController`, `PetVetController`) consultan `AppDbContext` directamente en vez de pasar por un servicio de Application.

---

## 15. Documentacion adicional

| Archivo | Contenido |
|---|---|
| [`GUIA-PRUEBAS-MANUALES.md`](GUIA-PRUEBAS-MANUALES.md) | Pruebas manuales paso a paso por rol, seguridad, responsive y accesibilidad |
| [`database/`](database) | Scripts SQL de esquema, datos de prueba y actualizaciones de Somee (ver seccion 6.3) |

**Convencion de commits:** el identificador oficial de un work item es su ID de Azure Boards. Todo commit y PR lo referencia con `AB#N` (por ejemplo `AB#22 agrega gestion de citas`), porque los titulos `PBI-NN` se repiten entre series del tablero.

---

## 16. Integrantes

- Miguel Angel Arias Duran - [winflip27](https://github.com/winflip27)
- Alois Johann Buschor Obando - [ajbuschor](https://github.com/ajbuschor)
- Dilan Alexis Duran Diaz - [ddurandiaz3d](https://github.com/ddurandiaz3d)
- Yudi Mariel Fallas Calderon - [yfallas02](https://github.com/yfallas02)
- Santiago Fonseca Chinchilla - [Siggy1604](https://github.com/Siggy1604)
- Mavio Sebastian Ramirez Segnini - [Mavio2006](https://github.com/Mavio2006)
- Daniel Sanchez Azofeifa - [danisanchez23](https://github.com/danisanchez23)
- Sebastian Vega Castillo - [Sebas10CR](https://github.com/Sebas10CR)
- Anthony Emanuel Villalobos Hidalgo - [Tonysk8cr](https://github.com/Tonysk8cr)

Licencia: ver [`LICENSE`](LICENSE).
