namespace QuettaRide.Mobile;
public class MobileApp:Application
{
    public static MauiApp Build()=>MauiApp.CreateBuilder().UseMauiApp<MobileApp>().Build();
    protected override Window CreateWindow(IActivationState? state)=>new(new Home());
}