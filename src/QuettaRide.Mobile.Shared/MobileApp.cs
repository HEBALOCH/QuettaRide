namespace QuettaRide.Mobile;
public class MobileApp:Application
{
    public static MauiApp Build()
    {
        RideAudio.Configure();
        return MauiApp.CreateBuilder().UseMauiApp<MobileApp>().Build();
    }

    protected override Window CreateWindow(IActivationState? state)
    {
        var window = new Window(new Home());
        window.Activated += (_, _) => RideAudio.Activate();
        window.Deactivated += (_, _) => RideAudio.Deactivate();
        window.Stopped += (_, _) => RideAudio.Release();
        window.Destroying += (_, _) => RideAudio.Release();
        return window;
    }
}
