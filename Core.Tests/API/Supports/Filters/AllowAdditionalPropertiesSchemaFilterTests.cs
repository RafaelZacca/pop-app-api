using API.Supports.Filters;
using Microsoft.OpenApi.Models;
using Xunit;

namespace Core.Tests.API.Supports.Filters
{
    public class AllowAdditionalPropertiesSchemaFilterTests
    {
        private readonly AllowAdditionalPropertiesSchemaFilter _filter = new AllowAdditionalPropertiesSchemaFilter();

        [Fact]
        public void ClosedObject_IsOpened()
        {
            var schema = new OpenApiSchema { Type = "object", AdditionalPropertiesAllowed = false };

            _filter.Apply(schema, null);

            Assert.True(schema.AdditionalPropertiesAllowed);
            Assert.Null(schema.AdditionalProperties);
        }

        [Fact]
        public void Dictionary_IsLeftAlone()
        {
            var valueSchema = new OpenApiSchema { Type = "string" };
            var schema = new OpenApiSchema { Type = "object", AdditionalProperties = valueSchema, AdditionalPropertiesAllowed = false };

            _filter.Apply(schema, null);

            Assert.Same(valueSchema, schema.AdditionalProperties);
            Assert.False(schema.AdditionalPropertiesAllowed);
        }

        [Fact]
        public void NonObject_IsLeftAlone()
        {
            var schema = new OpenApiSchema { Type = "string", AdditionalPropertiesAllowed = false };

            _filter.Apply(schema, null);

            Assert.False(schema.AdditionalPropertiesAllowed);
        }
    }
}
