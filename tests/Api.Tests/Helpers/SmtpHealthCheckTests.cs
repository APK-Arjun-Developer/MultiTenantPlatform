using System.Net;
using System.Net.Sockets;
using Infrastructure.Email;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging.Abstractions;

namespace Api.Tests.Helpers;

public class SmtpHealthCheckTests
{
    [Fact]
    public async Task CheckHealthAsync_WhenNoHostIsConfigured_ReturnsHealthyStubMode()
    {
        var check = CreateCheck(new SmtpSettings { Host = " " });

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.True(result.Status == HealthStatus.Healthy, result.Description);
        Assert.Contains("stub mode", result.Description);
    }

    [Fact]
    public async Task CheckHealthAsync_WhenSmtpAcceptsConnection_ReturnsHealthy()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var server = RespondToHealthCheckAsync(listener);
        var check = CreateCheck(new SmtpSettings { Host = "127.0.0.1", Port = port, EnableSsl = false });

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.True(result.Status == HealthStatus.Healthy, result.Description);
        Assert.Contains($"127.0.0.1:{port}", result.Description);
        await server;
    }

    [Fact]
    public async Task CheckHealthAsync_WhenSmtpCannotBeReached_ReturnsDegraded()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        var check = CreateCheck(new SmtpSettings { Host = "127.0.0.1", Port = port });

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Contains("SMTP unreachable", result.Description);
    }

    private static SmtpHealthCheck CreateCheck(SmtpSettings settings) =>
        new(Options.Create(settings), NullLogger<SmtpHealthCheck>.Instance);

    private static async Task RespondToHealthCheckAsync(TcpListener listener)
    {
        using var client = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(5));
        using var stream = client.GetStream();
        using var reader = new StreamReader(stream, leaveOpen: true);
        using var writer = new StreamWriter(stream) { AutoFlush = true, NewLine = "\r\n" };
        await writer.WriteLineAsync("220 localhost ESMTP");

        while (await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)) is { } command)
        {
            if (command.StartsWith("EHLO", StringComparison.OrdinalIgnoreCase))
            {
                await writer.WriteLineAsync("250 localhost");
            }
            else if (command.StartsWith("QUIT", StringComparison.OrdinalIgnoreCase))
            {
                await writer.WriteLineAsync("221 Goodbye");
                return;
            }
            else
            {
                await writer.WriteLineAsync("250 OK");
            }
        }
    }
}
