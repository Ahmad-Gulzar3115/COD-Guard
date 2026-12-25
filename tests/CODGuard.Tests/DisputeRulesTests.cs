using CODGuard.Core.Helpers;
using CODGuard.Core.Rules;

namespace CODGuard.Tests;

/// <summary>R7 tokens, R12 rider reliability, R6 reattempt window.</summary>
public class DisputeRulesTests
{
    [Fact]
    public void Token_is_43_url_safe_characters_and_hash_is_64_hex()
    {
        var (token, hash) = DisputeToken.Create();

        Assert.Equal(43, token.Length);
        Assert.True(DisputeToken.LooksValid(token));
        Assert.DoesNotContain('+', token);
        Assert.DoesNotContain('/', token);
        Assert.DoesNotContain('=', token);
        Assert.Matches("^[0-9a-f]{64}$", hash);
    }

    [Fact]
    public void Stored_hash_matches_the_token_and_not_another()
    {
        var (token, hash) = DisputeToken.Create();
        var (other, _) = DisputeToken.Create();

        Assert.Equal(hash, DisputeToken.Hash(token));
        Assert.NotEqual(hash, DisputeToken.Hash(other));
        Assert.NotEqual(token, hash); // the token itself is never what is stored
    }

    [Fact]
    public void Tokens_are_unique()
    {
        var tokens = Enumerable.Range(0, 1000).Select(_ => DisputeToken.Create().Token).ToHashSet();

        Assert.Equal(1000, tokens.Count);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]   // 42 characters
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa!")]  // invalid character
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa'")]  // quote (injection-looking input)
    public void Malformed_tokens_are_rejected_before_the_database(string? token)
    {
        Assert.False(DisputeToken.LooksValid(token));
    }

    [Theory]
    [InlineData(0, 0, null)]
    [InlineData(4, 0, 1.0)]
    [InlineData(4, 1, 0.75)]
    [InlineData(4, 4, 0.0)]
    [InlineData(2, 5, 0.0)]   // never below zero
    public void Rider_reliability(int refusals, int denied, double? expected)
    {
        Assert.Equal(expected, RiderReliability.Calculate(refusals, denied));
    }

    [Fact]
    public void Reattempt_time_left_and_overdue()
    {
        var refusedAt = new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc);

        Assert.Equal(TimeSpan.FromHours(24), ReattemptRules.TimeLeft(refusedAt, 24, refusedAt));
        Assert.Equal(TimeSpan.FromHours(10.5), ReattemptRules.TimeLeft(refusedAt, 24, refusedAt.AddHours(13.5)));
        Assert.False(ReattemptRules.IsOverdue(refusedAt, 24, refusedAt.AddHours(23).AddMinutes(59)));
        Assert.True(ReattemptRules.IsOverdue(refusedAt, 24, refusedAt.AddHours(24)));   // exactly 24 h = overdue
        Assert.Equal(TimeSpan.Zero, ReattemptRules.TimeLeft(refusedAt, 24, refusedAt.AddHours(30)));
    }
}
