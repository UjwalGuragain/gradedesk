namespace gradedesk;

public partial class MainPage : ContentPage
{
    public MainPage()
    {
        InitializeComponent();
        blazorWebView.BlazorWebViewInitialized += (_, args) =>
        {
            var view = args.WebView;
            void DisableAutofill()
            {
                if (view.CoreWebView2?.Settings is { } settings)
                {
                    settings.IsPasswordAutosaveEnabled = false;
                    settings.IsGeneralAutofillEnabled = false;
                }
            }
            view.CoreWebView2Initialized += (_, _) => DisableAutofill();
            DisableAutofill();
        };
    }
}
