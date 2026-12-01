using VetPlatform.Application.Features.Scheduling;
namespace VetPlatform.API.ViewModels;

public record RescheduleViewModel(OwnerAppointmentDto Appointment, IReadOnlyList<AvailabilitySlotDto> Slots, bool CanReschedule);
