using System;
using System.Reflection;
using System.Web;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.DataTypes;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class DestinationCopyTests
    {
        [Fact]
        public void RouteDestinationKeepsQueryIdsAndCopiesAddressFields()
        {
            CheckCopy(false);
        }

        [Fact]
        public void OptimizationDestinationKeepsQueryIdAndCopiesAddressFields()
        {
            CheckCopy(true);
        }

        private static void CheckCopy(bool optimization)
        {
            var source = new Address
            {
                RouteId = "route-one", OptimizationProblemId = "optimization-one",
                RouteDestinationId = 17, Alias = "dock", AddressString = "15 Main Street"
            };
            var type = typeof(Route4MeManager).GetNestedType("UpdateRouteDestinationRequest", BindingFlags.NonPublic);
            Assert.NotNull(type);
            var target = Assert.IsAssignableFrom<Address>(Activator.CreateInstance(type, true));
            var declared = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.Instance;
            if (optimization)
                type.GetProperty(nameof(Address.OptimizationProblemId), declared).SetValue(target, source.OptimizationProblemId);
            else
            {
                type.GetProperty(nameof(Address.RouteId), declared).SetValue(target, source.RouteId);
                type.GetProperty(nameof(Address.RouteDestinationId), declared).SetValue(target, source.RouteDestinationId);
            }

            foreach (var property in typeof(Address).GetProperties())
            {
                Assert.Empty(property.GetIndexParameters());
                Assert.True(property.CanRead, property.Name);
                Assert.True(property.CanWrite, property.Name);
                property.SetValue(target, property.GetValue(source));
                Assert.Equal(property.GetValue(source), property.GetValue(target));
            }

            var query = HttpUtility.ParseQueryString(target.Serialize().TrimStart('?'));
            if (optimization)
                Assert.Equal(source.OptimizationProblemId, query["optimization_problem_id"]);
            else
            {
                Assert.Equal(source.RouteId, query["route_id"]);
                Assert.Equal("17", query["route_destination_id"]);
            }
            var body = JObject.Parse(R4MeUtils.SerializeObjectToJson(target));
            Assert.Equal(source.Alias, (string)body["alias"]);
            Assert.Equal(source.AddressString, (string)body["address"]);
        }
    }
}
