global using Xunit;
global using Dapper;
global using GradeDesk.Core;
global using Microsoft.Data.Sqlite;

namespace GradeDesk.Tests;

public abstract class Fixture : IDisposable
{
    protected const string Password = "fictional phrase for tests";
    protected const string Replacement = "a different test phrase";
    protected readonly string Folder = Directory.CreateTempSubdirectory("GradeDesk-").FullName;
    protected string FileName => Path.Combine(Folder, "GradeDesk.db");
    protected readonly Database Db;
    protected readonly AccountService Account;
    protected readonly TestClock Clock = new();
    protected sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    protected Fixture()
    {
        Db = new Database(FileName);
        Db.Initialise();
        Account = new(Db, Clock);
    }

    protected void Login()
    {
        Account.Setup(" Tutor ", Password, Password);
        Account.SignIn("tutor", Password);
    }

    public void Dispose() => Directory.Delete(Folder, true);
}
