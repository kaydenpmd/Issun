using Microsoft.UI.Dispatching;

namespace Issun.ViewModels;

/// <summary>
/// A few words beside a button that clear themselves, such as the words for a
/// copy that failed. Confirmation that belongs to one moment, so it must not
/// stay on screen asserting it after the moment has passed. UI thread only.
/// </summary>
public sealed class Flash : Observable
{
    /// <summary>The words for a copy that failed, beside Copy log and in the cards' error lines, so they change in one place.</summary>
    public const string CouldntCopy = "Couldn't copy. Try again.";

    private int _copies;
    private readonly DispatcherQueueTimer _timer;
    private string? _text;

    public Flash(DispatcherQueue dispatcher)
    {
        _timer = dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(3);
        _timer.IsRepeating = false;
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            Text = null;
        };
    }

    public string? Text
    {
        get => _text;
        private set => Set(ref _text, value);
    }

    public void Show(string text)
    {
        Text = text;
        _timer.Stop();
        _timer.Start();
    }

    /// <summary>How many copies have worked. A Copy button's check mark plays each time this goes up (Views/CopyLabel).</summary>
    public int Copies
    {
        get => _copies;
        private set => Set(ref _copies, value);
    }

    /// <summary>
    /// A copy's result, for every Copy button, so it changes in one place. One
    /// that worked plays the button's check mark, which also tells a screen
    /// reader "Copied". One that failed shows the words. The other choice was
    /// the word "Copied" beside the button for three seconds. That is
    /// Show(copied ? "Copied" : CouldntCopy) here, and beside each button a
    /// line of text bound to Text, as Copy log had.
    /// </summary>
    public void ShowCopied(bool copied)
    {
        if (copied)
        {
            Clear();
            Copies++;
        }
        else
            Show(CouldntCopy);
    }

    public void Clear()
    {
        _timer.Stop();
        Text = null;
    }
}
