namespace QuettaRide.Mobile;

internal static class PushRegistration
{
#if QR_FIREBASE
    private static string? registered;
    public static async Task Sync(string account)
    {
        var deviceToken=Preferences.Get("fcm.device","");
        if(deviceToken.Length==0)return;
        var identity=RideClient.Shared.Address+account+deviceToken;
        if(identity==registered)return;
        if(OperatingSystem.IsAndroidVersionAtLeast(33)&&!Preferences.Get("fcm.permissionAsked",false)){
            Preferences.Set("fcm.permissionAsked",true);
            await Permissions.RequestAsync<Permissions.PostNotifications>();
        }
        await RideClient.Shared.Call("device",new{token=deviceToken});
        registered=identity;
    }
    public static void Clear()=>registered=null;
#else
    public static Task Sync(string account)=>Task.CompletedTask;
    public static void Clear(){}
#endif
}

#if QR_FIREBASE
[Android.App.Service(Exported=false)]
[Android.App.IntentFilter(new[]{"com.google.firebase.MESSAGING_EVENT"})]
public sealed class RideMessagingService:Firebase.Messaging.FirebaseMessagingService
{
    public override void OnNewToken(string token){
        base.OnNewToken(token);
        Preferences.Set("fcm.device",token);
    }
}
#endif
