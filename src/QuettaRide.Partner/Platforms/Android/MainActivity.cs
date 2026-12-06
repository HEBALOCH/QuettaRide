using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;
namespace QuettaRide.Mobile;
[Activity(Theme="@style/Maui.SplashTheme",MainLauncher=true,Exported=true,LaunchMode=LaunchMode.SingleTop,WindowSoftInputMode=SoftInput.AdjustResize,ConfigurationChanges=ConfigChanges.ScreenSize|ConfigChanges.Orientation|ConfigChanges.UiMode|ConfigChanges.ScreenLayout|ConfigChanges.SmallestScreenSize|ConfigChanges.Density)]
public class MainActivity:MauiAppCompatActivity {}
[Application]
public class MainApplication(nint handle,Android.Runtime.JniHandleOwnership ownership):MauiApplication(handle,ownership)
{protected override MauiApp CreateMauiApp()=>MobileApp.Build();}
