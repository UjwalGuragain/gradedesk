namespace gradedesk;

public partial class App : Application
{
    public App() => InitializeComponent();

    protected override Window CreateWindow(IActivationState? activationState)
    {
        Page page;
        try
        {
            // WinUI can initialise WebView2 before the Blazor control's events run.
            var folder = Path.Combine(FileSystem.AppDataDirectory, "WebView2");
            Directory.CreateDirectory(folder);
            Environment.SetEnvironmentVariable("WEBVIEW2_USER_DATA_FOLDER", folder, EnvironmentVariableTarget.Process);
            page = new MainPage();
        }
        catch (Exception ex)
        {
            page = new ContentPage
            {
                Content = new Label
                {
                    Margin = 32,
                    Text = $"GradeDesk could not start. Check the WebView2 runtime and write access to local app data, then restart. {ex.Message}"
                }
            };
        }
        return new Window(page) { Title = "GradeDesk", MinimumWidth = 420, MinimumHeight = 480 };
    }
}
