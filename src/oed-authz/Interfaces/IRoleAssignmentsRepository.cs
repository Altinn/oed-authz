using oed_authz.Models;

namespace oed_authz.Interfaces;

public interface IRoleAssignmentsRepository
{
    public Task<List<RoleAssignment>> GetRoleAssignmentsForEstate(string estateSsn);
    public Task<List<RoleAssignment>> GetRoleAssignmentsForPerson(string estateSsn, string recipientSsn);
    public Task<List<RoleAssignment>> GetAllRoleAssignmentsForPerson(string ssn);
    public Task AddRoleAssignment(RoleAssignment roleAssignment);
    /// <returns>The number of role assignments removed, 0 when none matched.</returns>
    public Task<int> RemoveRoleAssignment(RoleAssignment roleAssignment);
    /// <summary>
    /// Runs <paramref name="work"/> in a database transaction and commits it when the work succeeds.
    /// Joins the caller's transaction when one is already open, and leaves committing it to the caller.
    /// </summary>
    public Task<T> InTransaction<T>(Func<Task<T>> work);
    /// <inheritdoc cref="InTransaction{T}"/>
    public Task InTransaction(Func<Task> work);
}