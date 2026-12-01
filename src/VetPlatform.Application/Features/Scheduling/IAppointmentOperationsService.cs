using VetPlatform.Application.Common;
namespace VetPlatform.Application.Features.Scheduling;

public record OwnerAppointmentDto
{
    public Guid Id { get; init; }
    public Guid PetId { get; init; }
    public Guid ClinicId { get; init; }
    public string Pet { get; init; } = "";
    public string Clinic { get; init; } = "";
    public string Vet { get; init; } = "";
    public string Reason { get; init; } = "";
    public string Status { get; init; } = "";
    public DateTimeOffset StartTime { get; init; }
}

public interface IAppointmentOperationsService
{
    Task<Result<IReadOnlyList<OwnerAppointmentDto>>> GetMineAsync(CancellationToken ct = default);
    Task<Result<bool>> CancelAsync(Guid id, CancellationToken ct = default);
    Task<Result<bool>> RescheduleAsync(Guid id, Guid slotId, CancellationToken ct = default);
}
