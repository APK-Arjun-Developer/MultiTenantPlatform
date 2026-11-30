using Application.DTOs.Common;
using Application.DTOs.Invitations;
using Application.Validators;
using FluentValidation;
using System.Linq.Expressions;

namespace Application.Validators.Invitations;

internal static class InvitationAcceptanceRules
{
    public static void ApplyCommon<T>(AbstractValidator<T> validator)
        where T : IInvitationAcceptanceRequest
    {
        validator.RuleFor(request => request.Token).NotEmpty();
        validator.RuleFor(request => request.FullName).NotEmpty().MaximumLength(200);
        validator.RuleFor(request => request.Phone)
            .MaximumLength(30)
            .When(request => request.Phone != null);
        validator.RuleFor(request => request.Password)
            .NotEmpty()
            .MinimumLength(8)
            .Matches("[A-Z]").WithMessage("Password must contain at least one uppercase letter.")
            .Matches("[a-z]").WithMessage("Password must contain at least one lowercase letter.")
            .Matches("[0-9]").WithMessage("Password must contain at least one digit.")
            .Matches("[^A-Za-z0-9]").WithMessage("Password must contain at least one special character.");
        validator.RuleFor(request => request.ConfirmPassword)
            .NotEmpty()
            .Equal(request => request.Password).WithMessage("Passwords do not match.");
    }

    public static void RequireAddress<T>(
        AbstractValidator<T> validator,
        Expression<Func<T, AddressRequest>> addressSelector,
        string message)
    {
        validator.RuleFor(addressSelector)
            .NotNull().WithMessage(message)
            .SetValidator(new AddressRequestValidator());
    }
}
