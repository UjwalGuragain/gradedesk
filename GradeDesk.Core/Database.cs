using Dapper;
using Microsoft.Data.Sqlite;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("GradeDesk.Tests")]
namespace GradeDesk.Core;

public sealed class DeskException(string message) : Exception(message);

public sealed class Database
{
    private readonly string connectionString;
    private bool ready;

    public Database(string path)
    {
        if (!Path.IsPathFullyQualified(path))
            throw new ArgumentException("Use an absolute path for GradeDesk.db.");
        connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path, ForeignKeys = true, Pooling = false, DefaultTimeout = 5
        }.ToString();
    }

    private static readonly string[] Schema =
    [
        """
        CREATE TABLE Teacher (
            TeacherId INTEGER PRIMARY KEY CHECK(TeacherId=1),
            Username TEXT NOT NULL COLLATE NOCASE UNIQUE CHECK(length(trim(Username))>0 AND Username=trim(Username)),
            PasswordHash TEXT NOT NULL CHECK(length(PasswordHash)>0),
            RecoveryHash TEXT NOT NULL CHECK(length(RecoveryHash)>0)
        ) STRICT
        """,
        """
        CREATE TABLE Student (
            StudentId INTEGER PRIMARY KEY,
            StudentNumber TEXT NOT NULL COLLATE NOCASE UNIQUE CHECK(length(StudentNumber)>0 AND StudentNumber=upper(trim(StudentNumber)) COLLATE BINARY),
            FullName TEXT NOT NULL CHECK(length(trim(FullName))>0),
            Programme TEXT NOT NULL CHECK(length(trim(Programme))>0),
            Semester INTEGER NOT NULL CHECK(Semester>0),
            ClassName TEXT NOT NULL CHECK(length(trim(ClassName))>0),
            Email TEXT,
            Photo BLOB CHECK(Photo IS NULL OR length(Photo) BETWEEN 1 AND 2097152),
            IsActive INTEGER NOT NULL CHECK(IsActive IN (0,1))
        ) STRICT
        """,
        """
        CREATE TABLE Subject (
            SubjectId INTEGER PRIMARY KEY,
            Code TEXT NOT NULL COLLATE NOCASE UNIQUE CHECK(length(Code)>0 AND Code=upper(trim(Code)) COLLATE BINARY),
            Name TEXT NOT NULL CHECK(length(trim(Name))>0),
            IsFinalised INTEGER NOT NULL CHECK(IsFinalised IN (0,1))
        ) STRICT
        """,
        """
        CREATE TABLE Assessment (
            AssessmentId INTEGER PRIMARY KEY,
            SubjectId INTEGER NOT NULL REFERENCES Subject(SubjectId) ON DELETE CASCADE,
            Name TEXT NOT NULL COLLATE NOCASE CHECK(length(trim(Name))>0 AND Name=trim(Name)),
            MaxMark INTEGER NOT NULL CHECK(MaxMark>0),
            WeightBp INTEGER NOT NULL CHECK(WeightBp BETWEEN 1 AND 10000),
            UNIQUE(SubjectId,Name)
        ) STRICT
        """,
        """
        CREATE TRIGGER NewDraft BEFORE INSERT ON Subject WHEN NEW.IsFinalised=1
        BEGIN
            SELECT RAISE(ABORT,'New subjects must be drafts');
        END
        """,
        """
        CREATE TRIGGER ExactTotal BEFORE UPDATE OF IsFinalised ON Subject
        WHEN NEW.IsFinalised=1 AND (SELECT total(WeightBp) FROM Assessment WHERE SubjectId=NEW.SubjectId)<>10000
        BEGIN
            SELECT RAISE(ABORT,'Final subjects require exactly 100%');
        END
        """,
        """
        CREATE TRIGGER CheckAllocation AFTER INSERT ON Assessment
        WHEN (SELECT sum(WeightBp) FROM Assessment WHERE SubjectId=NEW.SubjectId)>10000
        BEGIN
            SELECT RAISE(ABORT,'Allocation exceeds 100%');
        END
        """,
        """
        CREATE TRIGGER CheckReallocation AFTER UPDATE ON Assessment
        WHEN (SELECT sum(WeightBp) FROM Assessment WHERE SubjectId=NEW.SubjectId)>10000
        BEGIN
            SELECT RAISE(ABORT,'Allocation exceeds 100%');
        END
        """
    ];

    public void Initialise()
    {
        ready = false;
        using var db = Connect();
        using var tx = db.BeginTransaction(deferred: false);
        int version = db.ExecuteScalar<int>("PRAGMA user_version", transaction: tx);
        const string objects = "SELECT sql FROM sqlite_schema WHERE name NOT LIKE 'sqlite_%'";
        if (version == 0 && !db.Query<string>(objects, transaction: tx).Any())
        {
            foreach (var statement in Schema) db.Execute(statement, transaction: tx);
            db.Execute("PRAGMA user_version=1", transaction: tx);
        }

        var actual = db.Query<string>(objects, transaction: tx).Select(Normalise).ToArray();
        if (db.ExecuteScalar<int>("PRAGMA user_version", transaction: tx) != 1 ||
            !actual.Order().SequenceEqual(Schema.Select(Normalise).Order()) ||
            db.ExecuteScalar<string>("PRAGMA quick_check", transaction: tx) != "ok" ||
            db.Query("PRAGMA foreign_key_check", transaction: tx).Any())
            throw new DeskException("Unexpected schema, version or damaged records. Use the matching GradeDesk version or restore a verified backup.");

        tx.Commit();
        ready = true;
        static string Normalise(string sql) => sql.ReplaceLineEndings("\n");
    }

    private SqliteConnection Connect()
    {
        var db = new SqliteConnection(connectionString);
        try
        {
            db.Open();
            db.CreateCollation("NOCASE", StringComparer.OrdinalIgnoreCase.Compare);
            if (db.ExecuteScalar<int>("PRAGMA foreign_keys") != 1)
                throw new DeskException("SQLite cannot enforce foreign keys. Check the installed SQLite runtime.");
            return db;
        }
        catch { db.Dispose(); throw; }
    }

    internal SqliteConnection Open() => ready ? Connect() :
        throw new DeskException("Initialise the database before continuing.");

    internal T Write<T>(Func<SqliteConnection, SqliteTransaction, T> operation)
    {
        using var db = Open();
        using var tx = db.BeginTransaction(deferred: false);
        var result = operation(db, tx);
        tx.Commit();
        return result;
    }

    internal static void Updated(int count)
    {
        if (count != 1) throw new DeskException("Record no longer exists. Reopen the list.");
    }

    internal static string Required(string? value, string label)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Contains('\0'))
            throw new DeskException($"{label} is required and must contain valid text.");
        return value.Trim();
    }
}
