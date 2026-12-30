using GradeDesk.Core;

namespace gradedesk;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();
        builder.Services.AddMauiBlazorWebView();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(_ => new Database(Path.Combine(FileSystem.AppDataDirectory, "GradeDesk.db")));
        builder.Services.AddSingleton<AccountService>();
        builder.Services.AddSingleton<StudentService>();
        builder.Services.AddSingleton<SubjectService>();
        return builder.Build();
    }
}
