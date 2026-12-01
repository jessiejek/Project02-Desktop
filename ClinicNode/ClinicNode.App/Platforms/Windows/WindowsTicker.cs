//JJQR - AI (2026-12-01) - why: owner (Windows): Today -> Performance -> Today froze the app. MAUI 10.0.11's Windows ticker never reports IsRunning, so EVERY animation start
// (and every repeat) added one more per-frame callback. Thousands piled up while a page stayed open; leaving it removed them one by one on the screen thread (minutes to hours).
// Proof: live trace of the frozen app, 816 of 816 samples under AnimationManager.OnFire / End. This ticker hooks the frame event once and unhooks it once.
using Microsoft.Maui.Animations;
using Microsoft.UI.Xaml.Media;

namespace ClinicNode.App.WinUI;

public sealed class WindowsTicker : Ticker
{
    private bool _running;

    public override bool IsRunning => _running;

    public override void Start()
    {
        if (_running) return;
        _running = true;
        CompositionTarget.Rendering += OnFrame;
    }

    public override void Stop()
    {
        if (!_running) return;
        _running = false;
        CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object? sender, object? args) => Fire?.Invoke();
}
//JJQR - END
