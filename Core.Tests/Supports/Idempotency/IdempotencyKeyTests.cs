using Core.Supports.Idempotency;
using Xunit;

namespace Core.Tests.Supports.Idempotency
{
    public class IdempotencyKeyTests
    {
        [Theory]
        [InlineData("a")]
        [InlineData("3f2b8c1e-9d4a-4e7b-8a6f-0c5d2e1b7a90")]
        [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
        [InlineData("A.b_c-9")]
        public void IsValid_AcceptsTheAllowedFormat(string key)
        {
            Assert.True(IdempotencyKey.IsValid(key));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        [InlineData(" abc")]
        [InlineData("abc\n")]
        [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
        [InlineData("a b")]
        [InlineData("a,b")]
        [InlineData("ä")]
        [InlineData("a/b")]
        public void IsValid_RejectsAnythingElse(string key)
        {
            Assert.False(IdempotencyKey.IsValid(key));
        }

        [Fact]
        public void Pattern_MatchesTheMaximumLength()
        {
            Assert.Equal(64, IdempotencyKey.MaxLength);
            Assert.Equal("^[A-Za-z0-9._-]{1,64}$", IdempotencyKey.Pattern);
        }
    }
}
