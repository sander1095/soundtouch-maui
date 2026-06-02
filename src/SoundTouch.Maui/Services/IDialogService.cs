namespace SoundTouchMaui.Services;

// Thin wrapper over Page.DisplayAlertAsync / DisplayActionSheetAsync so
// view models can ask the user a yes/no question or pick from a list
// without taking a hard dependency on Application.Current.Windows[0].Page.
//
// The MAUI implementation lives in DialogService; tests can substitute a
// fake that returns canned answers.
public interface IDialogService
{
    Task<bool> ConfirmAsync(
        string title,
        string message,
        string accept = "OK",
        string cancel = "Cancel"
    );

    Task<string?> ChooseAsync(string title, string cancel, params string[] choices);

    Task AlertAsync(string title, string message, string accept = "OK");
}

internal sealed class DialogService : IDialogService
{
    public Task<bool> ConfirmAsync(
        string title,
        string message,
        string accept = "OK",
        string cancel = "Cancel"
    )
    {
        var page = ResolvePage();
        return page is null
            ? Task.FromResult(false)
            : page.DisplayAlertAsync(title, message, accept, cancel);
    }

    public async Task<string?> ChooseAsync(string title, string cancel, params string[] choices)
    {
        var page = ResolvePage();
        if (page is null)
            return null;
        var picked = await page.DisplayActionSheetAsync(title, cancel, null, choices);
        return string.IsNullOrEmpty(picked) || picked == cancel ? null : picked;
    }

    public Task AlertAsync(string title, string message, string accept = "OK")
    {
        var page = ResolvePage();
        return page?.DisplayAlertAsync(title, message, accept) ?? Task.CompletedTask;
    }

    // Resolves the current page through Application → Windows → Page,
    // taking the first non-null result. Returns null if no window is
    // available (e.g. very early in app start-up, or in unit tests).
    private static Page? ResolvePage()
    {
        var app = Application.Current;
        if (app is null)
            return null;
        foreach (var w in app.Windows)
        {
            if (w?.Page is { } p)
                return p;
        }
        return null;
    }
}
