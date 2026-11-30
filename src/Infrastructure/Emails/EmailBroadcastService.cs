using Application.Common;
using Application.DTOs.ActivityLogs;
using Application.DTOs.Emails;
using Application.Interfaces.ActivityLogs;
using Application.Interfaces.Email;
using Application.Interfaces.Emails;
using Application.Interfaces.Tenant;
using Domain.Enums;
using Infrastructure.Common;
using Infrastructure.Identity.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Infrastructure.Emails;

public class EmailBroadcastService : TenantScopedService, IEmailBroadcastService
{
    private readonly ApplicationDbContext _context;
    private readonly IEmailService _emailService;
    private readonly IActivityLogService _activityLogService;
    private readonly ILogger<EmailBroadcastService> _logger;

    public EmailBroadcastService(
        ApplicationDbContext context,
        ICurrentTenantService currentTenantService,
        IEmailService emailService,
        IActivityLogService activityLogService,
        ILogger<EmailBroadcastService> logger)
        : base(currentTenantService)
    {
        _context = context;
        _emailService = emailService;
        _activityLogService = activityLogService;
        _logger = logger;
    }

    public async Task<EmailBroadcastResponse> BroadcastAsync(
        SendEmailBroadcastRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Subject))
            throw new InvalidOperationException("Subject is required.");

        if (string.IsNullOrWhiteSpace(request.HtmlBody))
            throw new InvalidOperationException("Email body is required.");

        var targetType = IsSystemAdmin() ? request.TargetType : BroadcastTarget.CurrentTenant;
        var recipients = _context.Users
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(user => user.IsActive && user.EmailConfirmed && user.DeletedAt == null && user.Email != null);

        var recipientEmails = await FilterRecipients(recipients, targetType, request)
            .Select(user => user.Email!)
            .Distinct()
            .ToListAsync(cancellationToken);

        var recipientCount = recipientEmails.Count;
        var logTenantId = IsSystemAdmin() ? (Guid?)null : RequireTenantId();

        // Fire-and-forget: start sending in the background so the API returns immediately.
        _ = Task.Run(async () =>
        {
            var sent = 0;
            var failed = 0;

            foreach (var email in recipientEmails)
            {
                try
                {
                    await _emailService.SendCustomEmailAsync(email, request.Subject, request.HtmlBody, CancellationToken.None);
                    sent++;
                }
                catch (Exception ex)
                {
                    failed++;
                    _logger.LogWarning(ex,
                        "Broadcast email failed for {Email}. Subject={Subject}",
                        email, request.Subject);
                }
            }

            _logger.LogInformation(
                "Email broadcast complete. Subject={Subject} Sent={Sent} Failed={Failed}",
                request.Subject, sent, failed);
        }, CancellationToken.None);

        await _activityLogService.LogAsync(new LogActivityRequest
        {
            UserId = RequireUserId(),
            TenantId = logTenantId,
            Action = ActivityActions.Emails.BroadcastSent,
            Module = ActivityModules.Emails,
            Description = $"Email broadcast queued. Subject='{request.Subject}' Recipients={recipientCount}.",
        }, cancellationToken);

        return new EmailBroadcastResponse
        {
            RecipientCount = recipientCount,
            Message = $"Email broadcast is being sent to {recipientCount} recipient(s).",
        };
    }

    private IQueryable<ApplicationUser> FilterRecipients(
        IQueryable<ApplicationUser> recipients,
        BroadcastTarget targetType,
        SendEmailBroadcastRequest request)
    {
        switch (targetType)
        {
            case BroadcastTarget.AllTenants:
                return recipients.Where(user => user.TenantId != Guid.Empty);
            case BroadcastTarget.SpecificTenants:
                if (request.TenantIds is not { Count: > 0 } tenantIds)
                    throw new InvalidOperationException("TenantIds is required for SpecificTenants target.");

                return recipients.Where(user => tenantIds.Contains(user.TenantId));
            case BroadcastTarget.SpecificUsers:
                if (request.UserIds is not { Count: > 0 } userIds)
                    throw new InvalidOperationException("UserIds is required for SpecificUsers target.");

                return recipients.Where(user => userIds.Contains(user.Id));
            default:
                var tenantId = RequireTenantId();
                return recipients.Where(user => user.TenantId == tenantId);
        }
    }
}
