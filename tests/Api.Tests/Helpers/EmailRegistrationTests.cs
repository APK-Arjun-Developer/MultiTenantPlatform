using Application.Interfaces.Email;
using Infrastructure.Email;
using Infrastructure.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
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
