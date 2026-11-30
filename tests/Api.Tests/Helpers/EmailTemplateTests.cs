using Infrastructure.Email;

namespace Api.Tests.Helpers;

public class EmailTemplateTests
{
    private const string Name = "A&B <Example>";
    private const string EncodedName = "A&amp;B &lt;Example&gt;";
    private const string Link = "https://example.test/account?token=example";
    private const string Recipient = "owner@example.test";

    [Fact]
    public void AccountTemplates_RenderLinksAndEncodeDisplayNames()
    {
        foreach (var html in new[]
        {
            EmailTemplates.AccountSetup(Name, Link),
            EmailTemplates.Welcome(Name, Link),
            EmailTemplates.AccountActivation(Name, Link),
            EmailTemplates.PasswordReset(Name, Link),
        })
        {
            Assert.Contains($"href=\"{Link}\"", html);
            Assert.Contains(EncodedName, html);
            Assert.DoesNotContain(Name, html);
        }
    }

    [Fact]
    public void InvitationTemplates_RenderTheInvitationLink()
    {
        var admin = EmailTemplates.TenantAdminInvitation(Recipient, Link, Name);
        var user = EmailTemplates.TenantUserInvitation(Recipient, Link, Name);
        var newTenant = EmailTemplates.NewTenantInvitation(Recipient, Link);

        Assert.Contains(EncodedName, admin);
        Assert.Contains(EncodedName, user);
        Assert.All(new[] { admin, user, newTenant }, html => Assert.Contains($"href=\"{Link}\"", html));
    }

    [Fact]
    public void OtpAndDeactivationTemplates_RenderEncodedDisplayNames()
    {
        const string code = "104293";
        var otp = EmailTemplates.EmailVerificationOtp(Name, code);
        var deactivation = EmailTemplates.AccountDeactivation(Name);

        Assert.Contains(code, otp);
        Assert.Contains(EncodedName, otp);
        Assert.Contains(EncodedName, deactivation);
    }
}
