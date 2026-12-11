using FakeItEasy;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using oed_authz.Interfaces;
using oed_authz.Models;
using oed_authz.Services;
using oed_authz.Settings;

namespace oed_authz.UnitTests.Services.ProxyManagementServiceTests;

public class RemoveTests
{
    private const string EstateSsn = "11111111111";
    private const string HeirSsn = "12345678901";
    private const string RecipientSsn = "99999999999";

    private readonly IRoleAssignmentsRepository _fakeRepository = A.Fake<IRoleAssignmentsRepository>();
    private readonly ILogger<ProxyManagementService> _fakeLogger = A.Fake<ILogger<ProxyManagementService>>();

    public RemoveTests()
    {
        A.CallTo(() => _fakeRepository.GetRoleAssignmentsForPerson(EstateSsn, HeirSsn))
            .Returns([new RoleAssignment { EstateSsn = EstateSsn, RecipientSsn = HeirSsn, RoleCode = Constants.ProbateRoleCode }]);
    }

    // The delete is committed, so a 500 would make the caller's retry get a 404, and oed would not notify.
    [Fact]
    public async Task Remove_ReturnsTrueAndLogsError_WhenTheProxyWasDeletedButTheCollectiveProxyUpdateFails()
    {
        // Arrange
        A.CallTo(() => _fakeRepository.RemoveRoleAssignment(A<RoleAssignment>._)).Returns(1);
        CollectiveProxyUpdateFails();
        var sut = new ProxyManagementService(_fakeRepository, _fakeLogger);

        // Act
        var removed = await sut.Remove(CreateRequest());

        // Assert
        removed.Should().BeTrue();
        A.CallTo(_fakeLogger).Where(call => call.Method.Name == nameof(ILogger.Log)
                                            && call.GetArgument<LogLevel>(0) == LogLevel.Error)
            .MustHaveHappenedOnceExactly();
    }

    // Nothing was deleted, so nothing has changed: the failure is the request's real outcome.
    [Fact]
    public async Task Remove_Throws_WhenNothingWasDeletedAndTheCollectiveProxyUpdateFails()
    {
        // Arrange
        A.CallTo(() => _fakeRepository.RemoveRoleAssignment(A<RoleAssignment>._)).Returns(0);
        CollectiveProxyUpdateFails();
        var sut = new ProxyManagementService(_fakeRepository, _fakeLogger);

        // Act
        var act = () => sut.Remove(CreateRequest());

        // Assert
        await act.Should().ThrowAsync<TimeoutException>();
    }

    private void CollectiveProxyUpdateFails() =>
        A.CallTo(() => _fakeRepository.GetRoleAssignmentsForEstate(EstateSsn))
            .ThrowsAsync(new TimeoutException("Simulated failure in the collective proxy update"));

    private static ProxyManagementRequest CreateRequest() => new()
    {
        EstateSsn = EstateSsn,
        ProxyRoleAssignment = new ProxyRoleAssignment
        {
            HeirSsn = HeirSsn,
            RecipientSsn = RecipientSsn,
            RoleCode = Constants.IndividualProxyRoleCode
        }
    };
}
