using Application.DTOs.Invitations;
using FluentValidation;

namespace Application.Validators.Invitations;

public class AcceptTenantCreationInvitationRequestValidator
    : AbstractValidator<AcceptTenantCreationInvitationRequest>
{
    public AcceptTenantCreationInvitationRequestValidator()
    {
        InvitationAcceptanceRules.ApplyCommon(this);

        RuleFor(x => x.TenantName)
            .NotEmpty()
            .MaximumLength(200);

        InvitationAcceptanceRules.RequireAddress(this, request => request.TenantAddress!, "Company address is required.");
        InvitationAcceptanceRules.RequireAddress(this, request => request.UserAddress!, "Personal address is required.");
    }
}
