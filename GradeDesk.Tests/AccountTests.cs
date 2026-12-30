namespace GradeDesk.Tests;

public class AccountTests : Fixture
{
    [Fact]
    public void StartupChecksSchemaAndEveryConnection()
    {
        Assert.Throws<ArgumentException>(() => new Database("relative.db"));
        Assert.Throws<DeskException>(() => new AccountService(new Database(FileName), Clock).HasTeacher());
        for (var i = 0; i < 2; i++)
        {
            using var db = Db.Open();
            Assert.Equal(1, db.ExecuteScalar<int>("PRAGMA user_version"));
            Assert.Equal(1, db.ExecuteScalar<int>("PRAGMA foreign_keys"));
            Assert.Equal(4, db.ExecuteScalar<int>("SELECT count(*) FROM sqlite_schema WHERE type='table'"));
            Assert.Throws<SqliteException>(() => db.Execute("INSERT INTO Assessment VALUES(1,99,'Quiz',1,500)"));
        }
        Login();
        Assert.Equal(FileName, Account.DatabasePath(), ignoreCase: true);
        var restart = new Database(FileName);
        restart.Initialise();
        new AccountService(restart, Clock).SignIn("Tutor", Password);
    }

    [Theory]
    [InlineData("PRAGMA user_version=2")]
    [InlineData("DROP TABLE Assessment")]
    [InlineData("PRAGMA user_version=0")]
    public void RejectsUnknownSchemaWithoutReplacingRecords(string change)
    {
        Login();
        using var check = Db.Open();
        check.Execute(change);
        Assert.Throws<DeskException>(Db.Initialise);
        Assert.Equal("Tutor", check.ExecuteScalar<string>("SELECT Username FROM Teacher"));
    }

    [Fact]
    public void SetupRequiresConfirmationAndAllowsOnlyOneAccount()
    {
        Assert.False(Account.HasTeacher());
        Assert.Throws<DeskException>(() => Account.Setup("Tutor","short","short"));
        Assert.Throws<DeskException>(() => Account.Setup("Tutor",Password,"oops"));
        var code = Account.Setup("Tutor",Password,Password);
        Assert.True(Account.HasTeacher());
        Assert.Throws<DeskException>(() => Account.Setup("Second",Password,Password));
        using var db = Db.Open();
        Assert.Throws<SqliteException>(() => db.Execute("INSERT INTO Teacher VALUES(2,'Other','x','y')"));
        Assert.NotEqual(Password, db.ExecuteScalar<string>("SELECT PasswordHash FROM Teacher"));
        Assert.NotEqual(code, db.ExecuteScalar<string>("SELECT RecoveryHash FROM Teacher"));
    }

    [Fact]
    public void LockedAndSignedOutSessionsCannotReadOrChangeCredentials()
    {
        Login();
        Account.Lock();
        Assert.Throws<DeskException>(() => Account.DatabasePath());
        Assert.Throws<DeskException>(() => Account.ChangePassword(Password,Replacement,Replacement));
        Assert.Throws<DeskException>(() => Account.SignIn("Tutor", Password));
        Assert.Throws<DeskException>(() => Account.Unlock("wrong"));
        Assert.Equal(Access.Locked, Account.State);
        Account.Unlock(Password);
        Assert.Throws<DeskException>(() => Account.ChangePassword("wrong",Replacement,Replacement));
        Account.ChangePassword(Password,Replacement,Replacement);
        Account.Logout();
        Assert.Throws<DeskException>(() => Account.DatabasePath());
        Assert.Throws<DeskException>(() => Account.SignIn("Tutor", Password));
        Account.SignIn("Tutor", Replacement);
    }

    [Fact]
    public void RecoveryRotatesBothCredentialsAndRequiresNewLogin()
    {
        var first = Account.Setup("Tutor",Password,Password);
        Assert.Throws<DeskException>(() => Account.Reset("Other",first,Replacement,Replacement));
        var second = Account.Reset("Tutor",first,Replacement,Replacement);
        Assert.NotEqual(first,second);
        Assert.Equal(Access.SignedOut, Account.State);
        Assert.Throws<DeskException>(() => Account.Reset("Tutor",first,Password,Password));
        Assert.Throws<DeskException>(() => Account.SignIn("Tutor", Password));
        Account.SignIn("Tutor", Replacement);
        Account.Logout();
        Account.Reset("Tutor",second,Password,Password);
    }

    [Fact]
    public void DelayAppliesAcrossLoginAndRecovery()
    {
        var code = Account.Setup("Tutor",Password,Password);
        for (var i = 0; i < 5; i++)
            Assert.Throws<DeskException>(() => Account.SignIn("Tutor","wrong"));
        Assert.Throws<DeskException>(() => Account.SignIn("Tutor",Password));
        Assert.Throws<DeskException>(() => Account.Reset("Tutor",code,Replacement,Replacement));
        Clock.Now = Clock.Now.AddSeconds(31);
        Account.SignIn("Tutor",Password);
    }
}
