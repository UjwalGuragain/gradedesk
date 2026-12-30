# GradeDesk

GradeDesk is a C# .NET MAUI Blazor Hybrid desktop application for managing student records and assessment setup. It uses a local SQLite database and provides teacher authentication, student profile management, and subject and assessment management.

This milestone runs offline on Windows. It has one local teacher account, with no marks, enrolments, server, synchronisation or seeded records.

## Build and run on Windows

Use an x64 Windows desktop with WebView2 Runtime, the Windows App SDK runtime required by the unpackaged app, .NET SDK 11 and the MAUI workload. The existing Windows target is `net11.0-windows10.0.19041.0` with minimum OS build 17763. This workspace has SDK 11.0.100 and MAUI 11.0.0. The installed .NET 10 runtime alone cannot build this project. If needed, install the [Windows .NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11), then run `dotnet workload install maui` from an elevated terminal with SDK 11 selected. [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) and [Windows App SDK downloads](https://learn.microsoft.com/windows/apps/windows-app-sdk/downloads) are available from Microsoft.

From the folder containing GradeDesk.slnx, run these commands in PowerShell. Close a running GradeDesk window before rebuilding. NuGet needs access to packages during restore.

```powershell
dotnet --list-sdks
dotnet workload list
dotnet new list maui
dotnet restore GradeDesk.slnx
dotnet build gradedesk.csproj -f net11.0-windows10.0.19041.0 --no-restore
dotnet test GradeDesk.Tests/GradeDesk.Tests.csproj --no-restore
.\bin\Debug\net11.0-windows10.0.19041.0\win-x64\gradedesk.exe
```

For a CLI-driven launch use `dotnet run --project gradedesk.csproj -f net11.0-windows10.0.19041.0`. The verification run launched the compiled EXE directly with PowerShell Start-Process.

## First use and recovery

1. On an empty database, create a username and confirm a unique passphrase of 15–128 characters. Choose a long, memorable phrase. Spaces are significant in passwords. Other text is trimmed. Save the displayed recovery code offline before continuing.
2. Sign in. Use **Lock** to hide the records and enter your password to return to Students. **Sign out** clears the signed-in username. Save edits before locking or signing out.
3. **Account** shows the teacher name and current SQLite path. Change the password here using the current one. This keeps the existing recovery code valid.
4. To recover access, sign out, select **Forgot password?**, enter the username and current code, and confirm the new password. Save the replacement code offline. The old code stops working and a new sign-in is required. No bypass or default account is provided. Losing both credentials prevents in-app recovery.

The account service uses Identity's salted PasswordHasher separately for the password and a random 128-bit recovery code. Five failed credential checks cause a 30-second delay shared across those forms in the current process. This delay resets on restart. The password length choice draws on [NIST SP 800-63B](https://pages.nist.gov/800-63-4/sp800-63b.html). The app does not implement a breached-password list or claim full NIST compliance.

**Sign-in does not encrypt SQLite.** Anyone with file access can read or change records. Protect your Windows account and backup location. Close all instances before backing up the data folder. Keep credentials, photos, databases, journals and backups out of Git. Never delete a database to fix a startup error.

## Storage and structure

- `gradedesk.csproj`, `MauiProgram.cs`, `App.xaml.cs` and `MainPage.xaml.cs` host the Windows app, register services, and set a process-specific WebView2 profile before creating the control. The starter's application identity is retained.
- `Components/Routes.razor` checks storage before presenting setup or sign-in. Only signed-in sessions mount the records router. `Components/Pages` contains SignIn, Security, Students, Profile, Subjects and Assessments. `wwwroot/app.css` supplies the responsive styling.
- `GradeDesk.Core/Database.cs` receives an absolute path, enables foreign keys per connection, and verifies schema version 1, schema definitions, SQLite quick check and foreign keys. Only an empty, unversioned database is initialised. Unexpected versions and changed schema definitions stop startup. There is no automatic repair or migration.
- The four strict tables are Teacher, Student, Subject and Assessment. Four SQLite triggers add checks for draft creation, exact finalisation and weight limits. The only cascading relationship is Subject → Assessment. Service writes maintain the draft state. Use the app for changes.
- `AccountService.cs` guards protected methods independently of navigation. Reset updates both hashes in one transaction. `StudentService.cs` normalises student numbers and checks inactive rows too. `PhotoValidator.cs` limits the stream to 2 MiB plus one detection byte, checks the format and dimensions, then decodes the image before storing its original bytes. Use a still PNG/JPEG, at most 4096 pixels per side and 12 million pixels total. Strict end-marker checks can reject files with trailing data.
- `SubjectService.cs` parses decimal percentages using a dot and converts to integer hundredths. A [non-deferred write transaction](https://learn.microsoft.com/dotnet/standard/data/sqlite/transactions) locks before checking other components. An edit excludes its own previous value. A draft can be incomplete. Explicit finalisation requires exactly 10000 units. Subject edits and component changes reopen a draft in the same transaction.
- `GradeDesk.Tests` references Core. Each test uses a temporary directory and a file-backed database. Tests do not modify the Windows account database.

The database is `Path.Combine(FileSystem.AppDataDirectory, "GradeDesk.db")`. On this unpackaged build it was observed at `%LOCALAPPDATA%\User Name\com.companyname.gradedesk\Data\GradeDesk.db` (the folder name “User Name” is literal). **Account** reads the main path from `PRAGMA database_list`. WebView2 uses the adjacent `WebView2` directory. Existing template caches from older runs may remain under ignored build output. [Microsoft explains WebView2 user data folders here](https://learn.microsoft.com/microsoft-edge/webview2/concepts/user-data-folder).

## Dependencies and attribution

The starting point was the existing Microsoft MAUI Blazor Hybrid template in this repository. The GradeDesk components, CSS, icon, services and tests were developed here with Codex assistance using the supplied milestone description. No design file was present. No other student's code or remote was used.

| Package | Resolved version | Purpose |
| --- | --- | --- |
| [Microsoft.Maui.Controls](https://www.nuget.org/packages/Microsoft.Maui.Controls/11.0.0) | 11.0.0 | Desktop host and native file picker |
| [Microsoft.AspNetCore.Components.WebView.Maui](https://www.nuget.org/packages/Microsoft.AspNetCore.Components.WebView.Maui/11.0.0) | 11.0.0 | Local Razor rendering |
| [Microsoft.Data.Sqlite](https://www.nuget.org/packages/Microsoft.Data.Sqlite/11.0.1) | 11.0.1 | SQLite provider |
| [Dapper](https://www.nuget.org/packages/Dapper/2.1.100) | 2.1.100 | Parameterised statements and mapping |
| [Microsoft.Extensions.Identity.Core](https://www.nuget.org/packages/Microsoft.Extensions.Identity.Core/11.0.1) | 11.0.1 | Password hashing and verification |
| [SkiaSharp](https://www.nuget.org/packages/SkiaSharp/4.159.0) | 4.159.0 | Decode PNG/JPEG data and inspect dimensions in Core |
| [Microsoft.NET.Test.Sdk](https://www.nuget.org/packages/Microsoft.NET.Test.Sdk/18.13.0) | 18.13.0 | Test host |
| [xunit](https://www.nuget.org/packages/xunit/2.9.3) | 2.9.3 | Test assertions and discovery attributes |
| [xunit.runner.visualstudio](https://www.nuget.org/packages/xunit.runner.visualstudio/3.1.5) | 3.1.5 | VSTest adapter for dotnet test |

Run `dotnet list GradeDesk.slnx package --no-restore` after restore to inspect the direct versions.

## Executed checks

- Solution restore succeeded. The final Windows Debug build succeeded with 0 warnings and 0 errors.
- xUnit passed 27 cases, with 0 failed and 0 skipped. A sandboxed attempt timed out connecting to the test host. The successful runs used a normal Windows test-host connection.
- Tests cover schema restart and refusal of incompatible files, foreign keys, authentication, throttling, password change, recovery rotation, locked access, student search / edit / statuses / duplicate rejection, image validation, subjects and cascades, allocation rollback, competing writes and finalisation. PNG and JPEG tests moved the original file, reopened the database in a new service instance, and compared the saved bytes.
- Windows smoke check only. The compiled EXE launched and responded with the title GradeDesk. The database and corrected WebView2 process profile were observed under local app data. Accessibility inspection did not verify the rendered forms. The app was no longer running at a later check. No teacher account was created by the verification process.

## Manual Windows checklist — pending

Use fictional records in a test Windows profile. Keep recovery codes private. Avoid testing destructive actions on real data.

- [ ] Launch, check first-run setup, reject short or mismatched passwords, save the code offline, and sign in. Restart and confirm setup is unavailable. Check **Account** for the actual database path.
- [ ] Tab through labelled controls at wide and narrow window widths. Check focus, Enter submission, error messages and preservation of entered fields.
- [ ] Add S-101, Mira Example, Computing, semester 2, class A, mira@example.org. Try invalid semester/email and a duplicate ` s-101 `. Search by name/number and filter by programme and status. Open details and edit.
- [ ] Confirm a missing photo shows a silhouette. Cancel the picker, select a PNG, replace with a JPEG, try corrupt and oversized files and verify the prior preview remains. Save, move the original file, close and reopen GradeDesk, sign in and verify the photo. Remove the photo and save again.
- [ ] Cancel deactivation, then confirm it. Check Inactive and All, retry the duplicate while inactive, then restore.
- [ ] Add CS6004, Application Development. Try a duplicate code. Open and add Coursework out of 100 at 60% and Practical exam out of 50 at 40%. Finalise at 100%. Edit the practical to 41% and confirm rejection leaves the saved plan finalised at 100%. Save 35% and verify 95% assigned, 5% remaining, Draft and finalisation disabled.
- [ ] Restore 40%, finalise and edit the subject name. Verify Draft. Try a custom component name, removal cancellation and confirmed removal. On another subject use 33.33%, 33.33% and 33.34%. Reuse a component name across subjects. Cancel subject deletion, then confirm deletion of a disposable subject. Check the other subject remains intact.
- [ ] With a profile open, lock and try Back, Forward and Alt+Left. Records must remain hidden. Try a wrong password and unlock correctly. Repeat after signing out. If using a debugging harness, try protected paths such as `/students/1` and `/subjects/1` directly while signed out.
- [ ] Change the password, verify the prior password fails, then reset via Forgot password. Store the new code offline, reject the previous code and sign in with the new password. Verify the delay after five failed attempts.
