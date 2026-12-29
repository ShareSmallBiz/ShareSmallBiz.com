using ShareSmallBiz.Portal.Data;
using ShareSmallBiz.Portal.Data.Entities;
using ShareSmallBiz.Portal.Infrastructure.Services;
using System.Data;

namespace ShareSmallBiz.Portal.Areas.Admin.Controllers;

[RequestSizeLimit(10 * 1024 * 1024)] // 10 MB limit
[RequestFormLimits(MultipartBodyLengthLimit = 10 * 1024 * 1024)]
public class UserRolesController(
    ShareSmallBizUserContext _context,
    ShareSmallBizUserManager _userManager,
    RoleManager<IdentityRole> _roleManager,
    UserCleanupService _cleanup,
    ApprovalEmailService _approvalEmail,
    ProfileImageService _profileImages,
    UserProvider _userProvider,
    IWebHostEnvironment _webHostEnvironment,
    ILogger<UserRolesController> _logger) :
    AdminBaseController(_context, _userManager, _roleManager)
{
    private const string PendingView = "pending";
    private const string UnconfirmedView = "unconfirmed";

    /// <summary>Returns to the approval queue or clean-up list when the action started there, otherwise to the full list.</summary>
    private IActionResult RedirectToList(string? view) =>
        RedirectToAction("Index", view is PendingView or UnconfirmedView ? new { view } : null);

    /// <summary>Gives a member the User role, which lets them post.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(string userId, string? view = null)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user == null)
            return NotFound();

        var wasMember = await _userManager.IsInRoleAsync(user, "User");
        var result = await _userManager.ApproveAsync(user);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = "Could not approve user. " + string.Join(", ", result.Errors.Select(e => e.Description));
            return RedirectToList(view);
        }

        _logger.LogInformation("Admin {Admin} approved user {UserId}", User.Identity?.Name, user.Id);
        TempData["SuccessMessage"] = $"{user.UserName} can now post. They need to sign out and back in.";
        if (!wasMember)
            await EmailApprovedAsync([user]);
        return RedirectToList(view);
    }

    /// <summary>Approves or locks the ticked accounts, or shows what would be deleted. Ids are comma-separated.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Bulk(string? userIds, string operation, string? view = null)
    {
        var ids = SplitIds(userIds);
        if (ids.Count == 0)
        {
            TempData["ErrorMessage"] = "Tick at least one user first.";
            return RedirectToList(view);
        }

        if (operation == "delete")
        {
            var (delete, keep) = await _cleanup.CheckAsync(ids);
            return View("ConfirmDelete", new ConfirmDeleteUsersViewModel
            {
                Delete = await CreateDatedModelsAsync(delete),
                Keep = await CreateDatedModelsAsync(keep),
                ListView = view
            });
        }

        if (operation is not ("approve" or "lock"))
            return BadRequest();

        var done = 0;
        var skipped = new List<string>();
        var approved = new List<ShareSmallBizUser>();
        foreach (var id in ids)
        {
            var user = await _userManager.FindByIdAsync(id);
            if (user == null)
                continue;

            // Locking an admin here could shut everyone out; approving a locked account would do nothing.
            var allowed = operation == "lock"
                ? !await _userManager.IsInRoleAsync(user, "Admin")
                : !await _userManager.IsLockedOutAsync(user);
            var wasMember = await _userManager.IsInRoleAsync(user, "User");
            var result = !allowed ? null
                : operation == "lock" ? await _userManager.BlockAsync(user)
                : await _userManager.ApproveAsync(user);

            if (result?.Succeeded == true)
            {
                done++;
                if (operation == "approve" && !wasMember)
                    approved.Add(user);
            }
            else
                skipped.Add(user.UserName ?? user.Id);
        }

        _logger.LogInformation("Admin {Admin} used {Operation} on {Count} users", User.Identity?.Name, operation, done);
        TempData["SuccessMessage"] = operation == "lock"
            ? $"Locked: {done}."
            : $"Approved: {done}. They need to sign out and back in before they can post.";
        if (skipped.Count > 0)
        {
            var reason = operation == "lock" ? "admins can't be locked here" : "locked, or email not confirmed";
            TempData["ErrorMessage"] = $"Skipped {skipped.Count} ({reason}): {string.Join(", ", skipped.Take(10))}{(skipped.Count > 10 ? " and more" : "")}";
        }
        await EmailApprovedAsync(approved);
        return RedirectToList(view);
    }

    /// <summary>Tells newly approved members they can post, and shows the admin who could not be emailed.</summary>
    private async Task EmailApprovedAsync(List<ShareSmallBizUser> approved)
    {
        // After one failure the mail server is probably down, so don't wait for it again for everyone else.
        var sent = 0;
        while (sent < approved.Count && await _approvalEmail.SendApprovedAsync(approved[sent]))
            sent++;

        if (sent > 0)
            TempData["SuccessMessage"] += sent == 1 ? " We emailed 1 person to tell them." : $" We emailed {sent} people to tell them.";
        if (sent < approved.Count)
        {
            var names = string.Join(", ", approved.Skip(sent).Select(u => u.UserName));
            TempData["ErrorMessage"] = $"{TempData["ErrorMessage"]} Approved, but the email telling them may not have been sent: {names}.".Trim();
        }
    }

    /// <summary>Deletes the accounts shown on the confirmation page. Ones that are no longer unused stay.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteSelected(string? userIds, string? view = null)
    {
        var count = await _cleanup.DeleteAsync(SplitIds(userIds), onlyUnconfirmed: view == UnconfirmedView, User.Identity?.Name);
        TempData["SuccessMessage"] = $"Deleted: {count}.";
        return RedirectToList(view);
    }

    // One field instead of one per account, because ASP.NET Core refuses forms with more than 1,024 values.
    private static List<string> SplitIds(string? userIds) =>
        (userIds ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries).Distinct().ToList();

    private async Task<List<UserModel>> CreateDatedModelsAsync(List<ShareSmallBizUser> users)
    {
        var firstLogins = await GetFirstLoginsAsync();

        return users.Select(u => new UserModel(u) { KnownSince = GetKnownSince(u, firstLogins) }).ToList();
    }

    private Task<Dictionary<string, DateTime>> GetFirstLoginsAsync() =>
        _context.LoginHistories
            .GroupBy(lh => lh.UserId)
            .Select(g => new { UserId = g.Key, First = g.Min(lh => lh.LoginTime) })
            .ToDictionaryAsync(x => x.UserId, x => x.First);

    /// <summary>The earliest date an account is known to have existed, for accounts without a sign-up date.</summary>
    private static DateTime? GetKnownSince(ShareSmallBizUser user, Dictionary<string, DateTime> firstLogins)
    {
        DateTime? changed = user.LastModified == default ? null : user.LastModified;
        DateTime? login = firstLogins.TryGetValue(user.Id, out var first) ? first : null;
        return changed < login ? changed : login ?? changed;
    }

    private async Task<List<string>> GetUserRoles(ShareSmallBizUser user) =>
        new List<string>(await _userManager.GetRolesAsync(user));

    private async Task<UserModel> CreateUserModelAsync(ShareSmallBizUser user)
    {
        var userModel = new UserModel(user);

        // Add roles to the model
        userModel.Roles = await GetUserRoles(user);

        // Check lock status
        userModel.IsLockedOut = await _userManager.IsLockedOutAsync(user);

        // Initialize the profile picture properties
        if (!string.IsNullOrEmpty(user.ProfilePictureUrl))
        {
            userModel.HasProfilePicture = true;
            userModel.ProfilePicturePreview = user.ProfilePictureUrl;
        }

        return userModel;
    }

    /// <summary>Stops admins from shutting themselves out. Another admin can still do it.</summary>
    private bool IsMe(string userId)
    {
        if (userId != _userManager.GetUserId(User))
            return false;

        TempData["ErrorMessage"] = "You can't delete or lock your own account, or remove your own Admin role. Ask another admin.";
        return true;
    }

    [HttpPost]
    public async Task<IActionResult> Delete(string userId, string? view = null)
    {
        if (IsMe(userId))
            return RedirectToList(view);

        var user = await _userManager.FindByIdAsync(userId);
        if (user == null)
            return NotFound();

        var result = await _userManager.DeleteAsync(user);
        if (result.Succeeded)
        {
            TempData["SuccessMessage"] = "User deleted successfully.";
            return RedirectToList(view);
        }

        TempData["ErrorMessage"] = "Could not delete user. " + string.Join(", ", result.Errors.Select(e => e.Description));
        return RedirectToList(view);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string userId)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user == null)
            return NotFound();

        return View(await AddAccountDetailsAsync(await CreateUserModelAsync(user), user));
    }

    /// <summary>Fills in what the edit page shows beside the form.</summary>
    private async Task<UserModel> AddAccountDetailsAsync(
        UserModel model, ShareSmallBizUser user, Dictionary<string, string?>? social = null)
    {
        model.Roles = await GetUserRoles(user);
        model.IsLockedOut = await _userManager.IsLockedOutAsync(user);
        model.IsEmailConfirmed = user.EmailConfirmed;
        model.LastModified = user.LastModified;
        model.HasProfilePicture = !string.IsNullOrEmpty(user.ProfilePictureUrl);
        model.ProfilePicturePreview = user.ProfilePictureUrl;
        await _context.Entry(user).Collection(u => u.SocialLinks).LoadAsync();
        ViewData["Social"] = SocialSites.All.ToDictionary(site => site.Name, site =>
            social != null && social.TryGetValue(site.Name, out var typed) ? typed
                : user.SocialLinks.FirstOrDefault(l => l.Platform == site.Name)?.Url);
        model.PostCount = await _context.Posts.CountAsync(p => p.AuthorId == user.Id);
        model.LikeCount = await _context.PostLikes.CountAsync(l => l.UserId == user.Id);
        model.Posts = await _context.Posts.Where(p => p.AuthorId == user.Id)
            .OrderByDescending(p => p.CreatedDate).Take(3)
            .Select(p => new DiscussionModel { Id = p.Id, Title = p.Title, CreatedDate = p.CreatedDate })
            .ToListAsync();
        return model;
    }

    /// <summary>What is wrong with the chosen profile picture, or null when it can be used.</summary>
    private static (string Field, string Message)? CheckPicture(UserModel model) => model.ProfilePictureOption switch
    {
        "upload" when model.ProfilePictureFile is not { Length: > 0 } =>
            (nameof(model.ProfilePictureFile), "Choose a picture to upload."),
        "upload" when model.ProfilePictureFile.Length > ProfileImageService.MaxUploadBytes =>
            (nameof(model.ProfilePictureFile), "The picture must be 8 MB or smaller."),
        "url" when ProfileImageService.CleanAddress(model.ProfilePictureUrl) == null =>
            (nameof(model.ProfilePictureUrl), "Enter the picture's full address, starting with https://."),
        _ => null
    };

    /// <summary>
    /// Handles POST requests for editing user information
    /// </summary>
    /// <param name="model">User model containing updated information</param>
    /// <param name="social">Addresses typed for each social site, by site name</param>
    /// <returns>Redirect to Index on success, or the edit view with errors</returns>
    [HttpPost]
    public async Task<IActionResult> Edit(UserModel model, Dictionary<string, string?>? social = null)
    {
        _logger.LogInformation("Edit POST method called for user ID: {UserId}", model?.Id ?? "null");

        if (model == null)
        {
            _logger.LogWarning("Edit POST received null model");
            TempData["ErrorMessage"] = "No user data was submitted.";
            return RedirectToAction("Index");
        }

        try
        {
            // Get the user by ID
            var user = await _userManager.FindByIdAsync(model.Id);
            if (user == null)
            {
                _logger.LogWarning("User with ID {UserId} not found", model.Id);
                return NotFound();
            }

            // The form shows its own message for these; other fields may be blank.
            if (string.IsNullOrWhiteSpace(model.Email) || string.IsNullOrWhiteSpace(model.UserName))
                return View(await AddAccountDetailsAsync(model, user, social));

            // Only addresses being changed are checked, so an old bad one doesn't stop other edits
            await _context.Entry(user).Collection(u => u.SocialLinks).LoadAsync();
            var changedLinks = SocialSites.All
                .Where(site => social?.ContainsKey(site.Name) == true)
                .Select(site => (site.Name, Text: social![site.Name]?.Trim() ?? string.Empty))
                .Where(link => link.Text != (user.SocialLinks.FirstOrDefault(l => l.Platform == link.Name)?.Url ?? string.Empty))
                .ToList();
            var badLinks = changedLinks.Where(link => link.Text.Length > 0 && SocialSites.Clean(link.Name, link.Text) == null).ToList();
            var publicPhone = PublicPhoneNumber.Clean(model.PublicPhone);
            var badPhone = publicPhone == null && !string.IsNullOrWhiteSpace(model.PublicPhone);
            // A blank address is only a mistake when that option is chosen
            ModelState.Remove(nameof(model.ProfilePictureUrl));
            var pictureError = CheckPicture(model);
            var customUrl = string.IsNullOrWhiteSpace(model.CustomProfileUrl) ? null : model.CustomProfileUrl.Trim();
            ModelState.Remove(nameof(model.CustomProfileUrl));
            var addressError = customUrl == user.CustomProfileUrl ? null
                : await _userProvider.CheckCustomProfileUrlAsync(user.Id, customUrl);
            if (badLinks.Count > 0 || badPhone || pictureError != null || addressError != null)
            {
                if (addressError != null)
                    ModelState.AddModelError(nameof(model.CustomProfileUrl), addressError);
                if (pictureError is { } problem)
                    ModelState.AddModelError(problem.Field, problem.Message);
                foreach (var link in badLinks)
                    ModelState.AddModelError($"social[{link.Name}]", SocialSites.Error(link.Name));
                if (badPhone)
                    ModelState.AddModelError(nameof(model.PublicPhone), PublicPhoneNumber.Error);
                return View(await AddAccountDetailsAsync(model, user, social));
            }

            var pictureUrl = user.ProfilePictureUrl;
            switch (model.ProfilePictureOption)
            {
                case "upload":
                    pictureUrl = (await _profileImages.ProcessProfileImageAsync(model.ProfilePictureFile!, user.Id)).MainImageUrl;
                    if (string.IsNullOrEmpty(pictureUrl))
                    {
                        ModelState.AddModelError(nameof(model.ProfilePictureFile), "That file could not be used as a picture. Try a JPG or PNG.");
                        return View(await AddAccountDetailsAsync(model, user, social));
                    }
                    break;
                case "url":
                    pictureUrl = ProfileImageService.CleanAddress(model.ProfilePictureUrl);
                    break;
                case "remove":
                    pictureUrl = null;
                    break;
            }

            _logger.LogInformation("Processing edit for user {UserName} ({Email})", user.UserName, user.Email);

            // Update basic user properties
            bool needsUpdate = false;

            // Track original values for logging
            var originalEmail = user.Email;
            var originalUserName = user.UserName;

            if (user.Email != model.Email)
            {
                _logger.LogDebug("Updating email from {OldEmail} to {NewEmail}", user.Email, model.Email);
                user.Email = model.Email;
                user.NormalizedEmail = model.Email.ToUpper();
                needsUpdate = true;
            }

            if (user.FirstName != model.FirstName)
            {
                _logger.LogDebug("Updating first name from {OldFirstName} to {NewFirstName}", user.FirstName, model.FirstName);
                user.FirstName = model.FirstName;
                needsUpdate = true;
            }

            if (user.LastName != model.LastName)
            {
                _logger.LogDebug("Updating last name from {OldLastName} to {NewLastName}", user.LastName, model.LastName);
                user.LastName = model.LastName;
                needsUpdate = true;
            }

            if (user.UserName != model.UserName)
            {
                _logger.LogDebug("Updating username from {OldUserName} to {NewUserName}", user.UserName, model.UserName);
                user.UserName = model.UserName;
                user.NormalizedUserName = model.UserName.ToUpper();
                needsUpdate = true;
            }

            if (user.DisplayName != model.DisplayName)
            {
                _logger.LogDebug("Updating display name from {OldDisplayName} to {NewDisplayName}", user.DisplayName, model.DisplayName);
                user.DisplayName = model.DisplayName;
                needsUpdate = true;
            }

            if (user.Bio != model.Bio)
            {
                _logger.LogDebug("Updating user bio");
                user.Bio = model.Bio;
                needsUpdate = true;
            }

            if (user.WebsiteUrl != model.WebsiteUrl)
            {
                _logger.LogDebug("Updating website URL from {OldUrl} to {NewUrl}", user.WebsiteUrl, model.WebsiteUrl);
                user.WebsiteUrl = model.WebsiteUrl;
                needsUpdate = true;
            }

            var city = model.City?.Trim();
            var businessType = BusinessTypes.Clean(model.BusinessType);
            if (user.City != city || user.BusinessType != businessType)
            {
                user.City = city;
                user.BusinessType = businessType;
                needsUpdate = true;
            }

            if (user.PublicPhone != publicPhone)
            {
                user.PublicPhone = publicPhone;
                needsUpdate = true;
            }

            if (user.CustomProfileUrl != customUrl)
            {
                user.CustomProfileUrl = customUrl;
                needsUpdate = true;
            }

            if (user.ProfilePictureUrl != pictureUrl)
            {
                user.ProfilePictureUrl = pictureUrl;
                needsUpdate = true;
            }

            foreach (var link in changedLinks)
            {
                _userManager.SetSocialLink(user, link.Name, SocialSites.Clean(link.Name, link.Text));
                needsUpdate = true;
            }

            // Update user if changes were made
            if (needsUpdate)
            {
                try
                {
                    user.LastModified = DateTime.UtcNow;
                    var result = await _userManager.UpdateAsync(user);

                    if (!result.Succeeded)
                    {
                        _logger.LogWarning("Failed to update user {UserId}. Errors: {Errors}",
                            model.Id, string.Join(", ", result.Errors.Select(e => e.Description)));

                        foreach (var error in result.Errors)
                        {
                            ModelState.AddModelError(string.Empty, error.Description);
                        }

                        return View(await AddAccountDetailsAsync(model, user, social));
                    }

                    _logger.LogInformation("User {UserId} updated successfully", model.Id);
                    TempData["SuccessMessage"] = "User updated successfully.";
                }
                catch (Exception updateEx)
                {
                    _logger.LogError(updateEx, "Error calling UpdateAsync for user {UserId}", model.Id);
                    ModelState.AddModelError(string.Empty, "An error occurred while saving changes: " + updateEx.Message);

                    return View(await AddAccountDetailsAsync(model, user, social));
                }
            }
            else
            {
                _logger.LogInformation("No changes detected for user {UserId}", model.Id);
                TempData["SuccessMessage"] = "No changes were made.";
            }

            return RedirectToAction("Index");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception in Edit POST for user {UserId}", model.Id);
            TempData["ErrorMessage"] = "An unexpected error occurred: " + ex.Message;

            try
            {
                return View(model);
            }
            catch
            {
                // If we can't even recover to show the view, redirect to index
                return RedirectToAction("Index");
            }
        }
    }

    [HttpGet]
    [Route("Admin/UserRoles")]
    public async Task<IActionResult> Index(string emailConfirmed = "true", string role = "", string? view = null)
    {
        var awaitingApproval = await _userManager.GetUsersAwaitingApprovalAsync();
        var isPending = view == PendingView;
        var neverConfirmed = await _cleanup.GetNeverConfirmedAsync();
        var isUnconfirmed = view == UnconfirmedView;
        if (isPending || isUnconfirmed)
        {
            emailConfirmed = isPending ? "true" : "false";
            role = "";
        }

        var users = isPending ? awaitingApproval
            : isUnconfirmed ? neverConfirmed
            : await _userManager.Users
                .OrderByDescending(u => u.SignedUpDate ?? u.LastModified)
                .ToListAsync();

        // Fetch login history data efficiently
        var loginHistories = await _context.LoginHistories
            .Where(lh => lh.Success)
            .GroupBy(lh => lh.UserId)
            .Select(g => new
            {
                UserId = g.Key,
                LastLogin = g.Max(lh => lh.LoginTime),
                LoginCount = g.Count()
            })
            .ToDictionaryAsync(x => x.UserId);

        var firstLogins = await GetFirstLoginsAsync();

        var userModels = new List<UserModel>();
        foreach (var user in users)
        {
            var userModel = await CreateUserModelAsync(user);

            userModel.KnownSince = GetKnownSince(user, firstLogins);
            if (isPending)
                userModel.SpamHints = SpamHints.For(user);

            // Populate login history data if available
            if (loginHistories.TryGetValue(user.Id, out var history))
            {
                userModel.LastLogin = history.LastLogin;
                userModel.LoginCount = history.LoginCount;
            }
            else
            {
                userModel.LastLogin = null;
                userModel.LoginCount = 0;
            }

            userModels.Add(userModel);
        }

        // Filter user models based on email confirmation and role
        if (bool.TryParse(emailConfirmed, out var isConfirmed)) // "all" shows everyone
        {
            userModels = userModels.Where(u => u.IsEmailConfirmed == isConfirmed).ToList();
        }

        if (!string.IsNullOrEmpty(role))
        {
            userModels = userModels.Where(u => u.Roles.Contains(role)).ToList();
        }

        // Get all available roles for the filter dropdown
        ViewBag.Roles = await _roleManager.Roles
            .Select(r => r.Name)
            .OrderBy(r => r)
            .ToListAsync();

        // Set the current filter values for the view
        ViewBag.CurrentEmailConfirmed = emailConfirmed;
        ViewBag.CurrentRole = role;

        ViewBag.ListView = isPending || isUnconfirmed ? view : null;
        ViewBag.NeverConfirmed = neverConfirmed.Count;
        ViewBag.AwaitingApproval = awaitingApproval.Count;

        // Add dashboard summary stats for users
        ViewBag.TotalUsers = await _userManager.Users.CountAsync();
        ViewBag.VerifiedUsers = await _userManager.Users.CountAsync(u => u.EmailConfirmed);
        ViewBag.UnverifiedUsers = ViewBag.TotalUsers - ViewBag.VerifiedUsers;

        return View(userModels);
    }

    [HttpPost]
    public async Task<IActionResult> LockUnlock(string userId, string? view = null)
    {
        if (IsMe(userId))
            return RedirectToList(view);

        var user = await _userManager.FindByIdAsync(userId);
        if (user == null)
            return NotFound();

        if (await _userManager.IsLockedOutAsync(user))
            await _userManager.SetLockoutEndDateAsync(user, null);
        else
            await _userManager.BlockAsync(user);

        TempData["SuccessMessage"] = await _userManager.IsLockedOutAsync(user)
            ? "User locked successfully."
            : "User unlocked successfully.";

        return RedirectToList(view);
    }

    [HttpGet]
    public async Task<IActionResult> Manage(string userId)
    {
        ViewBag.userId = userId;
        var user = await _userManager.FindByIdAsync(userId);
        if (user == null)
        {
            TempData["ErrorMessage"] = "That user no longer exists.";
            return RedirectToList(null);
        }
        ViewBag.UserName = user.UserName;

        var model = new List<ManageUserRolesVM>();
        foreach (var role in _roleManager.Roles.OrderBy(r => r.Name))
        {
            var roleVm = new ManageUserRolesVM
            {
                RoleId = role.Id,
                RoleName = role.Name,
                Selected = await _userManager.IsInRoleAsync(user, role.Name)
            };
            model.Add(roleVm);
        }
        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> Manage(List<ManageUserRolesVM> model, string userId)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user == null)
        {
            TempData["ErrorMessage"] = "That user no longer exists.";
            return RedirectToList(null);
        }

        var roles = await _userManager.GetRolesAsync(user);
        var selected = model.Where(x => x.Selected).Select(x => x.RoleName).ToList();
        if (roles.Contains("Admin") && !selected.Contains("Admin") && IsMe(userId))
            return RedirectToAction("Edit", new { userId });

        // Add before removing, so a failure never leaves the user with fewer roles than intended.
        var result = await _userManager.AddToRolesAsync(user, selected.Except(roles));
        if (result.Succeeded)
            result = await _userManager.RemoveFromRolesAsync(user, roles.Except(selected));
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = "Could not update roles. " + string.Join(", ", result.Errors.Select(e => e.Description));
            return RedirectToAction("Edit", new { userId });
        }

        TempData["SuccessMessage"] = "User roles updated successfully.";
        if (!roles.Contains("User") && await _userManager.IsInRoleAsync(user, "User")
            && user.EmailConfirmed && !await _userManager.IsLockedOutAsync(user))
        {
            await EmailApprovedAsync([user]);
        }
        return RedirectToAction("Edit", new { userId });
    }

    [HttpGet]
    public IActionResult CreateBusinessUser()
    {
        // Return view for creating a business user
        return View(new CreateBusinessUserModel());
    }

    [HttpPost]
    public async Task<IActionResult> CreateBusinessUser(CreateBusinessUserModel model)
    {
        // Optional on this form, although the shared user model requires them.
        ModelState.Remove(nameof(model.WebsiteUrl));
        ModelState.Remove(nameof(model.Bio));
        if (!ModelState.IsValid)
            return View(model);

        // Create the user
        var user = new ShareSmallBizUser
        {
            UserName = model.Email,
            Email = model.Email,
            FirstName = model.FirstName,
            LastName = model.LastName,
            DisplayName = string.IsNullOrWhiteSpace(model.CompanyName) ? $"{model.FirstName} {model.LastName}".Trim() : model.CompanyName.Trim(),
            PhoneNumber = model.BusinessPhone,
            SignedUpDate = DateTime.UtcNow,
            Slug = model.Email.ToLower().Replace("@", "-at-"),
            EmailConfirmed = true, // Auto-confirm email to bypass verification
            Bio = model.Bio,
            WebsiteUrl = model.WebsiteUrl,
            LastModified = DateTime.UtcNow
        };


        // Create user with generated password
        var password = ShareSmallBizUserManager.GeneratePassword();
        var result = await _userManager.CreateAsync(user, password);

        if (result.Succeeded)
        {
            // An account an admin creates needs no approval, so it can post right away.
            await _userManager.AddToRolesAsync(user, ["Business", "User"]);

            // Save temporary password to show to admin
            TempData["NewUserPassword"] = password;
            TempData["NewUserEmail"] = user.Email;

            return RedirectToAction("BusinessUserCreated");
        }

        // If we got this far, something failed
        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(string.Empty, error.Description);
        }

        return View(model);
    }

    [HttpGet]
    public IActionResult BusinessUserCreated()
    {
        // Display the created user information and password
        ViewBag.Password = TempData["NewUserPassword"];
        ViewBag.Email = TempData["NewUserEmail"];
        return View();
    }
}