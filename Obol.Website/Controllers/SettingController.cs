using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Obol.Library.Validation;
using Obol.Sdk;
using Obol.Sdk.Models;
using Obol.Website.Model;
using Obol.Website.Security;

namespace Obol.Website.Controllers;

/// <summary>
/// Settings: the password, the accounts (admins), signing out.
/// </summary>
/// <param name="apiClient">The API client.</param>
/// <param name="options">Sign-in settings.</param>
public sealed class SettingController(ObolClient apiClient, IOptions<WebsiteOptions> options) : WebsiteBaseController(apiClient)
{
    /// <summary>The Settings screen.</summary>
    /// <param name="discord">What just happened with Discord (linked, unlinked, taken, failed, needs-password), for a note.</param>
    /// <returns>The view.</returns>
    [HttpGet("/settings")]
    public async Task<IActionResult> Index(string? discord = null)
    {
        var page = Shell(new SettingsPageModel { DiscordEnabled = options.Value.DiscordEnabled, DiscordNote = discord }, AppSection.Settings);
        return Screen("Index", await Screens.SettingsAsync(page, UserId));
    }

    /// <summary>Sends the browser to Discord to link a Discord account to this account.</summary>
    /// <returns>A redirect to Discord.</returns>
    [HttpPost("/settings/discord")]
    [ValidateAntiForgeryToken]
    public IActionResult DiscordLink()
    {
        if (!options.Value.DiscordEnabled)
        {
            return NotFound();
        }

        var properties = new AuthenticationProperties { RedirectUri = "/sign-in/discord/done" };
        properties.Items[DiscordAuthentication.ModeKey] = "link";
        return Challenge(properties, DiscordAuthentication.Scheme);
    }

    /// <summary>Unlinks the Discord account (only when the account has a password to sign in with).</summary>
    /// <returns>Back to Settings with a note.</returns>
    [HttpPost("/settings/discord/unlink")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DiscordUnlink()
    {
        try
        {
            await ApiClient.UserDiscordLinkAsync(new UserDiscordLinkRequest { Id = UserId });
        }
        catch (ObolApiException exception) when (exception.StatusCode == System.Net.HttpStatusCode.BadRequest)
        {
            return Redirect("/settings?discord=needs-password#discord");
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or ObolApiException)
        {
            return Redirect("/settings?discord=failed#discord");
        }

        return Redirect("/settings?discord=unlinked#discord");
    }

    /// <summary>Changes the password (other devices are signed out; this one stays).</summary>
    /// <param name="currentPassword">The current password.</param>
    /// <param name="newPassword">The new password.</param>
    /// <returns>Success, or the problems.</returns>
    [HttpPost("/settings/password")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Password([FromForm] string? currentPassword, [FromForm] string? newPassword)
    {
        try
        {
            var user = await ApiClient.UserPasswordAsync(new UserPasswordRequest { Id = UserId, CurrentPassword = currentPassword, NewPassword = newPassword });
            await ObolAuthentication.SignInAsync(HttpContext, user, true, options.Value.RememberDays);
            return Json(new AjaxResult());
        }
        catch (ObolApiException exception)
        {
            return Json(new AjaxResult { IsValid = false, ValidationErrors = [.. exception.ToValidationErrors()] });
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            return Json(new AjaxResult { IsValid = false, ValidationErrors = [new ApiValidationError(string.Empty, WebsiteBaseModel.ApiUnavailableMessage)] });
        }
    }

    /// <summary>Deletes an account and its portfolio (admins; or your own account).</summary>
    /// <param name="id">The account.</param>
    /// <returns>Success, or the problems.</returns>
    [HttpPost("/settings/delete-user")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteUser([FromForm] string? id)
    {
        var target = string.IsNullOrEmpty(id) ? UserId : id;
        if (target != UserId && !User.IsInRole("Admin"))
        {
            return Forbid();
        }

        try
        {
            await ApiClient.UserDeleteAsync(target);
            if (target == UserId)
            {
                await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }

            return Json(new AjaxResult());
        }
        catch (ObolApiException exception)
        {
            return Json(new AjaxResult { IsValid = false, ValidationErrors = [.. exception.ToValidationErrors()] });
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            return Json(new AjaxResult { IsValid = false, ValidationErrors = [new ApiValidationError(string.Empty, WebsiteBaseModel.ApiUnavailableMessage)] });
        }
    }
}
