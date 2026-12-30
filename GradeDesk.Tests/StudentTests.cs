using SkiaSharp;

namespace GradeDesk.Tests;

public class StudentTests : Fixture
{
    private readonly StudentService students;
    private static Student Example(string number = " s-101 ") => new()
    {
        FullName = " Mira Example ", StudentNumber = number, Programme = "Computing",
        ClassName = "A", Semester = 2
    };

    public StudentTests()
    {
        Login();
        students = new(Db, Account);
    }

    [Fact]
    public void SearchEditDeactivateRestoreAndRejectDuplicates()
    {
        var id = students.Save(Example());
        var row = students.Get(id);
        Assert.Equal("Mira Example", row.FullName);
        Assert.Equal("S-101", row.StudentNumber);
        Assert.Null(row.Photo);
        Assert.Null(row.Email);
        row.FullName = "Mira Test";
        row.Email = "mira@example.org";
        students.Save(row);
        Assert.Equal(row.Email, students.Get(id).Email);
        Assert.Single(students.Search("test", "computing"));
        Assert.Empty(students.Search("test", "History"));
        Assert.Single(students.Search("s-10"));
        Assert.Equal("Computing", Assert.Single(students.Programmes()));
        Assert.Throws<DeskException>(() => students.Save(Example("S-101")));
        students.SetActive(id, false);
        Assert.Empty(students.Search());
        Assert.False(Assert.Single(students.Search(active: false)).IsActive);
        Assert.Single(students.Search(active: null));
        Assert.Throws<DeskException>(() => students.Save(Example(" s-101 ")));
        var other = students.Get(students.Save(Example("s-102")));
        other.StudentNumber = "S-101";
        Assert.Throws<DeskException>(() => students.Save(other));
        students.SetActive(id,true);
        Assert.Equal(2, students.Search().Count);
    }

    [Fact]
    public void DatabaseChecksStatusSemesterAndNormalisedNumber()
    {
        students.Save(Example());
        using var db = Db.Open();
        Assert.Throws<SqliteException>(() => db.Execute("UPDATE Student SET IsActive=2"));
        Assert.Throws<SqliteException>(() => db.Execute("UPDATE Student SET Semester=0"));
        Assert.Throws<SqliteException>(() => db.Execute("UPDATE Student SET StudentNumber=' s-101 '"));
        Assert.Throws<SqliteException>(() => db.Execute("UPDATE Student SET StudentNumber='s-101'"));
        Assert.Throws<DeskException>(() => StudentService.ParseSemester("1.5"));
        Assert.Equal(2, StudentService.ParseSemester(" 2 "));
    }

    [Fact]
    public void RejectsInvalidDataAndUnauthorisedAccess()
    {
        var row = Example();
        row.Semester = 0;
        Assert.Throws<DeskException>(() => students.Save(row));
        row.Semester = 1;
        row.Email = "wrong";
        Assert.Throws<DeskException>(() => students.Save(row));
        row.Email = null;
        row.Programme = " ";
        Assert.Throws<DeskException>(() => students.Save(row));
        Assert.Empty(students.Search());
        Account.Lock();
        Assert.Throws<DeskException>(() => students.Search());
        Assert.Throws<DeskException>(() => students.Get(1));
        Assert.Throws<DeskException>(() => students.Save(Example()));
        Assert.Throws<DeskException>(() => students.SetActive(1,true));
        Account.Logout();
        Assert.Throws<DeskException>(() => students.Programmes());
    }

    private static byte[] Image(SKEncodedImageFormat format, int width = 16)
    {
        using var bitmap = new SKBitmap(width, 12);
        bitmap.Erase(SKColors.Navy);
        using var encoded = bitmap.Encode(format,90);
        return encoded.ToArray();
    }

    [Theory]
    [InlineData(SKEncodedImageFormat.Png)]
    [InlineData(SKEncodedImageFormat.Jpeg)]
    public async Task BlobSurvivesMovingSourceAndReopeningDatabase(SKEncodedImageFormat format)
    {
        var source = Path.Combine(Folder,"sample");
        var bytes = Image(format);
        File.WriteAllBytes(source,bytes);
        var row = Example();
        using (var stream = File.OpenRead(source)) row.Photo = await PhotoValidator.ReadAsync(stream);
        int id = students.Save(row);
        File.Move(source,source + ".moved");
        var reopened = new Database(FileName);
        reopened.Initialise();
        var signedIn = new AccountService(reopened, Clock);
        signedIn.SignIn("Tutor",Password);
        var directory = new StudentService(reopened,signedIn);
        var saved = directory.Get(id);
        Assert.Equal(bytes,saved.Photo);
        saved.Photo = Image(SKEncodedImageFormat.Png,32);
        directory.Save(saved);
        Assert.Equal(saved.Photo,directory.Get(id).Photo);
        saved.Photo = null;
        directory.Save(saved);
        Assert.Null(directory.Get(id).Photo);
    }

    [Fact]
    public async Task InvalidImagesCannotReplaceStudentData()
    {
        var row = students.Get(students.Save(Example()));
        foreach (var bytes in new byte[][] { [1,2,3], Image(SKEncodedImageFormat.Png)[..^12],
            Image(SKEncodedImageFormat.Jpeg)[..^10], Image(SKEncodedImageFormat.Png,4097), new byte[PhotoValidator.MaxBytes+1] })
        {
            row.Photo = bytes;
            Assert.Throws<DeskException>(() => students.Save(row));
        }
        using var big = new MemoryStream(new byte[PhotoValidator.MaxBytes+2]);
        await Assert.ThrowsAsync<DeskException>(() => PhotoValidator.ReadAsync(big));
        Assert.Null(students.Get(row.StudentId).Photo);
    }
}
