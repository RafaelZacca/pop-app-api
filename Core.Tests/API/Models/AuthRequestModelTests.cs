using API.Models;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using Xunit;

namespace Core.Tests.API.Models
{
    public class AuthRequestModelTests
    {
        private static List<ValidationResult> Validate(AuthRequestModel model)
        {
            var results = new List<ValidationResult>();
            Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);
            return results;
        }

        [Fact]
        public void BothFieldsSet_IsValid()
        {
            var results = Validate(new AuthRequestModel { UserName = "user", Password = "p1" });

            Assert.Empty(results);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("  ")]
        public void MissingOrBlankUserName_NamesUserName(string userName)
        {
            var results = Validate(new AuthRequestModel { UserName = userName, Password = "p1" });

            var result = Assert.Single(results);
            Assert.Equal(new[] { nameof(AuthRequestModel.UserName) }, result.MemberNames);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("  ")]
        public void MissingOrBlankPassword_NamesPassword(string password)
        {
            var results = Validate(new AuthRequestModel { UserName = "user", Password = password });

            var result = Assert.Single(results);
            Assert.Equal(new[] { nameof(AuthRequestModel.Password) }, result.MemberNames);
        }

        [Fact]
        public void BothFieldsMissing_NamesBoth()
        {
            var results = Validate(new AuthRequestModel());

            var memberNames = results.SelectMany(result => result.MemberNames).OrderBy(name => name);
            Assert.Equal(new[] { nameof(AuthRequestModel.Password), nameof(AuthRequestModel.UserName) }, memberNames);
        }
    }
}
