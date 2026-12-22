using Core.BizLogics;
using Xunit;

namespace Core.Tests.BizLogics
{
    public class RecognitionsBizLogicTests
    {
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("%%%not-base64")]
        [InlineData("abc")]
        public void IsValidRecording_InvalidInput_ReturnsFalse(string base64)
        {
            Assert.False(RecognitionsBizLogic.IsValidRecording(base64));
        }

        [Fact]
        public void IsValidRecording_Base64Audio_ReturnsTrue()
        {
            Assert.True(RecognitionsBizLogic.IsValidRecording("SUQzAwAAAAAAAHFhLXNhbXBsZQ=="));
        }

        [Theory]
        [InlineData("http://localhost:5080/")]
        [InlineData("http://localhost:5080")]
        [InlineData("http://localhost:5080//")]
        public void BuildAudioUrl_WithOrWithoutTrailingSlash_HasNoDoubleSlash(string apiUrl)
        {
            Assert.Equal("http://localhost:5080/recognitions/7/mp3", RecognitionsBizLogic.BuildAudioUrl(apiUrl, 7));
        }
    }
}
