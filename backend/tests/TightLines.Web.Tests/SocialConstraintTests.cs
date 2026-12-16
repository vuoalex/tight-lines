using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TightLines.Web.Data;
using TightLines.Web.Data.Entities;

namespace TightLines.Web.Tests;

[Collection(WebCollection.Name)]
public class SocialConstraintTests(TightLinesWebFactory factory)
{
    [Fact]
    public async Task Database_RejectsSelfRelationshipsAndDuplicates_IncludingReversedFriendships()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var alice = new AppUser { DisplayName = "Alice" };
        var bob = new AppUser { DisplayName = "Bob" };
        db.Users.AddRange(alice, bob);
        await db.SaveChangesAsync();

        // Each SaveChanges has its own savepoint. Clear tracking so PostgreSQL checks duplicate keys.
        async Task Reject(object row, string expectedCode)
        {
            db.ChangeTracker.Clear();
            db.Add(row);
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Equal(expectedCode, Assert.IsType<PostgresException>(error.InnerException).SqlState);
        }

        await Reject(new Follow { FollowerId = alice.Id, FolloweeId = alice.Id }, PostgresErrorCodes.CheckViolation);
        await Reject(new Block { BlockerId = alice.Id, BlockedId = alice.Id }, PostgresErrorCodes.CheckViolation);
        await Reject(new Friendship { RequesterId = alice.Id, AddresseeId = alice.Id }, PostgresErrorCodes.CheckViolation);

        db.ChangeTracker.Clear();
        db.AddRange(
            new Follow { FollowerId = alice.Id, FolloweeId = bob.Id },
            new Follow { FollowerId = bob.Id, FolloweeId = alice.Id },
            new Block { BlockerId = alice.Id, BlockedId = bob.Id },
            new Block { BlockerId = bob.Id, BlockedId = alice.Id },
            new Friendship { RequesterId = alice.Id, AddresseeId = bob.Id });
        await db.SaveChangesAsync();

        await Reject(new Follow { FollowerId = alice.Id, FolloweeId = bob.Id }, PostgresErrorCodes.UniqueViolation);
        await Reject(new Block { BlockerId = alice.Id, BlockedId = bob.Id }, PostgresErrorCodes.UniqueViolation);
        await Reject(new Friendship { RequesterId = alice.Id, AddresseeId = bob.Id }, PostgresErrorCodes.UniqueViolation);
        await Reject(new Friendship { RequesterId = bob.Id, AddresseeId = alice.Id }, PostgresErrorCodes.UniqueViolation);
    }
}
