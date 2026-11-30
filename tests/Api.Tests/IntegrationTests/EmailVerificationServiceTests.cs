using Application.DTOs.Auth;
using Application.Exceptions;
using Application.Interfaces.ActivityLogs;
using Application.Interfaces.Email;
using Infrastructure.Authentication.Services;
using Infrastructure.Identity.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Api.Tests.IntegrationTests;

[Collection("Integration")]
public class EmailVerificationServiceTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public EmailVerificationServiceTests(CustomWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Resend_ReplacesPendingCode_AndVerificationConsumesLatestCode()
    {
        using var scope = _factory.Services.CreateScope();
        var (service, context, user, sent) = await ArrangeAsync(scope);
        await service.SendVerificationOtpAsync(user.Email!, user.TenantId);
        var pending = await context.EmailVerificationOtps.SingleAsync(otp => otp.UserId == user.Id);

        await service.SendOtpAsync(new ResendEmailOtpRequest { Email = user.Email! });
        var replacement = await context.EmailVerificationOtps.SingleAsync(otp => otp.UserId == user.Id);
        Assert.NotEqual(pending.Id, replacement.Id);
        Assert.Equal(2, sent.Count);
        Assert.Equal(6, sent[1].Length);
        Assert.NotEqual(sent[1], replacement.OtpHash);

        await service.VerifyOtpAsync(new VerifyEmailOtpRequest { Email = user.Email!, Otp = sent[1] });

        Assert.True(user.EmailConfirmed);
        Assert.NotNull(replacement.UsedAt);
        await service.SendOtpAsync(new ResendEmailOtpRequest { Email = user.Email! });
        await service.SendVerificationOtpAsync(user.Email!, user.TenantId);
        Assert.Equal(2, sent.Count);
        await Assert.ThrowsAsync<ConflictException>(() =>
            service.VerifyOtpAsync(new VerifyEmailOtpRequest { Email = user.Email!, Otp = sent[1] }));
    }

    [Theory]
    [InlineData("invalid", "Invalid or expired verification code.")]
    [InlineData("used", "This verification code has already been used.")]
    [InlineData("expired", "This verification code has expired. Please request a new one.")]
    public async Task Verify_RejectsUnusableCodes(string state, string expectedMessage)
    {
        using var scope = _factory.Services.CreateScope();
        var (service, context, user, sent) = await ArrangeAsync(scope);
        await service.SendOtpAsync(new ResendEmailOtpRequest { Email = user.Email! });
        var pending = await context.EmailVerificationOtps.SingleAsync(otp => otp.UserId == user.Id);
        var code = sent.Single();

        if (state == "used")
            pending.UsedAt = DateTime.UtcNow;
        else if (state == "expired")
            pending.ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
        else
            code = code == "100000" ? "100001" : "100000";

        await context.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.VerifyOtpAsync(new VerifyEmailOtpRequest { Email = user.Email!, Otp = code }));

        Assert.Equal(expectedMessage, error.Message);
        Assert.False(user.EmailConfirmed);
    }

    [Fact]
    public async Task UnknownEmail_DoesNotSendOrRevealAnAccount()
    {
        using var scope = _factory.Services.CreateScope();
        var (service, _, user, sent) = await ArrangeAsync(scope);
        var email = $"{Guid.NewGuid():N}@example.test";

        await service.SendVerificationOtpAsync(email, user.TenantId);
        await service.SendOtpAsync(new ResendEmailOtpRequest { Email = email });
        Assert.Empty(sent);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.VerifyOtpAsync(new VerifyEmailOtpRequest { Email = email, Otp = "100000" }));
        Assert.Equal("Invalid verification request.", error.Message);
    }

    [Fact]
    public async Task SendOtp_WhenDeliveryFails_KeepsOnePendingCode()
    {
        using var scope = _factory.Services.CreateScope();
        var (service, context, user, _) = await ArrangeAsync(scope, failDelivery: true);

        await service.SendOtpAsync(new ResendEmailOtpRequest { Email = user.Email! });

        var pending = await context.EmailVerificationOtps.SingleAsync(otp => otp.UserId == user.Id);
        Assert.Null(pending.UsedAt);
        Assert.False(user.EmailConfirmed);
    }

    private static async Task<(EmailVerificationService Service, ApplicationDbContext Context,
        ApplicationUser User, List<string> Sent)> ArrangeAsync(IServiceScope scope, bool failDelivery = false)
    {
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var email = $"{Guid.NewGuid():N}@example.test";
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = email,
            UserName = email,
            FullName = "Verification Test",
            TenantId = CustomWebApplicationFactory.TestTenantId,
        };

        var created = await manager.CreateAsync(user);
        Assert.True(created.Succeeded);
        var sent = new List<string>();
        var sender = new Mock<IEmailService>();
        sender.Setup(value => value.SendEmailVerificationOtpAsync(
                email, user.FullName, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((string _, string _, string code, CancellationToken _) => sent.Add(code))
            .Returns(failDelivery ? Task.FromException(new InvalidOperationException("Delivery failed.")) : Task.CompletedTask);

        var service = new EmailVerificationService(context, manager, sender.Object,
            Mock.Of<IActivityLogService>(), NullLogger<EmailVerificationService>.Instance);
        return (service, context, user, sent);
    }
}
