using Application.DTOs.Invitations;
using FluentValidation;

namespace Application.Validators.Invitations;

public class AcceptTenantAdminInvitationRequestValidator
    : AbstractValidator<AcceptTenantAdminInvitationRequest>
{
    public AcceptTenantAdminInvitationRequestValidator()
    {
        InvitationAcceptanceRules.ApplyCommon(this);
        InvitationAcceptanceRules.RequireAddress(this, request => request.Address!, "Address is required.");
    }
}
