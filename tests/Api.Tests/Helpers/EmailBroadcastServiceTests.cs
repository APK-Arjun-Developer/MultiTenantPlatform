using System.Threading.Channels;
using Application.DTOs.Emails;
using Application.Interfaces.ActivityLogs;
using Application.Interfaces.Email;
using Application.Interfaces.Tenant;
using Infrastructure.Emails;
using Infrastructure.Identity.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Api.Tests.Helpers;

public class EmailBroadcastServiceTests
{
    [Theory]
    [InlineData(true, BroadcastTarget.AllTenants, "owner@example.test,other@example.test")]
    [InlineData(true, BroadcastTarget.SpecificTenants, "other@example.test")]
    [InlineData(true, BroadcastTarget.SpecificUsers, "other@example.test")]
    [InlineData(true, BroadcastTarget.CurrentTenant, "owner@example.test")]
    [InlineData(false, BroadcastTarget.AllTenants, "owner@example.test")]
    [InlineData(false, BroadcastTarget.SpecificUsers, "owner@example.test")]
    public async Task Broadcast_SendsOnlyToEligibleRecipients(
        bool isSystemAdmin, BroadcastTarget target, string expectedRecipients)
    {
        var currentTenant = Guid.NewGuid();
        var otherTenant = Guid.NewGuid();
        var requestedUser = Guid.NewGuid();
        var tenant = new Mock<ICurrentTenantService>();
        tenant.SetupGet(service => service.IsSystemAdmin).Returns(isSystemAdmin);
        tenant.SetupGet(service => service.TenantId).Returns(currentTenant);
        tenant.SetupGet(service => service.UserId).Returns(Guid.NewGuid());

        await using var context = CreateContext(tenant.Object);
        context.Users.AddRange(
            CreateUser(Guid.NewGuid(), currentTenant, "owner@example.test"),
            CreateUser(requestedUser, otherTenant, "other@example.test"),
            CreateUser(Guid.NewGuid(), Guid.Empty, "system@example.test"),
            CreateUser(Guid.NewGuid(), currentTenant, "unconfirmed@example.test", confirmed: false),
            CreateUser(Guid.NewGuid(), currentTenant, "inactive@example.test", active: false));
        await context.SaveChangesAsync();

        var sent = Channel.CreateUnbounded<string>();
        var email = new Mock<IEmailService>();
        email.Setup(service => service.SendCustomEmailAsync(
                It.IsAny<string>(), "Notice", "<p>Update</p>", CancellationToken.None))
            .Returns((string address, string _, string _, CancellationToken _) =>
                sent.Writer.WriteAsync(address, CancellationToken.None).AsTask());
        var service = CreateService(context, tenant.Object, email.Object);
        var response = await service.BroadcastAsync(new SendEmailBroadcastRequest
        {
            Subject = "Notice",
            HtmlBody = "<p>Update</p>",
            TargetType = target,
            TenantIds = [otherTenant],
            UserIds = [requestedUser],
        });

        var expected = expectedRecipients.Split(',');
        Assert.Equal(expected.Length, response.RecipientCount);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var actual = new List<string>();
        foreach (var _ in expected)
            actual.Add(await sent.Reader.ReadAsync(timeout.Token));

        Assert.Equal(expected.Order(StringComparer.Ordinal), actual.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("", "body", BroadcastTarget.AllTenants, "Subject is required.")]
    [InlineData("subject", "", BroadcastTarget.AllTenants, "Email body is required.")]
    [InlineData("subject", "body", BroadcastTarget.SpecificTenants, "TenantIds is required for SpecificTenants target.")]
    [InlineData("subject", "body", BroadcastTarget.SpecificUsers, "UserIds is required for SpecificUsers target.")]
    public async Task Broadcast_RejectsInvalidInput(
        string subject, string body, BroadcastTarget target, string expectedMessage)
    {
        var tenant = Mock.Of<ICurrentTenantService>(value => value.IsSystemAdmin);
        await using var context = CreateContext(tenant);
        var email = new Mock<IEmailService>();
        var service = CreateService(context, tenant, email.Object);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.BroadcastAsync(new SendEmailBroadcastRequest
            {
                Subject = subject,
                HtmlBody = body,
                TargetType = target,
            }));

        Assert.Equal(expectedMessage, error.Message);
        email.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Broadcast_WhenDeliveryFails_LogsFailureAndCompletesBackgroundWork()
    {
        var tenantId = Guid.NewGuid();
        var tenant = new Mock<ICurrentTenantService>();
        tenant.SetupGet(service => service.IsSystemAdmin).Returns(true);
        tenant.SetupGet(service => service.UserId).Returns(Guid.NewGuid());
        await using var context = CreateContext(tenant.Object);
        context.Users.Add(CreateUser(Guid.NewGuid(), tenantId, "delivery-fails@example.test"));
        await context.SaveChangesAsync();

        var email = new Mock<IEmailService>();
        email.Setup(service => service.SendCustomEmailAsync(
                "delivery-fails@example.test", "Notice", "body", CancellationToken.None))
            .Returns(Task.FromException(new IOException("SMTP unavailable")));
        var logger = new RecordingLogger<EmailBroadcastService>();
        var service = new EmailBroadcastService(context, tenant.Object, email.Object,
            Mock.Of<IActivityLogService>(), logger);

        var response = await service.BroadcastAsync(new SendEmailBroadcastRequest
        {
            Subject = "Notice", HtmlBody = "body", TargetType = BroadcastTarget.AllTenants,
        });
        await logger.BroadcastCompleted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(1, response.RecipientCount);
        Assert.Contains(logger.Messages, message => message.Contains("Broadcast email failed", StringComparison.Ordinal));
        Assert.Contains(logger.Messages, message => message.Contains("Sent=0 Failed=1", StringComparison.Ordinal));
        email.VerifyAll();
    }

    private static ApplicationDbContext CreateContext(ICurrentTenantService tenant)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options, tenant);
    }

    private static EmailBroadcastService CreateService(
        ApplicationDbContext context, ICurrentTenantService tenant, IEmailService email) =>
        new(context, tenant, email, Mock.Of<IActivityLogService>(),
            NullLogger<EmailBroadcastService>.Instance);

    private static ApplicationUser CreateUser(
        Guid id, Guid tenantId, string email, bool confirmed = true, bool active = true) =>
        new()
        {
            Id = id,
            TenantId = tenantId,
            FullName = email,
            Email = email,
            EmailConfirmed = confirmed,
            IsActive = active,
        };

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        public List<string> Messages { get; } = [];
        public TaskCompletionSource BroadcastCompleted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
            Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var message = formatter(state, exception);
            Messages.Add(message);
            if (message.Contains("Email broadcast complete", StringComparison.Ordinal))
                BroadcastCompleted.TrySetResult();
        }
    }
}
