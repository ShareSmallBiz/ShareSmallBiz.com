using System.Text.Json;

namespace ShareSmallBiz.Portal.Infrastructure.Services;

/// <summary>
/// Checks with Cloudflare Turnstile that a sign-up came from a person. Off until both <c>Turnstile:SiteKey</c> and
/// <c>Turnstile:SecretKey</c> are set (on the server: <c>Turnstile__SiteKey</c> and <c>Turnstile__SecretKey</c>).
/// </summary>
public class TurnstileService(
    HttpClient httpClient,
    IConfiguration configuration,
    IWebHostEnvironment environment,
    ILogger<TurnstileService> logger)
{
    public const string FieldName = "cf-turnstile-response";
    public const string SignUpAction = "signup";
    private const string VerifyUrl = "https://challenges.cloudflare.com/turnstile/v0/siteverify";

    public string? SiteKey => configuration["Turnstile:SiteKey"];

    public bool IsEnabled =>
        !string.IsNullOrWhiteSpace(SiteKey) && !string.IsNullOrWhiteSpace(configuration["Turnstile:SecretKey"]);

    /// <summary>Returns true only when Cloudflare accepts the token for this action on this site.</summary>
    public async Task<bool> VerifyAsync(string? token, string action, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 2048)
            return false;

        try
        {
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["secret"] = configuration["Turnstile:SecretKey"]!,
                ["response"] = token
            });
            using var response = await httpClient.PostAsync(VerifyUrl, form, ct);
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<Result>(ct);

            // Cloudflare's public test keys return no action, so a missing one is accepted on a developer's machine only.
            var actionMatches = result?.Action == action || (environment.IsDevelopment() && string.IsNullOrEmpty(result?.Action));
            if (result?.Success == true && actionMatches && IsExpectedHost(result.Hostname))
                return true;

            logger.LogWarning("Turnstile refused a sign-up. Success: {Success}, action: {Action}, host: {Host}, errors: {Errors}",
                result?.Success, result?.Action, result?.Hostname, string.Join(", ", result?.ErrorCodes ?? []));
            return false;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException)
        {
            logger.LogError(ex, "Turnstile could not be reached, so the sign-up was refused.");
            return false;
        }
    }

    private bool IsExpectedHost(string? host) =>
        (configuration["Turnstile:Hostnames"] ?? string.Empty)
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Contains(host, StringComparer.OrdinalIgnoreCase);

    private sealed record Result(
        [property: JsonPropertyName("success")] bool Success,
        [property: JsonPropertyName("action")] string? Action,
        [property: JsonPropertyName("hostname")] string? Hostname,
        [property: JsonPropertyName("error-codes")] string[]? ErrorCodes);
}
