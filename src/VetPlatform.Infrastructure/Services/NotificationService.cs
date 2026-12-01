using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;
using VetPlatform.Infrastructure.Data;
using VetPlatform.Domain.Entities.Scheduling;
using VetPlatform.Application.Common;
using VetPlatform.Domain.Entities.Notifications;
using VetPlatform.Domain.Enums;
using VetPlatform.Domain.Interfaces.Repositories;

namespace VetPlatform.Infrastructure.Services;

public class NotificationService : INotificationService
{
    public const int MaxRetries = 5;
    private readonly INotificationRepository _repo;
    private readonly INotificationSender _sender;
    private readonly IUnitOfWork _uow;
    private readonly TimeProvider _time;
    private readonly ILogger<NotificationService> _log;
    private readonly AppDbContext _db;

    public NotificationService(INotificationRepository repo, INotificationSender sender, IUnitOfWork uow, TimeProvider time, ILogger<NotificationService> log, AppDbContext db)
    { _repo = repo; _sender = sender; _uow = uow; _time = time; _log = log; _db = db; }

    public Task EnqueueAppointmentReminderAsync(Guid ownerId, Guid appointmentId, string petName, string reason, DateTimeOffset at, CancellationToken ct = default) =>
        _repo.AddAsync(ReminderService.Create(ownerId, appointmentId, ReminderService.AppointmentReminder, petName, reason, at, _time.GetUtcNow()), ct);

    /// <summary>Stages the notification; it is persisted by the caller's SaveChanges (same transaction as the business act).</summary>
    public Task EnqueueAsync(Guid recipientUserId, string subject, string body, Guid? relatedEntityId = null, string? relatedEntityType = null, CancellationToken ct = default) =>
        _repo.AddAsync(new Notification
        {
            RecipientUserId = recipientUserId, Subject = subject, Body = body, Status = NotificationStatus.Pending,
            CreatedAt = _time.GetUtcNow(), RelatedEntityId = relatedEntityId, RelatedEntityType = relatedEntityType,
        }, ct);

    public async Task<int> RetryPendingNotificationsAsync(CancellationToken ct = default)
    {
        var pending = await _repo.GetPendingAsync(MaxRetries, 100, ct);
        var sent = 0;
        foreach (var n in pending)
        {
            ct.ThrowIfCancellationRequested();
            // Another request may cancel a reminder after this batch was loaded.
            var originalStatus = n.Status;
            var originalRetries = n.RetryCount;
            var current = _db.Notifications.Where(x => x.Id == n.Id &&
                x.Status == originalStatus && x.RetryCount == originalRetries);
            if (!await current.AnyAsync(ct)) continue;
            if (n.EventAt.HasValue && n.EventAt <= _time.GetUtcNow())
            {
                await current.ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, NotificationStatus.Cancelled), ct);
                continue;
            }
            var eligible = current;
            if (n.RelatedEntityType == ReminderService.AppointmentReminder &&
                !await CurrentAppointment(n).AnyAsync(ct))
            {
                await current.ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, NotificationStatus.Cancelled), ct);
                continue;
            }
            if (n.RelatedEntityType == ReminderService.AppointmentReminder)
                eligible = current.Where(x => _db.Appointments.Any(a => a.Id == x.RelatedEntityId &&
                    a.Status == Appointment.Statuses.Booked && a.OwnerId == x.RecipientUserId &&
                    _db.AvailabilitySlots.Any(slot => slot.Id == a.SlotId && slot.StartTime == x.EventAt)));
            try
            {
                await _sender.SendAsync(n.RecipientUserId, n.Subject, n.Body, ct);
                var sentAt = _time.GetUtcNow();
                // Conditional UPDATE prevents a concurrent cancellation/reschedule being overwritten.
                sent += await eligible.ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.Status, NotificationStatus.Sent)
                    .SetProperty(x => x.SentAt, sentAt), ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await eligible.ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.RetryCount, x => x.RetryCount + 1)
                    .SetProperty(x => x.Status, NotificationStatus.Failed), ct);
                _log.LogWarning(ex, "Notification {Id} failed (attempt {Attempt})", n.Id, originalRetries + 1);
            }
        }
        return sent;
    }

    private IQueryable<Appointment> CurrentAppointment(Notification n) =>
        _db.Appointments.AsNoTracking().Where(a => a.Id == n.RelatedEntityId &&
            a.Status == Appointment.Statuses.Booked && a.OwnerId == n.RecipientUserId &&
            _db.AvailabilitySlots.Any(slot => slot.Id == a.SlotId && slot.StartTime == n.EventAt));
}

/// <summary>Default sender: logs. Replace with email/push provider.</summary>
public class LoggingNotificationSender : INotificationSender
{
    private readonly ILogger<LoggingNotificationSender> _log;
    public LoggingNotificationSender(ILogger<LoggingNotificationSender> log) => _log = log;
    public Task SendAsync(Guid recipientUserId, string subject, string body, CancellationToken ct = default)
    {
        _log.LogInformation("Notification to {User}: {Subject}", recipientUserId, subject);
        return Task.CompletedTask;
    }
}

/// <summary>Background dispatcher that decouples delivery from the business transaction.</summary>
public class NotificationDispatcherHostedService : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<NotificationDispatcherHostedService> _log;
    public NotificationDispatcherHostedService(IServiceScopeFactory scopes, ILogger<NotificationDispatcherHostedService> log) { _scopes = scopes; _log = log; }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<INotificationService>().RetryPendingNotificationsAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { _log.LogError(ex, "Notification dispatch failed"); }
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
    }
}
