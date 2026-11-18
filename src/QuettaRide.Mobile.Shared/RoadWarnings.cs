using System.Text.Json;

namespace QuettaRide.Mobile;

internal static class RoadWarnings
{
    static readonly JsonSerializerOptions Json=JsonSerializerOptions.Web;
    static readonly SemaphoreSlim Sync=new(1);
    static ClosedZone[] zones=[];
    static DateTime nextFetch;
    static string source="";
    public static async Task<ClosedZone[]> Load()
    {
        await Sync.WaitAsync();
        try {
            var address=RideClient.Shared.Address;
            var key="closures."+address;
            if(source!=address){
                source=address;nextFetch=DateTime.MinValue;
                try{zones=JsonSerializer.Deserialize<ClosedZone[]>(Preferences.Get(key,"[]"),Json)??[];}
                catch(JsonException){zones=[];}
            }
            if(DateTime.UtcNow>=nextFetch){
                nextFetch=DateTime.UtcNow.AddSeconds(30);
                try{
                    var json=(await RideClient.Shared.Call("map-restrictions")).ToJsonString();
                    var latest=JsonSerializer.Deserialize<ClosedZone[]>(json,Json);
                    if(latest!=null){zones=latest;Preferences.Set(key,json);}
                }catch(Exception){nextFetch=DateTime.UtcNow.AddSeconds(10);}
            }
            return zones;
        }finally{Sync.Release();}
    }

#if PARTNER
    static Guid? current;
    static bool inside;
    static DateTime lastBeep;
    public static string Message { get; private set; }="";
    public static event Action? Changed;
    public static async Task Check(Location pos)
    {
        if(pos.Accuracy is null or >100 || pos.Timestamp<DateTimeOffset.UtcNow.AddMinutes(-2))return;
        var (zone,entered)=ZoneGeometry.RiderWarning(await Load(),pos.Latitude,pos.Longitude,current);
        if(current==zone?.Id && inside==entered)return;
        current=zone?.Id;inside=entered;
        bool ur=Preferences.Get("urdu",false);
        Message=zone==null?"":zone.Name+"\n"+(entered
            ?(ur?"آپ ممنوعہ علاقے میں ہیں۔ محفوظ راستہ اختیار کریں۔":"Restricted area. Leave by a safe route.")
            :(ur?"آگے ممنوعہ علاقہ ہے۔ داخل نہ ہوں۔":"Restricted area nearby. Do not enter."));
        if(zone!=null && DateTime.UtcNow-lastBeep>TimeSpan.FromSeconds(entered?3:20)){
            lastBeep=DateTime.UtcNow;
            try{
                var tone=new Android.Media.ToneGenerator(Android.Media.Stream.Notification,70);
                tone.StartTone(Android.Media.Tone.PropBeep,300);
                _=ReleaseTone(tone);
            }catch(Exception){ /* Visual warning remains available on silent devices. */ }
        }
        MainThread.BeginInvokeOnMainThread(()=>Changed?.Invoke());
    }
    static async Task ReleaseTone(Android.Media.ToneGenerator tone)
    {
        await Task.Delay(400);tone.Release();tone.Dispose();
    }
    public static void Clear()
    {
        current=null;inside=false;Message="";MainThread.BeginInvokeOnMainThread(()=>Changed?.Invoke());
    }
#endif
}
