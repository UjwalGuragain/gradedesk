namespace GradeDesk.Tests;

public class SubjectTests : Fixture
{
    private readonly SubjectService subjects;
    private readonly int id;

    public SubjectTests()
    {
        Login();
        subjects = new(Db, Account);
        id = subjects.Save(new Subject { Code = " cs6004 ", Name = " Applications " });
    }

    [Fact]
    public void UniqueCodesNamesScopedToSubjectAndCascade()
    {
        Assert.Equal("CS6004", Assert.Single(subjects.List()).Code);
        Assert.Throws<DeskException>(() => subjects.Save(new Subject { Code = " Cs6004 ", Name = "Other" }));
        var second = subjects.Save(new Subject { Code = "CS6005", Name = "Systems" });
        subjects.SaveComponent(id,0,"Coursework","100","60");
        subjects.SaveComponent(second,0,"coursework","20","20");
        Assert.Throws<DeskException>(() => subjects.SaveComponent(id,0," COURSEwork ","10","5"));
        var subject = subjects.Get(id);
        subject.Code = " cs6005 ";
        Assert.Throws<DeskException>(() => subjects.Save(subject));
        subjects.Remove(id);
        Assert.Empty(subjects.Components(id));
        Assert.Single(subjects.Components(second));
        Assert.Throws<DeskException>(() => subjects.Get(id));
        Assert.Equal(second, Assert.Single(subjects.List()).SubjectId);
    }

    [Fact]
    public void PracticalEditsAreAtomicAndExcludeOldWeight()
    {
        subjects.SaveComponent(id,0,"Coursework","100","60");
        Assert.Throws<DeskException>(() => subjects.Finalise(id));
        subjects.SaveComponent(id,0,"Practical exam","50","40");
        var practical = subjects.Components(id).Last();
        Assert.Equal(50,practical.MaxMark);
        Assert.Equal(4000,practical.WeightBp);
        Assert.False(subjects.Get(id).IsFinalised);
        subjects.Finalise(id);
        Assert.Throws<DeskException>(() => subjects.SaveComponent(id,practical.AssessmentId,"Changed","80","41"));
        Assert.Throws<DeskException>(() => subjects.SaveComponent(id,0,"Extra","5","0.01"));
        Assert.Equal(2,subjects.Components(id).Count);
        Assert.Equal("Practical exam",subjects.Components(id).Last().Name);
        Assert.Equal(10000,subjects.Get(id).Allocated);
        Assert.True(subjects.Get(id).IsFinalised);
        subjects.SaveComponent(id,practical.AssessmentId,practical.Name,"50","35.00");
        var draft = subjects.Get(id);
        Assert.Equal(9500,draft.Allocated);
        Assert.Equal(500,draft.Remaining);
        Assert.False(draft.IsFinalised);
        Assert.False(draft.CanFinalise);
        Assert.Throws<DeskException>(() => subjects.Finalise(id));
    }

    [Fact]
    public void HundredthsAreExactAndEveryChangeReopensDraft()
    {
        subjects.SaveComponent(id,0,"A","1","33.33");
        subjects.SaveComponent(id,0,"B","1","33.33");
        subjects.SaveComponent(id,0,"C","1","33.34");
        Assert.True(subjects.Get(id).CanFinalise);
        subjects.Finalise(id);
        var subject = subjects.Get(id);
        subject.Name = "Changed";
        subjects.Save(subject);
        Assert.Equal("Changed",subjects.Get(id).Name);
        Assert.False(subjects.Get(id).IsFinalised);
        subjects.Finalise(id);
        var first = subjects.Components(id).First();
        subjects.SaveComponent(id,first.AssessmentId,"Group coursework","100","33.33");
        Assert.False(subjects.Get(id).IsFinalised);
        subjects.Finalise(id);
        subjects.RemoveComponent(id,first.AssessmentId);
        Assert.False(subjects.Get(id).IsFinalised);
        Assert.Equal(6667,subjects.Get(id).Allocated);
    }

    [Theory]
    [InlineData("0","10")]
    [InlineData("-1","10")]
    [InlineData("1.5","10")]
    [InlineData("10","33.333")]
    [InlineData("10","1.000")]
    [InlineData("10","0")]
    [InlineData("10","101")]
    public void InvalidInputIsNeverInserted(string maximum,string weight)
    {
        Assert.Throws<DeskException>(() => subjects.SaveComponent(id,0,"Quiz",maximum,weight));
        Assert.Empty(subjects.Components(id));
    }

    [Fact]
    public void FailedWriteRollsBackDraftFlagAndDatabaseRejectsInvalidSql()
    {
        subjects.SaveComponent(id,0,"Quiz","10","100");
        subjects.Finalise(id);
        Assert.Throws<DeskException>(() => subjects.SaveComponent(id,999,"Missing","1","10"));
        Assert.True(subjects.Get(id).IsFinalised);
        using var db = Db.Open();
        Assert.Throws<SqliteException>(() => db.Execute("INSERT INTO Assessment VALUES(5,@id,'Extra',1,1)",new { id }));
        Assert.Throws<SqliteException>(() => db.Execute("UPDATE Assessment SET MaxMark=0"));
        Assert.Throws<SqliteException>(() => db.Execute("UPDATE Assessment SET WeightBp=2.5"));
        subjects.RemoveComponent(id,subjects.Components(id).Single().AssessmentId);
        Assert.Throws<SqliteException>(() => db.Execute("UPDATE Subject SET IsFinalised=1"));
    }

    [Fact]
    public async Task CompetingWritersCannotBothAllocateSixtyPercent()
    {
        var other = new Database(FileName);
        other.Initialise();
        var otherAccount = new AccountService(other, Clock);
        otherAccount.SignIn("Tutor",Password);
        var second = new SubjectService(other,otherAccount);
        using var start = new ManualResetEventSlim();
        Task<bool> Attempt(SubjectService service, string name) => Task.Run(() =>
        {
            start.Wait();
            try
            {
                service.SaveComponent(id,0,name,"100","60");
                return true;
            }
            catch (DeskException ex) when (ex.Message.Contains("exceed")) { return false; }
        });
        var attempts = new[] { Attempt(subjects,"Coursework"), Attempt(second,"Exam") };
        start.Set();
        Assert.Single(await Task.WhenAll(attempts), result => result);
        Assert.Equal(6000,subjects.Get(id).Allocated);
        Assert.Single(subjects.Components(id));
    }

    [Fact]
    public void ProtectedOperationsRequireSignIn()
    {
        Account.Lock();
        Assert.Throws<DeskException>(() => subjects.Get(id));
        Assert.Throws<DeskException>(() => subjects.Components(id));
        Assert.Throws<DeskException>(() => subjects.Remove(id));
        Assert.Throws<DeskException>(() => subjects.SaveComponent(id,0,"Exam","20","100"));
        Assert.Throws<DeskException>(() => subjects.Finalise(id));
        Account.Logout();
        Assert.Throws<DeskException>(() => subjects.List());
    }
}
