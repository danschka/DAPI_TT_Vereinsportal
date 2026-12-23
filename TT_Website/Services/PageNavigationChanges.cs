namespace TT_Website.Services;

// Only signal that the menu changed. Each connected menu reads its own permitted pages.
public sealed class PageNavigationChanges
{
    public event Action? Changed;
    public void Notify() => Changed?.Invoke();
}
