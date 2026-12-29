using Microsoft.AspNetCore.Authentication.JwtBearer;
using ShareSmallBiz.Portal.Infrastructure.Services;
using System.Security.Claims;

namespace ShareSmallBiz.Portal.Controllers.api;

[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
[ApiController]
[Route("api/[controller]")]
public class UsersController(UserProvider userService, ILogger<UsersController> logger) : ControllerBase
{
    private bool IsAdmin => User.IsInRole("Admin");
    private bool IsAdminOrSelf(string userId) => IsAdmin || User.FindFirstValue(ClaimTypes.NameIdentifier) == userId;

    [HttpPost("create")]
    [Authorize(Roles = "Admin", AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
    public async Task<IActionResult> CreateUser([FromBody] UserModel model, [FromQuery] string password)
    {
        logger.LogInformation("Received request to create user {UserName}", model.UserName);
        var result = await userService.CreateUserAsync(model, password);
        return result ? Ok("User created successfully") : BadRequest("Failed to create user");
    }

    [HttpGet("{userId}")]
    public async Task<IActionResult> GetUserById(string userId)
    {
        logger.LogInformation("Received request to get user by ID {UserId}", userId);
        var user = await userService.GetUserByIdAsync(userId);
        return user != null && await userService.CanViewAsync(user, User) ? Ok(user) : NotFound($"User with ID {userId} not found");
    }

    [HttpGet("username/{username}")]
    public async Task<IActionResult> GetUserByUsername(string username)
    {
        logger.LogInformation("Received request to get user by username {Username}", username);
        var user = await userService.GetUserByUsernameAsync(username);
        return user != null && await userService.CanViewAsync(user, User) ? Ok(user) : NotFound($"User with username {username} not found");
    }

    [HttpGet("all")]
    public async Task<IActionResult> GetAllUsers()
    {
        logger.LogInformation("Received request to get all users");
        var users = await userService.GetAllPublicUsersAsync();
        return Ok(await userService.FilterVisibleAsync(users, User));
    }

    [HttpPut("{userId}")]
    public async Task<IActionResult> UpdateUser(string userId, [FromBody] UserModel model)
    {
        logger.LogInformation("Received request to update user {UserId}", userId);
        if (!IsAdminOrSelf(userId)) return StatusCode(StatusCodes.Status403Forbidden);
        var result = await userService.UpdateUserAsync(userId, model);
        return result ? Ok("User updated successfully") : NotFound($"User with ID {userId} not found");
    }

    [HttpDelete("{userId}")]
    public async Task<IActionResult> DeleteUser(string userId)
    {
        logger.LogInformation("Received request to delete user {UserId}", userId);
        if (!IsAdminOrSelf(userId)) return StatusCode(StatusCodes.Status403Forbidden);
        var result = await userService.DeleteUserAsync(userId);
        return result ? Ok("User deleted successfully") : NotFound($"User with ID {userId} not found");
    }

    [HttpPost("{followerId}/follow/{followingId}")]
    public async Task<IActionResult> FollowUser(string followerId, string followingId)
    {
        logger.LogInformation("Received request for user {FollowerId} to follow {FollowingId}", followerId, followingId);
        if (!IsAdminOrSelf(followerId)) return StatusCode(StatusCodes.Status403Forbidden);
        // Following can open a "Connections" profile, so only someone who can already see it may follow.
        var target = await userService.GetUserByIdAsync(followingId);
        if (target == null || !await userService.CanViewAsync(target, User)) return NotFound();
        var result = await userService.FollowUserAsync(followerId, followingId);
        return result ? Ok("User followed successfully") : BadRequest("Follow request failed");
    }

    [HttpPost("{followerId}/unfollow/{followingId}")]
    public async Task<IActionResult> UnfollowUser(string followerId, string followingId)
    {
        logger.LogInformation("Received request for user {FollowerId} to unfollow {FollowingId}", followerId, followingId);
        if (!IsAdminOrSelf(followerId)) return StatusCode(StatusCodes.Status403Forbidden);
        var result = await userService.UnfollowUserAsync(followerId, followingId);
        return result ? Ok("User unfollowed successfully") : BadRequest("Unfollow request failed");
    }

    [HttpGet("{userId}/followers")]
    public async Task<IActionResult> GetFollowers(string userId)
    {
        logger.LogInformation("Received request to get followers of user {UserId}", userId);
        var user = await userService.GetUserByIdAsync(userId);
        if (user == null || !await userService.CanViewAsync(user, User)) return NotFound();
        return Ok(await userService.FilterVisibleAsync(await userService.GetFollowersAsync(userId), User));
    }

    [HttpGet("{userId}/following")]
    public async Task<IActionResult> GetFollowing(string userId)
    {
        logger.LogInformation("Received request to get following users of {UserId}", userId);
        var user = await userService.GetUserByIdAsync(userId);
        if (user == null || !await userService.CanViewAsync(user, User)) return NotFound();
        return Ok(await userService.FilterVisibleAsync(await userService.GetFollowingAsync(userId), User));
    }
}
