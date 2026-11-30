using System.Net;
using System.Net.Sockets;
using System.Text;
using Infrastructure.Email;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging.Abstractions;

namespace Api.Tests.Helpers;

public class SmtpEmailServiceTests
{
    [Fact]
    public async Task PublicSendMethods_ConnectAndSendRenderedMessages()
    {
        var captures = new List<string>();
        var sendMethods = new Func<SmtpEmailService, Task>[]
        {
            service => service.SendAccountSetupEmailAsync("to@example.test", "Alex", "https://app.test/setup"),
            service => service.SendWelcomeEmailAsync("to@example.test", "Alex", "https://app.test/login"),
            service => service.SendTenantAdminInvitationAsync("to@example.test", "https://app.test/invite", "Tenant"),
            service => service.SendTenantUserInvitationAsync("to@example.test", "https://app.test/invite", "Tenant"),
            service => service.SendNewTenantInvitationAsync("to@example.test", "https://app.test/invite"),
            service => service.SendAccountActivationEmailAsync("to@example.test", "Alex", "https://app.test/login"),
            service => service.SendAccountDeactivationEmailAsync("to@example.test", "Alex"),
            service => service.SendPasswordResetEmailAsync("to@example.test", "Alex", "https://app.test/reset"),
            service => service.SendEmailVerificationOtpAsync("to@example.test", "Alex", "123456"),
            service => service.SendCustomEmailAsync("to@example.test", "Custom notice", "<p>Body</p>"),
        };

        foreach (var send in sendMethods)
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var server = AcceptMessageAsync(listener);
            var service = CreateService(new SmtpSettings
            {
                Host = "127.0.0.1", Port = port, EnableSsl = false,
                FromName = "MultiTenant", FromAddress = "noreply@example.test",
            });

            await send(service);
            captures.Add(await server);
        }

        Assert.Equal(sendMethods.Length, captures.Count);
        Assert.Contains("Subject: Custom notice", captures[^1]);
        Assert.Contains("<p>Body</p>", captures[^1]);
        Assert.All(captures, message =>
        {
            Assert.Contains("From: MultiTenant <noreply@example.test>", message);
            Assert.Contains("To: to@example.test", message);
        });
    }

    [Fact]
    public async Task SendCustomEmail_WhenCredentialsAreConfigured_Authenticates()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var server = AcceptMessageAsync(listener, authenticate: true);
        var service = CreateService(new SmtpSettings
        {
            Host = "127.0.0.1", Port = port, EnableSsl = false,
            Username = "smtp-user", Password = "smtp-password",
            FromName = "MultiTenant", FromAddress = "noreply@example.test",
        });

        await service.SendCustomEmailAsync("to@example.test", "Authenticated", "body");

        Assert.Contains("Subject: Authenticated", await server);
    }

    [Fact]
    public async Task SendCustomEmail_WhenSslIsRequired_RejectsServerWithoutStartTls()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var server = AcceptMessageAsync(listener);
        var service = CreateService(new SmtpSettings
        {
            Host = "127.0.0.1", Port = port, EnableSsl = true,
            FromName = "MultiTenant", FromAddress = "noreply@example.test",
        });

        await Assert.ThrowsAsync<NotSupportedException>(() =>
            service.SendCustomEmailAsync("to@example.test", "Secure", "body"));
        await server;
    }

    private static SmtpEmailService CreateService(SmtpSettings settings) =>
        new(Options.Create(settings), NullLogger<SmtpEmailService>.Instance);

    private static async Task<string> AcceptMessageAsync(TcpListener listener, bool authenticate = false)
    {
        using var client = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(5));
        using var stream = client.GetStream();
        using var reader = new StreamReader(stream, leaveOpen: true);
        using var writer = new StreamWriter(stream) { AutoFlush = true, NewLine = "\r\n" };
        var message = new StringBuilder();
        await writer.WriteLineAsync("220 localhost ESMTP");

        while (await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)) is { } command)
        {
            if (command.StartsWith("EHLO", StringComparison.OrdinalIgnoreCase))
            {
                await writer.WriteLineAsync("250-localhost");
                await writer.WriteLineAsync(authenticate ? "250-AUTH PLAIN LOGIN" : "250 SIZE 20480000");
                if (authenticate)
                    await writer.WriteLineAsync("250 SIZE 20480000");
            }
            else if (command.StartsWith("AUTH PLAIN", StringComparison.OrdinalIgnoreCase))
            {
                if (command.Length == "AUTH PLAIN".Length)
                {
                    await writer.WriteLineAsync("334 ");
                    _ = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
                }
                await writer.WriteLineAsync("235 2.7.0 Authentication successful");
            }
            else if (command.StartsWith("AUTH LOGIN", StringComparison.OrdinalIgnoreCase))
            {
                await writer.WriteLineAsync("334 VXNlcm5hbWU6");
                _ = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
                await writer.WriteLineAsync("334 UGFzc3dvcmQ6");
                _ = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
                await writer.WriteLineAsync("235 2.7.0 Authentication successful");
            }
            else if (command.StartsWith("MAIL FROM", StringComparison.OrdinalIgnoreCase)
                     || command.StartsWith("RCPT TO", StringComparison.OrdinalIgnoreCase))
            {
                await writer.WriteLineAsync("250 2.1.0 OK");
            }
            else if (command.Equals("DATA", StringComparison.OrdinalIgnoreCase))
            {
                await writer.WriteLineAsync("354 End data with <CR><LF>.<CR><LF>");
                while (await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)) is { } line
                       && line != ".")
                {
                    message.AppendLine(line);
                }
                await writer.WriteLineAsync("250 2.0.0 queued");
            }
            else if (command.StartsWith("QUIT", StringComparison.OrdinalIgnoreCase))
            {
                await writer.WriteLineAsync("221 2.0.0 Goodbye");
                return message.ToString();
            }
            else
            {
                await writer.WriteLineAsync("250 OK");
            }
        }

        return message.ToString();
    }
}
