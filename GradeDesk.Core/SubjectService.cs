using Dapper;
using System.Globalization;

namespace GradeDesk.Core;

public sealed class Subject
{
    public int SubjectId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public bool IsFinalised { get; set; }
    public int Allocated { get; set; }
    public int Remaining => 10000 - Allocated;
    public bool CanFinalise => !IsFinalised && Remaining == 0;
}

public sealed class Assessment
{
    public int AssessmentId { get; set; }
    public int SubjectId { get; set; }
    public string Name { get; set; } = "";
    public int MaxMark { get; set; }
    public int WeightBp { get; set; }
}

public static class Weight
{
    public static int Parse(string value)
    {
        var text = value.Trim();
        if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var percent)
            || percent is <= 0 or > 100 || (text.Contains('.') && text.Length - text.IndexOf('.') > 3))
            throw new DeskException("Weight must be above 0 and at most 100. Use up to two decimal places, e.g. 33.33.");
        return (int)(percent * 100);
    }

    public static string Format(int units) => (units / 100m).ToString("0.##", CultureInfo.InvariantCulture);
}

public sealed class SubjectService(Database database, AccountService account)
{
    private const string Summary = """
        SELECT s.*, COALESCE((SELECT SUM(WeightBp) FROM Assessment a
        WHERE a.SubjectId=s.SubjectId),0) AS Allocated FROM Subject s
        """;

    public List<Subject> List()
    {
        account.RequireAccess();
        using var db = database.Open();
        return db.Query<Subject>(Summary + " ORDER BY Code").ToList();
    }

    public Subject Get(int id)
    {
        account.RequireAccess();
        using var db = database.Open();
        return db.QuerySingleOrDefault<Subject>(Summary + " WHERE SubjectId=@id", new { id })
            ?? throw new DeskException("Subject not found. Return to Subjects.");
    }

    public int Save(Subject subject)
    {
        account.RequireAccess();
        var row = new
        {
            subject.SubjectId,
            Code = Database.Required(subject.Code, "Subject code").ToUpperInvariant(),
            Name = Database.Required(subject.Name, "Subject name")
        };
        return database.Write((db, tx) =>
        {
            if (db.ExecuteScalar<bool>("SELECT EXISTS(SELECT 1 FROM Subject WHERE Code=@Code AND SubjectId<>@SubjectId)", row, tx))
                throw new DeskException("This subject code is already in use.");
            if (row.SubjectId == 0)
                return db.ExecuteScalar<int>("INSERT INTO Subject(Code,Name,IsFinalised) VALUES(@Code,@Name,0) RETURNING SubjectId", row, tx);
            Database.Updated(db.Execute("UPDATE Subject SET Code=@Code, Name=@Name, IsFinalised=0 WHERE SubjectId=@SubjectId", row, tx));
            return row.SubjectId;
        });
    }

    public void Remove(int id)
    {
        account.RequireAccess();
        Database.Updated(database.Write((db, tx) =>
            db.Execute("DELETE FROM Subject WHERE SubjectId=@id", new { id }, tx)));
    }

    public void Finalise(int id)
    {
        account.RequireAccess();
        database.Write((db, tx) =>
        {
            var subject = db.QuerySingleOrDefault<Subject>(Summary + " WHERE SubjectId=@id", new { id }, tx);
            if (subject?.CanFinalise != true)
                throw new DeskException("Only a draft with exactly 100% assigned can be finalised.");
            return db.Execute("UPDATE Subject SET IsFinalised=1 WHERE SubjectId=@id", new { id }, tx);
        });
    }

    public List<Assessment> Components(int subjectId)
    {
        account.RequireAccess();
        using var db = database.Open();
        return db.Query<Assessment>("SELECT * FROM Assessment WHERE SubjectId=@subjectId ORDER BY AssessmentId",
            new { subjectId }).ToList();
    }

    public void SaveComponent(int subjectId, int id, string name, string maximum, string percentage)
    {
        account.RequireAccess();
        name = Database.Required(name, "Component name");
        if (!int.TryParse(maximum.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int maxMark) || maxMark < 1)
            throw new DeskException("Maximum mark must be a positive whole number.");
        int weightBp = Weight.Parse(percentage);
        var row = new { subjectId, id, name, maxMark, weightBp };

        // Acquire the write lock before calculating the remaining allowance.
        database.Write((db, tx) =>
        {
            var others = db.Query<Assessment>("SELECT * FROM Assessment WHERE SubjectId=@subjectId AND AssessmentId<>@id", row, tx).ToList();
            if (others.Any(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase)))
                throw new DeskException("This component name is already used in this subject.");
            var remaining = 10000 - others.Sum(a => a.WeightBp);
            if (weightBp > remaining)
                throw new DeskException($"Total would exceed 100%. This component can use at most {Weight.Format(remaining)}%.");

            Database.Updated(db.Execute("UPDATE Subject SET IsFinalised=0 WHERE SubjectId=@subjectId", row, tx));
            var changed = db.Execute(id == 0
                ? "INSERT INTO Assessment(SubjectId,Name,MaxMark,WeightBp) VALUES(@subjectId,@name,@maxMark,@weightBp)"
                : """
                    UPDATE Assessment SET Name=@name,MaxMark=@maxMark,WeightBp=@weightBp
                    WHERE AssessmentId=@id AND SubjectId=@subjectId
                    """, row, tx);
            Database.Updated(changed);
            return changed;
        });
    }

    public void RemoveComponent(int subjectId, int id)
    {
        account.RequireAccess();
        database.Write((db, tx) =>
        {
            Database.Updated(db.Execute("DELETE FROM Assessment WHERE AssessmentId=@id AND SubjectId=@subjectId", new { id, subjectId }, tx));
            return db.Execute("UPDATE Subject SET IsFinalised=0 WHERE SubjectId=@subjectId", new { subjectId }, tx);
        });
    }
}
