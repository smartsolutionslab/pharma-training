using Microsoft.EntityFrameworkCore;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// A context with no tables: a session on a module's database, as a module's context is one, for the advisory lock's
/// tests (<see cref="AdvisoryLockTests"/>).
/// </summary>
public sealed class LockContext(DbContextOptions<LockContext> options) : DbContext(options);
