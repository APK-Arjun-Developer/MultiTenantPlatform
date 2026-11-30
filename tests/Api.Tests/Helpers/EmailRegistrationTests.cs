using Application.Interfaces.Email;
using Infrastructure.Email;
using Infrastructure.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Api.Tests.Helpers;

public class EmailRegistrationTests
{
    [Theory]
    [InlineData("Development")]
    [InlineData("Staging")]
    public void NonProduction_SuppressesEmailEvenWithSmtpConfigured(string environmentName)
    {
        var services = RegisterServices(environmentName, "smtp.example.test");
        using var provider = services.BuildServiceProvider();

        Assert.IsType<StubEmailService>(provider.GetRequiredService<IEmailService>());
        Assert.DoesNotContain(provider.GetRequiredService<IOptions<HealthCheckServiceOptions>>()
            .Value.Registrations, registration => registration.Name == "email");
    }

    [Fact]
    public void Production_RegistersSmtpAndItsHealthCheck()
    {
        var services = RegisterServices(Environments.Production, "smtp.example.test");
        using var provider = services.BuildServiceProvider();

        Assert.IsType<SmtpEmailService>(provider.GetRequiredService<IEmailService>());
        Assert.Contains(provider.GetRequiredService<IOptions<HealthCheckServiceOptions>>()
            .Value.Registrations, registration => registration.Name == "email");
    }

    [Fact]
    public void Production_RequiresSmtpHost()
    {
        Assert.Throws<InvalidOperationException>(() => RegisterServices(Environments.Production, null));
    }

    [Fact]
    public async Task NonProduction_SuppressesOtpAndBroadcastWithoutLoggingMessageData()
    {
        const string recipient = "recipient@example.test";
        const string fullName = "Example Recipient";
        const string code = "931572";
        const string subject = "Private broadcast subject";
        const string body = "<p>Private broadcast body</p>";
        var logger = new Mock<ILogger<StubEmailService>>();
        logger.Setup(value => value.IsEnabled(LogLevel.Information)).Returns(true);
        var sender = new StubEmailService(logger.Object);

        await sender.SendEmailVerificationOtpAsync(recipient, fullName, code);
        await sender.SendCustomEmailAsync(recipient, subject, body);

        var messages = logger.Invocations.Where(call => call.Method.Name == nameof(ILogger.Log))
            .Select(call => $"{call.Arguments[2]}").ToArray();
        Assert.Equal(
            [
                "Email delivery suppressed outside Production for EmailVerificationOtp.",
                "Email delivery suppressed outside Production for Broadcast.",
            ],
            messages);
    }

    private static IServiceCollection RegisterServices(string environmentName, string? smtpHost)
    {
        var environment = new Mock<IWebHostEnvironment>();
        environment.SetupGet(value => value.EnvironmentName).Returns(environmentName);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Email:Host"] = smtpHost })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHealthChecks();
        return services.AddEmailInfrastructure(configuration, environment.Object);
    }
}
