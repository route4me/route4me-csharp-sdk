using System;
using Route4MeSDK;
using Route4MeSDK.DataTypes.V5;
using Route4MeSDK.QueryTypes.V5;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class MemberValidationTests
    {
        [Theory]
        [InlineData(null)]
        [InlineData("unsupported")]
        public void TypeErrorsPreserveEarlierAndLaterValidationFailures(string memberType)
        {
            var request = new TeamRequest { MemberType = memberType };
            Assert.False(request.ValidateMemberCreateRequest(out var error));
            Assert.Equal(AllErrors(memberType), error.Split(new[] { Environment.NewLine }, StringSplitOptions.None));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("unsupported")]
        public void TypeOnlyErrorsKeepTheirExistingMessageFormat(string memberType)
        {
            var request = ValidRequest(memberType);
            Assert.False(request.ValidateMemberCreateRequest(out var error));
            Assert.Equal(Environment.NewLine + TypeError(memberType), error);
        }

        [Theory]
        [InlineData("PRIMARY_ACCOUNT")]
        [InlineData("SUB_ACCOUNT_ADMIN")]
        [InlineData("SUB_ACCOUNT_REGIONAL_MANAGER")]
        [InlineData("SUB_ACCOUNT_DISPATCHER")]
        [InlineData("SUB_ACCOUNT_PLANNER")]
        [InlineData("SUB_ACCOUNT_DRIVER")]
        [InlineData("SUB_ACCOUNT_ANALYST")]
        [InlineData("SUB_ACCOUNT_VENDOR")]
        public void RecognizedTypesRemainValid(string memberType)
        {
            var request = ValidRequest(memberType);
            Assert.True(request.ValidateMemberCreateRequest(out var error));
            Assert.Equal(string.Empty, error);
        }

        [Fact]
        public void ExistingNullOnlyFieldRulesRemainUnchanged()
        {
            var request = new TeamRequest
            {
                MemberFirstName = "", MemberLastName = "", MemberEmail = "", NewPassword = "",
                OwnerMemberId = 0, MemberType = "SUB_ACCOUNT_DRIVER"
            };
            Assert.True(request.ValidateMemberCreateRequest(out var error));
            Assert.Equal(string.Empty, error);
        }

        [Theory]
        [InlineData(false, null)]
        [InlineData(false, "unsupported")]
        [InlineData(true, null)]
        [InlineData(true, "unsupported")]
        public void CreationMethodsReturnEveryValidationFailureWithoutTransport(bool bulk, string memberType)
        {
            var acquireCount = 0;
            var manager = new Route4MeManagerV5("fixture", _ =>
            {
                acquireCount++;
                throw new InvalidOperationException("Validation must finish before acquiring a client.");
            });
            var request = new TeamRequest { MemberType = memberType };
            ResultResponse response;
            object result;
            if (bulk)
                result = manager.BulkCreateTeamMembers(new[] { request }, out response);
            else
                result = manager.CreateTeamMember(request, out response);

            Assert.Null(result);
            Assert.False(response.Status);
            Assert.Single(response.Messages);
            Assert.Equal(new[] { string.Join(Environment.NewLine, AllErrors(memberType)) }, response.Messages["Error"]);
            Assert.Equal(0, acquireCount);
        }

        private static TeamRequest ValidRequest(string memberType)
        {
            return new TeamRequest
            {
                MemberFirstName = "Fixture", MemberLastName = "Member", MemberEmail = "fixture@example.invalid",
                NewPassword = "fixture-password", OwnerMemberId = 42, MemberType = memberType
            };
        }

        private static string[] AllErrors(string memberType)
        {
            return new[]
            {
                "Member first name is empty", "Member last name is empty", TypeError(memberType),
                "Member email is empty", "Member password is empty", "Member owner ID is empty"
            };
        }

        private static string TypeError(string memberType)
        {
            return memberType == null ? "Member type is empty" : "Member type unsupportedis not valid";
        }
    }
}
