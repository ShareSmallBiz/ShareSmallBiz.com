#nullable disable
using ShareSmallBiz.Portal.Data;
using ShareSmallBiz.Portal.Data.Entities;
using ShareSmallBiz.Portal.Infrastructure.Services;
using System.Linq;

namespace ShareSmallBiz.Portal.Areas.Identity.Pages.Account.Manage
{
    public class IndexModel(
        ShareSmallBizUserManager userManager,
        SignInManager<ShareSmallBizUser> signInManager,
        ProfileImageService profileImageService,
        UserProvider userProvider) : PageModel
    {
        public string Username { get; set; }

        [TempData]
        public string StatusMessage { get; set; }

        [TempData]
        public string UserNameChangeLimitMessage { get; set; }

        [BindProperty]
        public InputModel Input { get; set; }
        
        /// <summary>
        /// Gets or sets the profile completeness score.
        /// </summary>
        public int ProfileCompletenessScore { get; set; }
        
        /// <summary>
        /// Gets or sets the list of incomplete profile fields.
        /// </summary>
        public List<string> IncompleteProfileFields { get; set; } = [];

        public class InputModel
        {
            [Required]
            [Display(Name = "First Name")]
            public string FirstName { get; set; }
            [Required]
            [Display(Name = "Last Name")]
            public string LastName { get; set; }

            [Required]
            [Display(Name = "Username")]
            public string Username { get; set; }

            [Phone]
            [Display(Name = "Phone number")]
            public string PhoneNumber { get; set; }

            // Profile picture url property
            [Display(Name = "Profile Picture URL")]
            public string ProfilePictureUrl { get; set; }

            [Display(Name = "Meta Description")]
            public string MetaDescription { get; set; }

            [Display(Name = "SEO Keywords (comma-separated)")]
            public string Keywords { get; set; }

            // Business Information
            [Display(Name = "Bio")]
            public string Bio { get; set; }

            [Display(Name = "Website")]
            public string WebsiteUrl { get; set; }

            [Display(Name = "Public phone number")]
            public string PublicPhone { get; set; }

            [MaxLength(100)]
            [Display(Name = "City")]
            public string City { get; set; }

            [Display(Name = "Business type")]
            public string BusinessType { get; set; }

            // Social Links
            [Display(Name = "YouTube channel")]
            public string YouTube { get; set; }

            [Display(Name = "LinkedIn")]
            public string LinkedIn { get; set; }

            [Display(Name = "Facebook")]
            public string Facebook { get; set; }

            [Display(Name = "Instagram")]
            public string Instagram { get; set; }

            // Profile picture file upload
            [Display(Name = "Profile Picture")]
            public IFormFile ProfilePictureFile { get; set; }
            
            // Profile picture option
            [Display(Name = "Profile Picture Option")]
            public string ProfilePictureOption { get; set; } = "keep"; // keep, upload, url, remove
        }

        private async Task LoadAsync(ShareSmallBizUser user, CancellationToken ct = default)
        {
            var userName = await userManager.GetUserNameAsync(user).ConfigureAwait(true);
            var phoneNumber = await userManager.GetPhoneNumberAsync(user).ConfigureAwait(true);

            Username = userName;
            ProfileCompletenessScore = user.ProfileCompletenessScore;
            
            // Calculate incomplete fields
            IncompleteProfileFields = [];
            
            if (string.IsNullOrWhiteSpace(user.ProfilePictureUrl))
                IncompleteProfileFields.Add("Profile Picture");
                
            if (string.IsNullOrWhiteSpace(user.Bio))
                IncompleteProfileFields.Add("Bio");
                
            if (string.IsNullOrWhiteSpace(user.FirstName) || string.IsNullOrWhiteSpace(user.LastName))
                IncompleteProfileFields.Add("Name");
                
            if (string.IsNullOrWhiteSpace(user.WebsiteUrl))
                IncompleteProfileFields.Add("Website");
                
            if (string.IsNullOrWhiteSpace(user.MetaDescription))
                IncompleteProfileFields.Add("Meta Description");
                
            if (!user.SocialLinks.Any())
                IncompleteProfileFields.Add("Social Links");

            Input = new InputModel
            {
                PhoneNumber = phoneNumber,
                Username = userName,
                FirstName = user.FirstName,
                LastName = user.LastName,
                ProfilePictureUrl = user.ProfilePictureUrl,
                MetaDescription = user.MetaDescription,
                Keywords = user.Keywords,
                Bio = user.Bio,
                WebsiteUrl = user.WebsiteUrl,
                PublicPhone = user.PublicPhone,
                City = user.City,
                BusinessType = user.BusinessType,
                YouTube = user.SocialLinks.FirstOrDefault(s => s.Platform == "YouTube")?.Url,
                LinkedIn = user.SocialLinks.FirstOrDefault(s => s.Platform == "LinkedIn")?.Url,
                Facebook = user.SocialLinks.FirstOrDefault(s => s.Platform == "Facebook")?.Url,
                Instagram = user.SocialLinks.FirstOrDefault(s => s.Platform == "Instagram")?.Url
            };
        }

        public async Task<IActionResult> OnGetAsync(CancellationToken ct = default)
        {
            var user = await userManager.GetFullUserAsync(User).ConfigureAwait(false);
            if (user == null)
            {
                return NotFound($"Unable to load user with ID '{userManager.GetUserId(User)}'.");
            }
            await LoadAsync(user, ct).ConfigureAwait(false);
            return Page();
        }

        public async Task<IActionResult> OnPostAsync(CancellationToken ct = default)
        {
            var user = await userManager.GetFullUserAsync(User).ConfigureAwait(false);
            if (user == null)
            {
                return NotFound($"Unable to load user with ID '{userManager.GetUserId(User)}'.");
            }

            // Only check addresses being changed, so an old bad one doesn't stop other edits
            foreach (var (site, text) in SocialInputs())
            {
                if (!string.IsNullOrWhiteSpace(text) && IsChanged(user, site, text) && SocialSites.Clean(site, text) == null)
                {
                    ModelState.AddModelError($"Input.{site}", SocialSites.Error(site));
                }
            }
            var publicPhone = PublicPhoneNumber.Clean(Input.PublicPhone);
            if (publicPhone == null && !string.IsNullOrWhiteSpace(Input.PublicPhone))
                ModelState.AddModelError("Input.PublicPhone", PublicPhoneNumber.Error);

            if (!ModelState.IsValid)
            {
                await LoadAsync(user, ct).ConfigureAwait(false);
                return Page();
            }

            // Update phone number
            var phoneNumber = await userManager.GetPhoneNumberAsync(user);
            if (Input.PhoneNumber != phoneNumber)
            {
                var setPhoneResult = await userManager.SetPhoneNumberAsync(user, Input.PhoneNumber);
                if (!setPhoneResult.Succeeded)
                {
                    StatusMessage = "Unexpected error when trying to set phone number.";
                    return RedirectToPage();
                }
            }

            // Update user profile fields
            bool updated = false;

            if (Input.FirstName != user.FirstName)
            {
                user.FirstName = Input.FirstName;
                updated = true;
            }
            if (Input.LastName != user.LastName)
            {
                user.LastName = Input.LastName;
                updated = true;
            }
            if (Input.Bio != user.Bio)
            {
                user.Bio = Input.Bio;
                updated = true;
            }
            if (Input.WebsiteUrl != user.WebsiteUrl)
            {
                user.WebsiteUrl = Input.WebsiteUrl;
                updated = true;
            }
            if (publicPhone != user.PublicPhone)
            {
                user.PublicPhone = publicPhone;
                updated = true;
            }
            var city = Input.City?.Trim();
            if (city != user.City)
            {
                user.City = city;
                updated = true;
            }
            var businessType = BusinessTypes.Clean(Input.BusinessType);
            if (businessType != user.BusinessType)
            {
                user.BusinessType = businessType;
                updated = true;
            }

            // Update SEO Fields
            if (Input.Username != user.UserName)
            {
                // Check if username is already taken
                var existingUser = await userManager.FindByNameAsync(Input.Username);
                if (existingUser != null && existingUser.Id != user.Id)
                {
                    UserNameChangeLimitMessage = "Username is already taken.";
                    return RedirectToPage();
                }

                user.Slug = Input.Username;
                user.DisplayName = Input.Username;
                user.UserName = Input.Username;
                updated = true;
            }
            if (string.IsNullOrEmpty(user.UserName))
            {
                user.UserName = user.Email;
                updated = true;
            }
            if (string.IsNullOrEmpty(user.DisplayName))
            {
                user.DisplayName = Input.Username;
                updated = true;
            }

            if (Input.MetaDescription != user.MetaDescription)
            {
                user.MetaDescription = Input.MetaDescription;
                updated = true;
            }
            if (Input.Keywords != user.Keywords)
            {
                user.Keywords = Input.Keywords;
                updated = true;
            }
            foreach (var (site, text) in SocialInputs())
            {
                if (IsChanged(user, site, text))
                {
                    userManager.SetSocialLink(user, site, SocialSites.Clean(site, text));
                    updated = true;
                }
            }

            // Handle profile picture updates
            bool profilePictureUpdated = false;
            
            switch (Input.ProfilePictureOption)
            {
                case "upload" when Input.ProfilePictureFile != null:
                    // Process and optimize the uploaded image
                    var imageResult = await profileImageService.ProcessProfileImageAsync(Input.ProfilePictureFile, user.Id);
                    if (!string.IsNullOrEmpty(imageResult.MainImageUrl))
                    {
                        user.ProfilePictureUrl = imageResult.MainImageUrl;
                        profilePictureUpdated = true;
                    }
                    break;
                    
                case "url" when !string.IsNullOrEmpty(Input.ProfilePictureUrl) && Input.ProfilePictureUrl != user.ProfilePictureUrl:
                    user.ProfilePictureUrl = Input.ProfilePictureUrl;
                    profilePictureUpdated = true;
                    break;
                    
                case "remove":
                    user.ProfilePictureUrl = null;
                    profilePictureUpdated = true;
                    break;
            }
            
            if (profilePictureUpdated)
            {
                updated = true;
            }

            if (updated)
            {
                await userManager.UpdateAsync(user);
                
                // Update profile completeness score when profile is updated
                await userProvider.UpdateProfileCompletenessScoreAsync(user.Id);
            }

            await signInManager.RefreshSignInAsync(user);
            StatusMessage = "Your profile has been updated";
            return RedirectToPage();
        }

        private (string Site, string Text)[] SocialInputs() =>
        [
            ("YouTube", Input.YouTube),
            ("LinkedIn", Input.LinkedIn),
            ("Facebook", Input.Facebook),
            ("Instagram", Input.Instagram),
        ];

        private static bool IsChanged(ShareSmallBizUser user, string site, string text) =>
            (user.SocialLinks.FirstOrDefault(s => s.Platform == site)?.Url ?? string.Empty) != (text?.Trim() ?? string.Empty);
    }
}
