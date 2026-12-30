using Dapper;
using System.Net.Mail;

namespace GradeDesk.Core;

public sealed class Student
{
    public int StudentId { get; set; }
    public string StudentNumber { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Programme { get; set; } = "";
    public int Semester { get; set; } = 1;
    public string ClassName { get; set; } = "";
    public string? Email { get; set; }
    public byte[]? Photo { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class StudentService(Database database, AccountService account)
{
    public static int ParseSemester(string text) =>
        int.TryParse(text.Trim(), out int number) && number > 0 ? number :
            throw new DeskException("Semester must be a positive whole number.");

    public List<Student> Search(string search = "", string programme = "", bool? active = true)
    {
        account.RequireAccess();
        using var db = database.Open();
        db.CreateFunction("contains_text", (string text, string term) =>
            text.Contains(term, StringComparison.OrdinalIgnoreCase));
        return db.Query<Student>("""
            SELECT StudentId, StudentNumber, FullName, Programme, Semester, ClassName, IsActive
            FROM Student WHERE (@active IS NULL OR IsActive=@active)
              AND (@programme='' OR Programme=@programme COLLATE NOCASE)
              AND (contains_text(FullName,@term) OR contains_text(StudentNumber,@term))
            ORDER BY FullName COLLATE NOCASE, StudentNumber
            """, new { active, programme = programme.Trim(), term = search.Trim() }).ToList();
    }

    public List<string> Programmes()
    {
        account.RequireAccess();
        using var db = database.Open();
        return db.Query<string>("SELECT DISTINCT Programme COLLATE NOCASE FROM Student ORDER BY 1").ToList();
    }

    public Student Get(int id)
    {
        account.RequireAccess();
        using var db = database.Open();
        return db.QuerySingleOrDefault<Student>("SELECT * FROM Student WHERE StudentId=@id", new { id })
            ?? throw new DeskException("Student not found. Return to Students.");
    }

    public int Save(Student input)
    {
        account.RequireAccess();
        if (input.Semester <= 0) throw new DeskException("Semester must be a positive whole number.");
        var email = string.IsNullOrWhiteSpace(input.Email) ? null : input.Email.Trim();
        if (email != null && (!MailAddress.TryCreate(email, out var address) || address.Address != email))
            throw new DeskException("Enter a valid email address or leave it empty.");
        if (input.Photo != null) PhotoValidator.Validate(input.Photo);
        var row = new
        {
            input.StudentId, input.Semester, input.Photo, Email = email,
            StudentNumber = Database.Required(input.StudentNumber, "Student number").ToUpperInvariant(),
            FullName = Database.Required(input.FullName, "Full name"),
            Programme = Database.Required(input.Programme, "Programme"),
            ClassName = Database.Required(input.ClassName, "Class")
        };
        return database.Write((db, tx) =>
        {
            if (db.ExecuteScalar<bool>("SELECT EXISTS(SELECT 1 FROM Student WHERE StudentNumber=@StudentNumber AND StudentId<>@StudentId)", row, tx))
                throw new DeskException("This student number is already used. Check inactive students too.");
            if (row.StudentId == 0)
                return db.ExecuteScalar<int>("""
                    INSERT INTO Student(StudentNumber,FullName,Programme,Semester,ClassName,Email,Photo,IsActive)
                    VALUES(@StudentNumber,@FullName,@Programme,@Semester,@ClassName,@Email,@Photo,1)
                    RETURNING StudentId
                    """, row, tx);
            Database.Updated(db.Execute("""
                UPDATE Student SET StudentNumber=@StudentNumber, FullName=@FullName, Programme=@Programme,
                    Semester=@Semester, ClassName=@ClassName, Email=@Email, Photo=@Photo WHERE StudentId=@StudentId
                """, row, tx));
            return row.StudentId;
        });
    }

    public void SetActive(int id, bool active)
    {
        account.RequireAccess();
        Database.Updated(database.Write((db, tx) =>
            db.Execute("UPDATE Student SET IsActive=@active WHERE StudentId=@id", new { id, active }, tx)));
    }
}
