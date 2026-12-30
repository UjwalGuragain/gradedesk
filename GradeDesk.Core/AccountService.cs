using Dapper;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using System.Security.Cryptography;

namespace GradeDesk.Core;

public enum Access { SignedOut, SignedIn, Locked }

public sealed class AccountService(Database database, TimeProvider clock)
{
    private sealed class Teacher
    {
        public string Username { get; set; } = "";
        public string PasswordHash { get; set; } = "";
        public string RecoveryHash { get; set; } = "";
    }

    public const string Policy = "Use 15–128 characters. Spaces count, including at the ends. Choose a unique passphrase.";
    private readonly PasswordHasher<Teacher> hasher = new();
    private int failures;
    private DateTimeOffset retryAt;
    public Access State { get; private set; }
    public string? Username { get; private set; }
    public event Action? Changed;

    public bool HasTeacher()
    {
        using var db = database.Open();
        return db.ExecuteScalar<bool>("SELECT EXISTS(SELECT 1 FROM Teacher)");
    }

    public string Setup(string username, string password, string confirm)
    {
        RequireSignedOut();
        var teacher = new Teacher { Username = Database.Required(username, "Username") };
        CheckPassword(password, confirm);
        return database.Write((db, tx) =>
        {
            if (Read(db, tx) != null) throw new DeskException("An account already exists. Sign in instead.");
            string code = SetHashes(teacher, password);
            db.Execute("INSERT INTO Teacher VALUES(1,@Username,@PasswordHash,@RecoveryHash)", teacher, tx);
            return code;
        });
    }

    public void SignIn(string username, string password)
    {
        RequireSignedOut();
        Authenticate(username, password);
    }

    public void Unlock(string password)
    {
        if (State != Access.Locked) throw new DeskException("The session is not locked.");
        Authenticate(Username!, password);
    }

    private void Authenticate(string username, string password)
    {
        CheckDelay();
        using var db = database.Open();
        var teacher = Verify(Read(db), username, password);
        Username = teacher.Username;
        State = Access.SignedIn;
        Changed?.Invoke();
    }

    public void Lock()
    {
        RequireAccess();
        State = Access.Locked;
        Changed?.Invoke();
    }

    public void Logout()
    {
        Username = null;
        State = Access.SignedOut;
        Changed?.Invoke();
    }

    public void ChangePassword(string current, string password, string confirm)
    {
        RequireAccess();
        CheckDelay();
        CheckPassword(password, confirm);
        database.Write((db, tx) =>
        {
            var teacher = Verify(Read(db, tx), Username!, current);
            if (current == password) throw new DeskException("Choose a different password.");
            var hash = hasher.HashPassword(teacher, password);
            return db.Execute("UPDATE Teacher SET PasswordHash=@hash WHERE TeacherId=1", new { hash }, tx);
        });
    }

    public string Reset(string username, string recovery, string password, string confirm)
    {
        RequireSignedOut();
        CheckDelay();
        CheckPassword(password, confirm);
        return database.Write((db, tx) =>
        {
            var teacher = Verify(Read(db, tx), username, recovery.Trim(), true);
            string code = SetHashes(teacher, password);
            db.Execute("UPDATE Teacher SET PasswordHash=@PasswordHash, RecoveryHash=@RecoveryHash WHERE TeacherId=1", teacher, tx);
            return code;
        });
    }

    public string DatabasePath()
    {
        RequireAccess();
        using var db = database.Open();
        return (string)db.Query("PRAGMA database_list").Single(row => row.name == "main").file;
    }

    internal void RequireAccess()
    {
        if (State != Access.SignedIn) throw new DeskException("Sign in or unlock GradeDesk first.");
    }

    private void RequireSignedOut()
    {
        if (State != Access.SignedOut) throw new DeskException("Sign out first.");
    }

    private static Teacher? Read(SqliteConnection db, SqliteTransaction? tx = null) =>
        db.QuerySingleOrDefault<Teacher>("SELECT Username, PasswordHash, RecoveryHash FROM Teacher WHERE TeacherId=1", transaction: tx);

    private static void CheckPassword(string password, string confirm)
    {
        if (password.Length is < 15 or > 128 || string.IsNullOrWhiteSpace(password))
            throw new DeskException(Policy);
        if (password != confirm) throw new DeskException("Passwords do not match.");
    }

    private string SetHashes(Teacher teacher, string password)
    {
        string code = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        teacher.PasswordHash = hasher.HashPassword(teacher, password);
        teacher.RecoveryHash = hasher.HashPassword(teacher, code);
        return code;
    }

    private void CheckDelay()
    {
        var seconds = (retryAt - clock.GetUtcNow()).TotalSeconds;
        if (seconds > 0) throw new DeskException($"Too many attempts. Try again in {Math.Ceiling(seconds)} seconds.");
    }

    private Teacher Verify(Teacher? teacher, string username, string secret, bool recovery = false)
    {
        if (teacher == null || hasher.VerifyHashedPassword(teacher,
                recovery ? teacher.RecoveryHash : teacher.PasswordHash, secret) == PasswordVerificationResult.Failed ||
            !string.Equals(teacher.Username, username.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            if (++failures >= 5)
            {
                retryAt = clock.GetUtcNow().AddSeconds(30);
                failures = 0;
                CheckDelay();
            }
            throw new DeskException("Username or credential is incorrect.");
        }
        failures = 0;
        return teacher;
    }
}
