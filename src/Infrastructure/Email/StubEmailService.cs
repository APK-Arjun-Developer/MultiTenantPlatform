using Application.Interfaces.Email;
using Microsoft.Extensions.Logging;

namespace Infrastructure.Email;

/// <summary>Suppresses outbound email outside Production.</summary>
public sealed partial class StubEmailService : IEmailService
{
    private readonly ILogger<StubEmailService> _logger;

    public StubEmailService(ILogger<StubEmailService> logger)
    {
        _logger = logger;
    }

    public Task SendAccountSetupEmailAsync(
        string toEmail, string fullName, string setupUrl,
        CancellationToken cancellationToken = default) => Suppress("AccountSetup");

    public Task SendWelcomeEmailAsync(
        string toEmail, string fullName, string loginUrl,
        CancellationToken cancellationToken = default) => Suppress("Welcome");

    public Task SendTenantAdminInvitationAsync(
        string toEmail, string invitationUrl, string tenantName,
        CancellationToken cancellationToken = default) => Suppress("TenantAdminInvitation");

    public Task SendTenantUserInvitationAsync(
        string toEmail, string invitationUrl, string tenantName,
        CancellationToken cancellationToken = default) => Suppress("TenantUserInvitation");

    public Task SendNewTenantInvitationAsync(
        string toEmail, string invitationUrl,
        CancellationToken cancellationToken = default) => Suppress("NewTenantInvitation");

    public Task SendAccountActivationEmailAsync(
        string toEmail, string fullName, string loginUrl,
        CancellationToken cancellationToken = default) => Suppress("AccountActivated");

    public Task SendAccountDeactivationEmailAsync(
        string toEmail, string fullName,
        CancellationToken cancellationToken = default) => Suppress("AccountDeactivated");

    public Task SendPasswordResetEmailAsync(
        string toEmail, string fullName, string resetUrl,
        CancellationToken cancellationToken = default) => Suppress("PasswordReset");

    public Task SendEmailVerificationOtpAsync(
        string toEmail, string fullName, string otp,
        CancellationToken cancellationToken = default) => Suppress("EmailVerificationOtp");

    public Task SendCustomEmailAsync(
        string toEmail, string subject, string htmlBody,
        CancellationToken cancellationToken = default) => Suppress("Broadcast");

    private Task Suppress(string messageType)
    {
        LogSuppressed(_logger, messageType);
        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Email delivery suppressed outside Production for {MessageType}.")]
    private static partial void LogSuppressed(ILogger logger, string messageType);
}
