using Application.DTOs.Invitations;
using FluentValidation;

namespace Application.Validators.Invitations;

public class AcceptTenantUserInvitationRequestValidator
    : AbstractValidator<AcceptTenantUserInvitationRequest>
{
    public AcceptTenantUserInvitationRequestValidator()
    {
        InvitationAcceptanceRules.ApplyCommon(this);
        InvitationAcceptanceRules.RequireAddress(this, request => request.Address!, "Address is required.");
    }
}
