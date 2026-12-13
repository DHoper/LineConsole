using LineConsole.Application.Common.Interfaces;
using LineConsole.Application.Common.Models;
using LineConsole.Application.LineOfficialAccounts;
using LineConsole.Domain.Entities;
using LineConsole.Infrastructure.Data;
using LineConsole.Infrastructure.Data.EfEntities;
using LineConsole.Infrastructure.Data.Repositories;
using LineConsole.Infrastructure.Media;
using LineConsole.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace LineConsole.Tests.Security;

/// <summary>
/// 越權防護：官方帳號屬於工作區，只有那個工作區的成員拿得到 Access Token；部分操作要管理員以上。
/// 用真的 EF Core 查詢（SQLite 記憶體資料庫），確認過濾條件真的落在資料庫查詢上。
/// </summary>
public sealed class OfficialAccountAccessTests : IDisposable
{
    private const string AliceId = "identity-alice";   // 工作區 A 的擁有者
    private const string CarolId = "identity-carol";   // 工作區 A 的一般成員
    private const string BobId = "identity-bob";       // 另一個工作區的擁有者

    private readonly SqliteConnection _connection;
    private readonly ApplicationDbContext _db;
    private readonly Guid _aliceAccountId;

    public OfficialAccountAccessTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        var alice = TestData.AddProfile(_db, AliceId);
        var carol = TestData.AddProfile(_db, CarolId);
        var bob = TestData.AddProfile(_db, BobId);
        var workspaceA = TestData.AddWorkspace(_db, alice, "Alice 的店");
        TestData.AddMember(_db, workspaceA, carol, WorkspaceRole.Member);
        TestData.AddWorkspace(_db, bob, "Bob 的店");

        _aliceAccountId = Guid.NewGuid();
        _db.LineOfficialAccounts.Add(new LineOfficialAccountEntity
        {
            Id = _aliceAccountId,
            WorkspaceId = workspaceA,
            UserProfileId = alice,
            ChannelId = "1234567890",
            ChannelName = "Alice 的咖啡店",
            ChannelSecret = "alice-secret",
            ChannelAccessToken = "alice-token",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        });
        _db.SaveChanges();
    }

    // 這裡直接寫入明碼 token（模擬 M0 以前的舊資料）：也順便確認舊資料解不開時會原樣使用
    private OfficialAccountAccess AccessAs(string? identityUserId) =>
        new(new FixedUser(identityUserId),
            new LineOfficialAccountRepository(_db, new CredentialProtector(new EphemeralDataProtectionProvider(), NullLogger<CredentialProtector>.Instance), new DatabaseMediaStore(_db, TimeProvider.System)));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task 擁有者拿得到自己的Token()
    {
        Assert.Equal("alice-token", await AccessAs(AliceId).GetAccessTokenAsync(_aliceAccountId, Ct));
    }

    [Fact]
    public async Task 同工作區的成員也拿得到()
    {
        Assert.Equal("alice-token", await AccessAs(CarolId).GetAccessTokenAsync(_aliceAccountId, Ct));
    }

    [Fact]
    public async Task 成員做管理員的操作_回權限不足()
    {
        await Assert.ThrowsAsync<ForbiddenException>(() => AccessAs(CarolId).RequireAsync(_aliceAccountId, WorkspaceRole.Admin, Ct));
        var owner = await AccessAs(AliceId).RequireAsync(_aliceAccountId, WorkspaceRole.Admin, Ct);
        Assert.Equal(WorkspaceRole.Owner, owner.Role);
    }

    [Fact]
    public async Task 別的工作區的人帶我的帳號ID_回找不到()
    {
        var ex = await Assert.ThrowsAsync<NotFoundException>(() => AccessAs(BobId).GetAccessTokenAsync(_aliceAccountId, Ct));
        Assert.Equal(OfficialAccountAccess.NotFoundCode, ex.Code);
        // 權限不夠的檢查不會先透露「帳號存在」
        await Assert.ThrowsAsync<NotFoundException>(() => AccessAs(BobId).RequireAsync(_aliceAccountId, WorkspaceRole.Admin, Ct));
    }

    [Fact]
    public async Task 沒登入_回找不到()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AccessAs(null).GetAccessTokenAsync(_aliceAccountId, Ct));
    }

    [Fact]
    public async Task 不存在的帳號_跟別人的帳號回一樣的錯誤()
    {
        var ex = await Assert.ThrowsAsync<NotFoundException>(() => AccessAs(AliceId).GetAccessTokenAsync(Guid.NewGuid(), Ct));
        Assert.Equal(OfficialAccountAccess.NotFoundCode, ex.Code);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private sealed class FixedUser(string? id) : ICurrentUser
    {
        public string? IdentityUserId { get; } = id;
    }
}
