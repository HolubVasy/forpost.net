using System.Text.Json;
using ForPost.Configuration;
using ForPost.Logging;
using ForPost.Security;

namespace ForPost.Tests;

public sealed class SecurityTests
{
    [Fact]
    public void Api_key_must_match_exactly_and_an_empty_key_accepts_nothing()
    {
        var keys = new ApiKeyValidator(new ForPostSettings { ApiKey = "k1" });
        Assert.True(keys.IsValid("k1"));
        Assert.False(keys.IsValid("k2"));
        Assert.False(keys.IsValid(null));
        Assert.False(new ApiKeyValidator(new ForPostSettings()).IsValid(""));
    }

    [Fact]
    public void Rate_limiter_uses_a_sliding_minute()
    {
        var clock = new ManualClock(DateTimeOffset.UnixEpoch);
        var limiter = new RateLimiter(new ForPostSettings { RateLimitPerMinute = 2 }, clock);
        Assert.True(limiter.TryAcquire());
        Assert.True(limiter.TryAcquire());
        Assert.False(limiter.TryAcquire());
        clock.Advance(TimeSpan.FromSeconds(61));
        Assert.True(limiter.TryAcquire());
    }

    [Theory]
    [InlineData("token sk-or-v1-abcdefghijklmnopqrstu", "token ***REDACTED***")]
    [InlineData("ghp_abcdefghijklmnopqrstu", "***REDACTED***")]
    [InlineData("Authorization: Bearer abc.def", "Authorization: Bearer ***REDACTED***")]
    [InlineData("x-api-key: secret123", "x-api-key: ***REDACTED***")]
    [InlineData("nothing to hide", "nothing to hide")]
    public void Redactor_masks_known_secret_shapes(string input, string expected) =>
        Assert.Equal(expected, Redactor.Redact(input));

    private static GoogleTokenVerifier Google(params string[] allowed) => new(
        new ForPostSettings { OAuthEnabled = true, OAuthClientId = "client", OAuthAllowedEmails = allowed },
        new HttpClient(), TimeProvider.System);

    [Fact]
    public void Google_token_needs_our_audience_a_verified_email_and_the_allow_list()
    {
        var google = Google("me@x.com", "@team.org");
        JsonElement Info(string aud, string verified, string email) =>
            JsonDocument.Parse($$"""{"aud":"{{aud}}","email_verified":"{{verified}}","email":"{{email}}"}""").RootElement;

        Assert.Equal("me@x.com", google.Accept(Info("client", "true", "me@x.com")));
        Assert.Equal("a@team.org", google.Accept(Info("client", "true", "a@team.org")));
        Assert.Null(google.Accept(Info("other-app", "true", "me@x.com")));
        Assert.Null(google.Accept(Info("client", "false", "me@x.com")));
        Assert.Null(google.Accept(Info("client", "true", "stranger@x.com")));
    }

    [Fact]
    public async Task Google_verification_is_off_unless_enabled()
    {
        var disabled = new GoogleTokenVerifier(new ForPostSettings(), new HttpClient(), TimeProvider.System);
        Assert.Null(await disabled.VerifyAsync("any-token"));
    }
}
