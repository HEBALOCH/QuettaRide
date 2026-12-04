using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

public partial class Home
{
    string placesKey="";
    JsonObject savedPlaces=new();
    Location? recentDeviceFix;
    DateTimeOffset checkedDeviceFix;

    JsonNode? KnownDevicePoint()
    {
        if(recentDeviceFix is not { } fix || fix.Timestamp<DateTimeOffset.UtcNow.AddSeconds(-90) ||
            fix.Timestamp>DateTimeOffset.UtcNow.AddSeconds(10) || fix.Accuracy is not (>0 and <=100))return null;
        var point=Point(L("Device location","فون کا مقام"),fix.Latitude,fix.Longitude);
        point["accuracy"]=fix.Accuracy.Value;return point;
    }

    async Task RefreshKnownDevice()
    {
        if(RideClient.TestingBuild || DateTimeOffset.UtcNow-checkedDeviceFix<TimeSpan.FromMinutes(2))return;
        checkedDeviceFix=DateTimeOffset.UtcNow;
        try{
            var allowed=await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>()==PermissionStatus.Granted;
            gpsNeeded=!allowed;
            if(allowed)
                recentDeviceFix=await Geolocation.Default.GetLastKnownLocationAsync().WaitAsync(TimeSpan.FromSeconds(1));
            else recentDeviceFix=null;
        }catch(Exception){gpsNeeded=true;recentDeviceFix=null;}
    }

    async Task LoadSavedPlaces()
    {
        string account=profile.Str("phone");
        if(account.Length==0)return;
        string key="ride.places."+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(api.Address+"|"+account)));
        if(placesKey==key)return;
        placesKey=key;
        savedPlaces=new();
        try {
            var raw=await SecureStorage.GetAsync(key);
            if(placesKey==key && raw!=null && JsonNode.Parse(raw) is JsonObject data)savedPlaces=data;
        }catch(Exception){ /* Booking remains available when secure device storage is unavailable. */ }
    }

    async Task RememberPlace(string key, JsonNode place, int limit)
    {
        if (placesKey.Length == 0) return;
        var recent = new JsonArray { place.DeepClone() };
        if (savedPlaces[key] is JsonArray old)
            foreach (var item in old.OfType<JsonObject>())
                if (recent.Count < limit && (item.Num("lat") != place.Num("lat") || item.Num("lng") != place.Num("lng"))) recent.Add(item.DeepClone());
        savedPlaces[key] = recent;
        try { await SecureStorage.SetAsync(placesKey, savedPlaces.ToJsonString()); } catch (Exception) { }
    }

    Task RememberDestination(JsonNode place) => RememberPlace("recent", place, 5);
    Task RememberPickup(JsonNode place) => RememberPlace("pickups", place, 5);

    async Task SaveNamedPlace(JsonNode place)
    {
        if (placesKey.Length == 0) throw new InvalidOperationException(L("Sign in again to save places.", "مقام محفوظ کرنے کے لیے دوبارہ سائن ان کریں۔"));
        Start("save-place", L("Save this place", "یہ مقام محفوظ کریں"));
        Card(Stat(L("Selected place", "منتخب مقام"), place.Str("name")));
        async Task Store(string key)
        {
            var data = (JsonObject)savedPlaces.DeepClone();
            data[key] = place.DeepClone();
            await SecureStorage.SetAsync(placesKey, data.ToJsonString());
            savedPlaces = data;
            await Dashboard();
        }
        Button(L("Save as Home", "گھر محفوظ کریں"), () => Store("home"));
        Button(L("Save as Work", "دفتر محفوظ کریں"), () => Store("work"), true);
        Back();
    }

    Task SavedPlaces()
    {
        Start("saved",L("Saved places","محفوظ مقامات"));
        async Task Use(JsonNode place){destination=place.DeepClone();await RememberDestination(place);await Dashboard();}
        foreach(var (key,label) in new[]{("home",L("Home","گھر")),("work",L("Work","دفتر"))})
        {
            if(savedPlaces[key] is JsonObject saved)Link(label,saved.Str("name"),()=>Use(saved),"service_location");
            Link((savedPlaces[key]==null?L("Set ","مقرر کریں "):L("Change ","تبدیل کریں "))+label,"",
                ()=>Choose(false,onPick:async p=>{
                    var data=(JsonObject)savedPlaces.DeepClone();
                    data[key]=p.DeepClone();await SecureStorage.SetAsync(placesKey,data.ToJsonString());savedPlaces=data;
                    await SavedPlaces();
                },onBack:SavedPlaces));
        }
        if(savedPlaces["recent"] is JsonArray {Count:>0} recent)
        {
            Section(L("Recent destinations","حالیہ منزلیں"));
            foreach(var p in recent.OfType<JsonObject>())Link(p.Str("name"),"",()=>Use(p),"service_location");
            Button(L("Clear recent destinations","حالیہ منزلیں صاف کریں"),async ()=>{
                var data=(JsonObject)savedPlaces.DeepClone();data.Remove("recent");
                await SecureStorage.SetAsync(placesKey,data.ToJsonString());savedPlaces=data;await SavedPlaces();
            },true);
        }
        Back();return Task.CompletedTask;
    }

    async Task<string?> NearbyAddress(double lat,double lng)
    {
        try{
            var placemarks=await Geocoding.Default.GetPlacemarksAsync(lat,lng).WaitAsync(TimeSpan.FromSeconds(5));
            var first=placemarks?.FirstOrDefault();
            if(first==null)return null;
            var label=string.Join(", ",new[]{first.Thoroughfare,first.SubLocality,first.Locality}.Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct());
            return label.Length==0?null:label[..Math.Min(160,label.Length)];
        }catch(Exception){return null;}
    }
}
