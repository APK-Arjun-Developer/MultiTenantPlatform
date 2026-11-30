using Application.DTOs.Auth;
using Application.Exceptions;
using Application.Interfaces.ActivityLogs;
using Application.Interfaces.Email;
using Domain.Entities;
using Domain.Enums;
using Infrastructure.Authentication.Services;
using Infrastructure.Identity.Entities;
using Infrastructure.Persistence.Contexts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Api.Tests.IntegrationTests;

[Collection("Integration")]
public class PasswordResetServiceTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public PasswordResetServiceTests(CustomWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task SendAndResetPassword_StoresOnlyHashAndConsumesToken()
    {
        using var scope = _factory.Services.CreateScope();
        var (service, context, manager, user, sent) = await ArrangeAsync(scope);
        var oldToken = new PasswordResetToken
        {
            Id = Guid.NewGuid(), UserId = user.Id, TenantId = user.TenantId,
            TokenHash = Guid.NewGuid().ToString("N"), ExpiresAt = DateTime.UtcNow.AddHours(1),
            CreatedAt = DateTime.UtcNow,
        };
        context.PasswordResetTokens.Add(oldToken);
        await context.SaveChangesAsync();

        await service.SendResetEmailAsync(new ForgotPasswordRequest { Email = user.Email! });

        Assert.NotNull(oldToken.UsedAt);
        var stored = await context.PasswordResetTokens.SingleAsync(token => token.UserId == user.Id && token.Id != oldToken.Id);
        var rawToken = Assert.IsType<string>(sent.Single());
        Assert.NotEqual(rawToken, stored.TokenHash);
        Assert.Equal(Infrastructure.Onboarding.TokenHelper.Hash(rawToken), stored.TokenHash);
        Assert.True((await service.ValidateTokenAsync(rawToken)).IsValid);

        await service.ResetPasswordAsync(new ResetPasswordRequest
        {
            Token = rawToken, NewPassword = "NewPass123!", ConfirmPassword = "NewPass123!",
        });

        Assert.NotNull(stored.UsedAt);
        Assert.True(await manager.CheckPasswordAsync(user, "NewPass123!"));
        Assert.False((await service.ValidateTokenAsync(rawToken)).IsValid);
    }

    [Fact]
    public async Task SendResetEmail_RejectsUnknownAndInactiveAccounts()
    {
        using var scope = _factory.Services.CreateScope();
        var (service, _, _, user, sent) = await ArrangeAsync(scope);

        await Assert.ThrowsAsync<NotFoundException>(() => service.SendResetEmailAsync(
            new ForgotPasswordRequest { Email = $"missing-{Guid.NewGuid():N}@example.test" }));

        user.IsActive = false;
        await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().UpdateAsync(user);
        await Assert.ThrowsAsync<NotFoundException>(() => service.SendResetEmailAsync(
            new ForgotPasswordRequest { Email = user.Email! }));
        Assert.Empty(sent);
    }

    [Theory]
    [InlineData("missing", "Token not found or already used.")]
    [InlineData("used", "This reset link has already been used.")]
    [InlineData("expired", "This reset link has expired. Please request a new one.")]
    public async Task ValidateToken_RejectsMissingUsedAndExpiredTokens(string state, string expected)
    {
        using var scope = _factory.Services.CreateScope();
        var (service, context, _, user, _) = await ArrangeAsync(scope);
        var raw = Guid.NewGuid().ToString("N");
        if (state != "missing")
        {
            var token = CreateToken(user, raw);
            if (state == "used") token.UsedAt = DateTime.UtcNow;
            if (state == "expired") token.ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
            context.PasswordResetTokens.Add(token);
            await context.SaveChangesAsync();
        }

        var result = await service.ValidateTokenAsync(raw);

        Assert.False(result.IsValid);
        Assert.Equal(expected, result.ErrorMessage);
    }

    [Fact]
    public async Task SendResetEmail_DeliveryFailureKeepsStoredToken()
    {
        using var scope = _factory.Services.CreateScope();
        var (service, context, _, user, _) = await ArrangeAsync(scope, failDelivery: true);

        await service.SendResetEmailAsync(new ForgotPasswordRequest { Email = user.Email! });

        Assert.Single(await context.PasswordResetTokens.Where(token => token.UserId == user.Id).ToListAsync());
    }

    [Fact]
    public async Task ResetPassword_RejectsMismatchedPasswordAndInvalidToken()
    {
        using var scope = _factory.Services.CreateScope();
        var (service, _, _, _, _) = await ArrangeAsync(scope);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ResetPasswordAsync(
            new ResetPasswordRequest { Token = "ignored", NewPassword = "one", ConfirmPassword = "two" }));
        await Assert.ThrowsAsync<NotFoundException>(() => service.ResetPasswordAsync(
            new ResetPasswordRequest { Token = "missing", NewPassword = "one", ConfirmPassword = "one" }));
    }

    private static async Task<(PasswordResetService Service, ApplicationDbContext Context,
        UserManager<ApplicationUser> Manager, ApplicationUser User, List<string> Sent)> ArrangeAsync(
        IServiceScope scope, bool failDelivery = false)
    {
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var emailAddress = $"password-reset-{Guid.NewGuid():N}@example.test";
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(), Email = emailAddress, UserName = emailAddress, FullName = "Reset Test",
            TenantId = CustomWebApplicationFactory.TestTenantId, SystemRole = SystemRole.TenantUser,
            IsActive = true, EmailConfirmed = true, CreatedAt = DateTime.UtcNow,
        };
        Assert.True((await manager.CreateAsync(user, "OldPass123!")).Succeeded);

        var sent = new List<string>();
        var sender = new Mock<IEmailService>();
        sender.Setup(email => email.SendPasswordResetEmailAsync(
                emailAddress, user.FullName, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((string _, string _, string url, CancellationToken _) =>
            {
                var token = System.Web.HttpUtility.ParseQueryString(new Uri(url).Query)["token"];
                sent.Add(token!);
            })
            .Returns(failDelivery
                ? Task.FromException(new InvalidOperationException("SMTP unavailable"))
                : Task.CompletedTask);

        var service = new PasswordResetService(context, manager, sender.Object,
            Mock.Of<IActivityLogService>(), NullLogger<PasswordResetService>.Instance,
            scope.ServiceProvider.GetRequiredService<IConfiguration>());
        return (service, context, manager, user, sent);
    }

    private static PasswordResetToken CreateToken(ApplicationUser user, string rawToken) => new()
    {
        Id = Guid.NewGuid(), UserId = user.Id, TenantId = user.TenantId,
        TokenHash = Infrastructure.Onboarding.TokenHelper.Hash(rawToken),
        ExpiresAt = DateTime.UtcNow.AddHours(1), CreatedAt = DateTime.UtcNow,
    };
}
