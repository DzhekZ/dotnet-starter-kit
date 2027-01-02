using Finbuckle.MultiTenant.Abstractions;
using FSH.Framework.Core.Exceptions;
using FSH.Framework.Jobs.Services;
using FSH.Framework.Mailing;
using FSH.Framework.Mailing.Services;
using FSH.Framework.Shared.Multitenancy;
using FSH.Modules.Identity.Contracts.Services;
using FSH.Modules.Identity.Data;
using FSH.Modules.Identity.Domain;
using FSH.Modules.Identity.Localization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using System.Net;
using System.Collections.ObjectModel;
using System.Text;

namespace FSH.Modules.Identity.Services;

internal sealed class UserPasswordService(
    UserManager<FshUser> userManager,
    IdentityDbContext db,
    IJobService jobService,
    IMailService mailService,
    ITenantContext<AppTenantInfo, string> multiTenantContextAccessor,
    IPasswordHistoryService passwordHistoryService,
    IPasswordExpiryService passwordExpiryService) : IUserPasswordService
{
    public async Task ForgotPasswordAsync(string email, string origin, CancellationToken cancellationToken = default)
    {
        EnsureValidTenant();

        var user = await userManager.FindByEmailAsync(email);

        // Anti-enumeration: respond identically regardless of registration — a real user gets the
        // reset email; an unknown or email-less account silently no-ops with the same 200.
        if (user is null || string.IsNullOrWhiteSpace(user.Email))
        {
            return;
        }

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        token = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

        // Build the SPA reset link with QueryHelpers (matches GetEmailVerificationUriAsync): trim any trailing
        // slash from the configured origin (Uri.ToString adds one for a host-only URL → "//reset-password"
        // misses the client route) and include the tenant the reset page requires. QueryHelpers URL-encodes
        // each value, so reserved chars in the email (e.g. '+') survive.
        var resetPasswordUri = QueryHelpers.AddQueryString(
            $"{origin.TrimEnd('/')}/reset-password",
            new Dictionary<string, string?>
            {
                ["token"] = token,
                ["email"] = email,
                ["tenant"] = multiTenantContextAccessor?.TenantInfo?.Id,
            });
        // The body is sent as text/html, so the link has to be an anchor: a bare URL in an HTML part is
        // not auto-linked by most clients, which is how the reset link reached users as dead text.
        var mailRequest = new MailRequest(
            new Collection<string> { user.Email },
            "Reset Password",
            HtmlEmail.LinkAction(
                heading: "Reset your password",
                intro: "Use the link below to choose a new password.",
                actionUrl: resetPasswordUri,
                actionLabel: "Reset password"),
            textBody: $"Please reset your password using the following link: {resetPasswordUri}");

        jobService.Enqueue(() => mailService.SendAsync(mailRequest, CancellationToken.None));
    }

    public async Task ResetPasswordAsync(string email, string password, string token, CancellationToken cancellationToken = default)
    {
        EnsureValidTenant();

        var user = await userManager.FindByEmailAsync(email);
        try
        {
            token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token));
        }
        catch (FormatException)
        {
            throw ResetFailed();
        }

        if (user is null || !(await userManager.ResetPasswordAsync(user, token, password).ConfigureAwait(false)).Succeeded)
        {
            throw ResetFailed();
        }

        await CompletePasswordChangeAsync(user, true, cancellationToken).ConfigureAwait(false);
    }

    private static CustomException ResetFailed() =>
        new CustomException("error resetting password", [], HttpStatusCode.BadRequest)
            .Localized<IdentityResources>("Identity.ErrorResettingPassword");

    public async Task ChangePasswordAsync(string password, string newPassword, string confirmNewPassword, string userId, CancellationToken cancellationToken = default)
    {
        var user = await userManager.FindByIdAsync(userId);

        _ = user ?? throw new NotFoundException("user not found").Localized<IdentityResources>("Identity.UserNotFound");

        var result = await userManager.ChangePasswordAsync(user, password, newPassword);

        if (!result.Succeeded)
        {
            var errors = result.Errors.Select(e => e.Description).ToList();
            throw new CustomException("failed to change password", errors)
                .Localized<IdentityResources>("Identity.FailedToChangePassword");
        }

        await CompletePasswordChangeAsync(user, false, cancellationToken).ConfigureAwait(false);

        // Update password expiry date
        await passwordExpiryService.UpdateLastPasswordChangeDateAsync(userId, cancellationToken);

        // Save to history
        await passwordHistoryService.SavePasswordHistoryAsync(userId, cancellationToken);
    }

    private async Task CompletePasswordChangeAsync(FshUser user, bool wasReset, CancellationToken cancellationToken)
    {
        string? tenantId = multiTenantContextAccessor.TenantInfo?.Id;
        user.RefreshToken = null;
        user.RefreshTokenExpiryTime = default;
        user.RecordPasswordChanged(wasReset, tenantId);
        var sessions = await db.UserSessions.AsTracking()
            .Where(s => s.UserId == user.Id && !s.IsRevoked)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var session in sessions)
        {
            session.Revoke(user.Id, "Password changed", tenantId);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private void EnsureValidTenant()
    {
        if (string.IsNullOrWhiteSpace(multiTenantContextAccessor?.TenantInfo?.Id))
        {
            throw new UnauthorizedException("invalid tenant").Localized("Error.InvalidTenant");
        }
    }
}
