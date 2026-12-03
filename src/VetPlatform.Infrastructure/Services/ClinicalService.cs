using FluentValidation;
using VetPlatform.Application.Common;
using VetPlatform.Application.Features.Audit;
using VetPlatform.Application.Features.Clinical;
using VetPlatform.Domain.Entities.Audit;
using VetPlatform.Domain.Entities.Clinical;
using VetPlatform.Domain.Enums;
using VetPlatform.Domain.Interfaces.Repositories;

namespace VetPlatform.Infrastructure.Services;

public class ClinicalService : IClinicalService
{
    private readonly IPetRepository _pets;
    private readonly IClinicalRecordRepository _records;
    private readonly IConsultationRepository _consultations;
    private readonly IPrescriptionRepository _prescriptions;
    private readonly IEmergencyAttendanceRepository _emergencyAttendances;
    private readonly ClinicalAccessGuard _guard;
    private readonly IAuditService _audit;
    private readonly INotificationService _notifications;
    private readonly ICurrentUserService _user;
    private readonly IUnitOfWork _uow;
    private readonly TimeProvider _time;
    private readonly IValidator<CreatePetCommand> _petValidator;
    private readonly IValidator<RegisterConsultationCommand> _consultationValidator;
    private readonly IValidator<RegisterPrescriptionCommand> _prescriptionValidator;
    private readonly IUserRepository _users;
    private readonly IOwnerProfileRepository _ownerProfiles;
    private readonly IClinicRepository _clinics;
    private readonly IAttendingVetRelationshipRepository _relationships;

    public ClinicalService(IPetRepository pets, IClinicalRecordRepository records, IConsultationRepository consultations,
        IPrescriptionRepository prescriptions, IEmergencyAttendanceRepository emergencyAttendances, ClinicalAccessGuard guard,
        IAuditService audit, INotificationService notifications, ICurrentUserService user, IUnitOfWork uow, TimeProvider time,
        IValidator<CreatePetCommand> petValidator, IValidator<RegisterConsultationCommand> consultationValidator,
        IValidator<RegisterPrescriptionCommand> prescriptionValidator, IUserRepository users, IOwnerProfileRepository ownerProfiles,
        IClinicRepository clinics, IAttendingVetRelationshipRepository relationships)
    {
        _pets = pets; _records = records; _consultations = consultations; _prescriptions = prescriptions;
        _emergencyAttendances = emergencyAttendances; _guard = guard; _audit = audit; _notifications = notifications;
        _user = user; _uow = uow; _time = time; _petValidator = petValidator; _consultationValidator = consultationValidator;
        _prescriptionValidator = prescriptionValidator; _users = users; _ownerProfiles = ownerProfiles; _clinics = clinics;
        _relationships = relationships;
    }

    private const string DuplicateMessage = "Ya existe un expediente para esta mascota (mismo dueño, nombre y especie).";

    private Guid Actor => _user.UserId ?? Guid.Empty;

    private async Task<Result<T>> DenyAsync<T>(string resourceType, Guid resourceId, AuditAction action = AuditAction.AccessDenied, CancellationToken ct = default)
    {
        await _audit.LogAsync(Actor, action, resourceType, resourceId.ToString(), _user.OrganizationId, AuditLog.Results.Denied, null, ct);
        return Result<T>.Forbidden("No tiene autorización sobre este expediente.");
    }

    public async Task<Result<IReadOnlyList<PetDto>>> GetMyPetsAsync(CancellationToken ct = default)
    {
        if (_user.UserId is not { } actor)
            return Result<IReadOnlyList<PetDto>>.Fail(ErrorType.Unauthorized, "Debe iniciar sesión.");
        var pets = await _pets.GetByOwnerAsync(actor, ct);
        return Result<IReadOnlyList<PetDto>>.Ok(pets.Select(p => p.ToDto()).ToList());
    }

    public async Task<Result<IReadOnlyList<PetDto>>> GetMyPatientsAsync(CancellationToken ct = default)
    {
        if (_user.UserId is not { } actor || !_user.IsInRole(UserRole.AttendingVet))
            return Result<IReadOnlyList<PetDto>>.Forbidden("Solo el médico veterinario puede consultar sus pacientes.");
        var pets = await _pets.GetByAttendingVetAsync(actor, ct);
        return Result<IReadOnlyList<PetDto>>.Ok(pets.Select(p => p.ToDto()).ToList());
    }

    public async Task<Result<PetDto>> CreatePetAsync(CreatePetCommand cmd, CancellationToken ct = default)
    {
        if (_user.UserId is not { } actor || !_user.IsInRole(UserRole.PetOwner) || cmd.OwnerId != actor)
            return Result<PetDto>.Forbidden("Solo el tutor puede registrar sus mascotas.");
        var v = await _petValidator.ValidateAsync(cmd, ct);
        if (!v.IsValid) return Result<PetDto>.Invalid(v.Errors.Select(e => e.ErrorMessage).ToArray());
        if (await _pets.ExistsForOwnerAsync(actor, cmd.Name, cmd.Species, ct)) return Result<PetDto>.Conflict(DuplicateMessage);

        var pet = await AddPetWithRecordAsync(actor, cmd, _time.GetUtcNow(), ct);
        await _uow.SaveChangesAsync(ct);
        await _audit.LogAsync(actor, AuditAction.Create, "Pet", pet.Id.ToString(), null, AuditLog.Results.Allowed, null, ct);
        return Result<PetDto>.Ok(pet.ToDto());
    }

    public async Task<Result<PetDto>> RegisterClinicalRecordAsync(RegisterClinicalRecordCommand cmd, CancellationToken ct = default)
    {
        // CA05: solo un médico veterinario verificado, activo e integrante vigente de una clínica activa.
        if (_user.UserId is not { } actor || !_user.IsInRole(UserRole.AttendingVet))
            return await DenyAsync<PetDto>("ClinicalRecord", Guid.Empty, ct: ct);
        var vet = await _users.GetWithRolesAsync(actor, ct);
        var clinicId = vet is { IsVerified: true, IsSuspended: false } && vet.HasRole(UserRole.AttendingVet)
            ? await _clinics.GetActiveClinicIdForMemberAsync(actor, ct) : null;
        if (vet is null || clinicId is null) return await DenyAsync<PetDto>("ClinicalRecord", Guid.Empty, ct: ct);

        // CA03: nombre, especie y dueño obligatorios (mismas reglas de mascota que el alta del tutor).
        var errors = new List<string>();
        var lookup = cmd.OwnerLookup?.Trim() ?? "";
        if (lookup.Length == 0) errors.Add("El dueño es obligatorio: indique su cédula o correo.");
        else if (lookup.Length > 256) errors.Add("La cédula o correo no puede exceder 256 caracteres.");
        if (!cmd.OwnerConsent) errors.Add("Debe confirmar que el dueño autoriza su acceso al expediente.");
        var petCmd = new CreatePetCommand(Guid.Empty, cmd.Name ?? "", cmd.Species ?? "", cmd.Breed, cmd.BirthDate);
        errors.AddRange((await _petValidator.ValidateAsync(petCmd, ct)).Errors.Select(e => e.ErrorMessage));
        if (errors.Count > 0) return Result<PetDto>.Invalid(errors.ToArray());

        // CA02: el expediente siempre queda asociado a un dueño registrado y activo.
        var ownerId = lookup.Contains('@')
            ? (await _users.GetByEmailAsync(lookup, ct))?.Id
            : (await _ownerProfiles.GetByIdentificationAsync(lookup, ct))?.UserId;
        var owner = ownerId is { } id ? await _users.GetWithRolesAsync(id, ct) : null;
        if (owner is null || owner.IsSuspended || !owner.HasRole(UserRole.PetOwner))
        {
            // Audited so repeated probing of cédulas/correos is visible; the looked-up value itself is not stored (PII).
            await _audit.LogAsync(actor, AuditAction.AccessDenied, "OwnerLookup", Guid.Empty.ToString(), clinicId, AuditLog.Results.Denied, "owner-not-found", ct);
            return Result<PetDto>.Invalid("No existe un dueño registrado y activo con esa cédula o correo.");
        }

        // CA04 / T45: un único expediente por mascota.
        // shortcut: dos envíos idénticos simultáneos podrían pasar este chequeo; si ocurre, agregar índice único filtrado (OwnerId, Name, Species).
        if (await _pets.ExistsForOwnerAsync(owner.Id, petCmd.Name, petCmd.Species, ct))
            return Result<PetDto>.Conflict(DuplicateMessage);

        var pet = await _uow.ExecuteInTransactionAsync(async () =>
        {
            var now = _time.GetUtcNow();
            var p = await AddPetWithRecordAsync(owner.Id, petCmd, now, ct);
            await _relationships.AddAsync(new AttendingVetRelationship { PetId = p.Id, VetUserId = actor, ClinicId = clinicId, EstablishedAt = now, IsActive = true }, ct);
            await _notifications.EnqueueAsync(owner.Id, "Expediente registrado",
                $"{vet.FullName} registró el expediente de {p.Name} y quedó como su veterinario regente. Puede revocar ese acceso desde Mis mascotas.", p.Id, "Pet", ct);
            await _uow.SaveChangesAsync(ct);
            return p;
        }, ct);
        await _audit.LogAsync(actor, AuditAction.Create, "ClinicalRecord", pet.Id.ToString(), clinicId, AuditLog.Results.Allowed, $"owner={owner.Id}", ct);
        return Result<PetDto>.Ok(pet.ToDto());
    }

    private async Task<Pet> AddPetWithRecordAsync(Guid ownerId, CreatePetCommand cmd, DateTimeOffset now, CancellationToken ct)
    {
        var pet = new Pet { OwnerId = ownerId, Name = cmd.Name.Trim(), Species = cmd.Species.Trim(),
            Breed = string.IsNullOrWhiteSpace(cmd.Breed) ? null : cmd.Breed.Trim(),
            BirthDate = cmd.BirthDate,
            QrCode = Pet.GenerateOpaqueQrCode(), CreatedAt = now };
        await _pets.AddAsync(pet, ct);
        await _records.AddAsync(new ClinicalRecord { PetId = pet.Id, CreatedAt = now }, ct);
        return pet;
    }

    public async Task<Result<PetDto>> GetPetAsync(Guid petId, CancellationToken ct = default)
    {
        var pet = await _pets.GetByIdAsync(petId, ct);
        if (pet == null) return Result<PetDto>.NotFound("Mascota no encontrada.");
        if (await _guard.GetReadAccessAsync(pet, Actor, _user.Roles, ct) == ClinicalAccessLevel.None) return await DenyAsync<PetDto>("Pet", petId, ct: ct);
        await _audit.LogAsync(Actor, AuditAction.Read, "Pet", petId.ToString(), _user.OrganizationId, AuditLog.Results.Allowed, null, ct);
        return Result<PetDto>.Ok(pet.ToDto());
    }

    public async Task<Result<ClinicalRecordDto>> GetHistoryAsync(Guid petId, CancellationToken ct = default)
    {
        var pet = await _pets.GetByIdAsync(petId, ct);
        if (pet == null) return Result<ClinicalRecordDto>.NotFound("Mascota no encontrada.");
        var level = await _guard.GetReadAccessAsync(pet, Actor, _user.Roles, ct);
        if (level == ClinicalAccessLevel.None) return await DenyAsync<ClinicalRecordDto>("ClinicalRecord", petId, ct: ct);
        var record = await _records.GetFullHistoryAsync(petId, ct);
        if (record == null) return Result<ClinicalRecordDto>.NotFound("Expediente no encontrado.");
        var emergencies = await _emergencyAttendances.GetByClinicalRecordAsync(record.Id, ct);
        await _audit.LogAsync(Actor, AuditAction.Read, "ClinicalRecord", record.Id.ToString(), _user.OrganizationId, AuditLog.Results.Allowed, $"via={level}", ct);
        return Result<ClinicalRecordDto>.Ok(new ClinicalRecordDto(record.Id, record.PetId, record.CreatedAt,
            record.Consultations.OrderByDescending(c => c.AttendanceDate).ThenByDescending(c => c.RegistrationDate).ThenBy(c => c.Id).Select(c => c.ToDto()).ToList(),
            emergencies.OrderByDescending(e => e.AttendanceDate).Select(e => new EmergencyAttendanceSummaryDto(e.Id, e.VetUserId, e.AttendanceDate, e.Findings, e.Actions, e.Instructions)).ToList()));
    }

    public async Task<Result<ConsultationDto>> RegisterConsultationAsync(RegisterConsultationCommand cmd, CancellationToken ct = default)
    {
        var v = await _consultationValidator.ValidateAsync(cmd, ct);
        if (!v.IsValid) return Result<ConsultationDto>.Invalid(v.Errors.Select(e => e.ErrorMessage).ToArray());
        var record = await _records.GetByIdAsync(cmd.ClinicalRecordId, ct);
        if (record == null) return Result<ConsultationDto>.NotFound("Expediente no encontrado.");
        if (cmd.VetUserId != Actor || !await _guard.CanWriteAsAttendingVetAsync(record.PetId, Actor, _user.Roles, ct))
            return await DenyAsync<ConsultationDto>("Consultation", record.Id, ct: ct);

        var c = new Consultation
        {
            ClinicalRecordId = record.Id, VetUserId = Actor, AttendanceDate = cmd.AttendanceDate, RegistrationDate = _time.GetUtcNow(),
            Notes = cmd.Notes, Instructions = cmd.Instructions, Status = ConsultationStatus.Confirmed, SourceType = Consultation.SourceTypes.Routine,
        };
        await _consultations.AddAsync(c, ct);
        var pet = await _pets.GetByIdAsync(record.PetId, ct);
        if (pet != null)
            await _notifications.EnqueueAsync(pet.OwnerId, "Nueva consulta registrada", $"Se registró una consulta para {pet.Name}.", c.Id, "Consultation", ct);
        await _uow.SaveChangesAsync(ct);
        await _audit.LogAsync(Actor, AuditAction.Create, "Consultation", c.Id.ToString(), _user.OrganizationId, AuditLog.Results.Allowed, null, ct);
        return Result<ConsultationDto>.Ok(c.ToDto());
    }

    public Task<Result<ConsultationDto>> GetConsultationAsync(Guid id, CancellationToken ct = default) =>
        GetConsultationCoreAsync(id, null, ct);

    public Task<Result<ConsultationDto>> GetPetConsultationAsync(Guid petId, Guid consultationId, CancellationToken ct = default) =>
        GetConsultationCoreAsync(consultationId, petId, ct);

    private async Task<Result<ConsultationDto>> GetConsultationCoreAsync(Guid id, Guid? expectedPetId, CancellationToken ct)
    {
        var c = await _consultations.GetWithDetailsAsync(id, ct);
        if (c == null) return Result<ConsultationDto>.NotFound("Consulta no encontrada.");
        var record = await _records.GetByIdAsync(c.ClinicalRecordId, ct);
        var pet = record == null ? null : await _pets.GetByIdAsync(record.PetId, ct);
        if (pet == null || await _guard.GetReadAccessAsync(pet, Actor, _user.Roles, ct) == ClinicalAccessLevel.None)
            return await DenyAsync<ConsultationDto>("Consultation", id, ct: ct);
        // Never show a consultation under a different patient than the one it belongs to.
        if (expectedPetId is { } petId && pet.Id != petId)
            return Result<ConsultationDto>.NotFound("La consulta no pertenece a este paciente.");
        await _audit.LogAsync(Actor, AuditAction.Read, "Consultation", id.ToString(), _user.OrganizationId, AuditLog.Results.Allowed, null, ct);
        return Result<ConsultationDto>.Ok(c.ToDto());
    }

    public async Task<Result<AddendumDto>> AddAddendumAsync(AddAddendumCommand cmd, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(cmd.Reason) || string.IsNullOrWhiteSpace(cmd.Content))
            return Result<AddendumDto>.Invalid("Motivo y contenido de la adenda son obligatorios.");
        var c = await _consultations.GetByIdAsync(cmd.ConsultationId, ct);
        if (c == null) return Result<AddendumDto>.NotFound("Consulta no encontrada.");
        var record = await _records.GetByIdAsync(c.ClinicalRecordId, ct);
        if (record == null || !await _guard.CanWriteAsAttendingVetAsync(record.PetId, Actor, _user.Roles, ct))
            return await DenyAsync<AddendumDto>("Consultation", c.Id, ct: ct);

        // Correction = new addendum. The original consultation is never modified.
        var a = new Addendum { ConsultationId = c.Id, AuthorUserId = Actor, Reason = cmd.Reason, Content = cmd.Content, CreatedAt = _time.GetUtcNow() };
        await _consultations.AddAddendumAsync(a, ct);
        await _uow.SaveChangesAsync(ct);
        await _audit.LogAsync(Actor, AuditAction.Create, "Addendum", a.Id.ToString(), _user.OrganizationId, AuditLog.Results.Allowed, $"consultation={c.Id}", ct);
        return Result<AddendumDto>.Ok(a.ToDto());
    }

    public async Task<Result<PrescriptionDto>> RegisterPrescriptionAsync(RegisterPrescriptionCommand cmd, CancellationToken ct = default)
    {
        var v = await _prescriptionValidator.ValidateAsync(cmd, ct);
        if (!v.IsValid) return Result<PrescriptionDto>.Invalid(v.Errors.Select(e => e.ErrorMessage).ToArray());
        var c = await _consultations.GetByIdAsync(cmd.ConsultationId, ct);
        if (c == null) return Result<PrescriptionDto>.NotFound("Consulta no encontrada.");
        var record = await _records.GetByIdAsync(c.ClinicalRecordId, ct);
        if (record == null || !await _guard.CanWriteAsAttendingVetAsync(record.PetId, Actor, _user.Roles, ct))
            return await DenyAsync<PrescriptionDto>("Prescription", c.Id, ct: ct);

        var p = new Prescription { ConsultationId = c.Id, VetUserId = Actor, Medication = cmd.Medication, Dosage = cmd.Dosage, Route = cmd.Route,
            Frequency = cmd.Frequency, DurationDays = cmd.DurationDays, CreatedAt = _time.GetUtcNow() };
        await _prescriptions.AddAsync(p, ct);
        await _uow.SaveChangesAsync(ct);
        await _audit.LogAsync(Actor, AuditAction.Create, "Prescription", p.Id.ToString(), _user.OrganizationId, AuditLog.Results.Allowed, null, ct);
        return Result<PrescriptionDto>.Ok(p.ToDto());
    }

    public async Task<Result<PrescriptionDto>> GetPrescriptionAsync(Guid id, CancellationToken ct = default)
    {
        var p = await _prescriptions.GetWithAddendaAsync(id, ct);
        if (p == null) return Result<PrescriptionDto>.NotFound("Receta no encontrada.");
        var c = await _consultations.GetByIdAsync(p.ConsultationId, ct);
        var record = c == null ? null : await _records.GetByIdAsync(c.ClinicalRecordId, ct);
        var pet = record == null ? null : await _pets.GetByIdAsync(record.PetId, ct);
        if (pet == null || await _guard.GetReadAccessAsync(pet, Actor, _user.Roles, ct) == ClinicalAccessLevel.None)
            return await DenyAsync<PrescriptionDto>("Prescription", id, ct: ct);
        await _audit.LogAsync(Actor, AuditAction.Read, "Prescription", id.ToString(), _user.OrganizationId, AuditLog.Results.Allowed, null, ct);
        return Result<PrescriptionDto>.Ok(p.ToDto());
    }

    public async Task<Result<AddendumDto>> AddPrescriptionAddendumAsync(AddPrescriptionAddendumCommand cmd, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(cmd.Reason) || string.IsNullOrWhiteSpace(cmd.Content))
            return Result<AddendumDto>.Invalid("Motivo y contenido de la adenda son obligatorios.");
        var p = await _prescriptions.GetByIdAsync(cmd.PrescriptionId, ct);
        if (p == null) return Result<AddendumDto>.NotFound("Receta no encontrada.");
        var c = await _consultations.GetByIdAsync(p.ConsultationId, ct);
        var record = c == null ? null : await _records.GetByIdAsync(c.ClinicalRecordId, ct);
        if (record == null || !await _guard.CanWriteAsAttendingVetAsync(record.PetId, Actor, _user.Roles, ct))
            return await DenyAsync<AddendumDto>("Prescription", p.Id, ct: ct);
        var a = new PrescriptionAddendum { PrescriptionId = p.Id, AuthorUserId = Actor, Reason = cmd.Reason, Content = cmd.Content, CreatedAt = _time.GetUtcNow() };
        await _prescriptions.AddAddendumAsync(a, ct);
        await _uow.SaveChangesAsync(ct);
        await _audit.LogAsync(Actor, AuditAction.Create, "PrescriptionAddendum", a.Id.ToString(), _user.OrganizationId, AuditLog.Results.Allowed, null, ct);
        return Result<AddendumDto>.Ok(a.ToDto());
    }
}
