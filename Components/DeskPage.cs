using GradeDesk.Core;
using Microsoft.AspNetCore.Components;
using Microsoft.Data.Sqlite;

namespace gradedesk.Components;

public abstract class DeskPage : ComponentBase
{
    protected string? Error;
    protected string? Notice;

    protected void Run(Action action, string? success = null)
    {
        Error = Notice = null;
        try
        {
            action();
            Notice = success;
        }
        catch (DeskException ex) { Error = ex.Message; }
        catch (SqliteException ex)
        {
            Error = $"Database error {ex.SqliteErrorCode}. Check access, free space and other open instances, then retry.";
        }
        catch (FormatException) { Error = "Account data is unreadable. Check your backup before continuing."; }
    }
}
