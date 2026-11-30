namespace Application.Common;

public static class ActivityActions
{
    private const string UpdatedAction = "Updated";
    private const string DeletedAction = "Deleted";

    public static class Auth
    {
        public const string Login = "Login";
        public const string Logout = "Logout";
        public const string Refresh = "Refresh";
        public const string ForgotPassword = "ForgotPassword";
        public const string ResetPassword = "ResetPassword";
        public const string EmailVerified = "EmailVerified";
        public const string VerificationOtpResent = "VerificationOtpResent";
    }

    public static class Users
    {
        public const string Created = "Created";
        public const string Updated = UpdatedAction;
        public const string Deleted = DeletedAction;
    }

    public static class Roles
    {
        public const string Created = "Created";
        public const string Updated = UpdatedAction;
        public const string Deleted = DeletedAction;
    }

    public static class Tenants
    {
        public const string Onboarded = "Onboarded";
        public const string Updated = UpdatedAction;
        public const string Deleted = DeletedAction;
    }

    public static class Files
    {
        public const string Uploaded = "Uploaded";
        public const string Deleted = DeletedAction;
    }

    public static class Subscriptions
    {
        public const string PlanChanged = "PlanChanged";
    }

    public static class TenantConfig
    {
        public const string Updated = UpdatedAction;
    }

    public static class Emails
    {
        public const string BroadcastSent = "BroadcastSent";
    }

    public static class Onboarding
    {
        public const string TenantAdminCreated = "TenantAdminCreated";
        public const string TenantAdminInvited = "TenantAdminInvited";
        public const string TenantUserCreated = "TenantUserCreated";
        public const string TenantUserInvited = "TenantUserInvited";
        public const string AccountSetupCompleted = "AccountSetupCompleted";
        public const string InvitationAccepted = "InvitationAccepted";
        public const string InvitationRevoked = "InvitationRevoked";
        public const string OnboardingEmailResent = "OnboardingEmailResent";
        public const string UserActivated = "UserActivated";
        public const string UserDeactivated = "UserDeactivated";
    }
}
