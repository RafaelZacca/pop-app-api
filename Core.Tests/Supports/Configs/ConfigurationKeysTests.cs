using Core.Supports.Configs;
using Xunit;

namespace Core.Tests.Supports.Configs
{
    public class ConfigurationKeysTests
    {
        [Theory]
        [InlineData("Api:AudDUrl", "Api__AudDUrl")]
        [InlineData("Security:JwtKey", "Security__JwtKey")]
        [InlineData("ConnectionStrings:DefaultConnection", "ConnectionStrings__DefaultConnection")]
        [InlineData("A:B:C", "A__B__C")]
        public void ToEnvironmentVariableName_SectionKey_UsesDoubleUnderscore(string key, string expected)
        {
            Assert.Equal(expected, ConfigurationKeys.ToEnvironmentVariableName(key));
        }
    }
}
