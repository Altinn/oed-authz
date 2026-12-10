using oed_authz.Interfaces;
using oed_authz.Models;

namespace oed_authz.IntegrationTests.Services;

/// <summary>
/// Fails the read that starts UpdateProxyRoleAssigments, which comes after Add's insert and Remove's delete.
/// Everything else goes to the real repository.
/// </summary>
internal sealed class FailingEstateReadRepository(IRoleAssignmentsRepository inner) : IRoleAssignmentsRepository
{
    public Task<List<RoleAssignment>> GetRoleAssignmentsForEstate(string estateSsn) =>
        throw new InvalidOperationException("Simulated failure in the collective proxy update");

    public Task<List<RoleAssignment>> GetRoleAssignmentsForPerson(string estateSsn, string recipientSsn) =>
        inner.GetRoleAssignmentsForPerson(estateSsn, recipientSsn);

    public Task<List<RoleAssignment>> GetAllRoleAssignmentsForPerson(string ssn) => inner.GetAllRoleAssignmentsForPerson(ssn);

    public Task AddRoleAssignment(RoleAssignment roleAssignment) => inner.AddRoleAssignment(roleAssignment);

    public Task<int> RemoveRoleAssignment(RoleAssignment roleAssignment) => inner.RemoveRoleAssignment(roleAssignment);

    public Task<T> InTransaction<T>(Func<Task<T>> work) => inner.InTransaction(work);

    public Task InTransaction(Func<Task> work) => inner.InTransaction(work);
}
