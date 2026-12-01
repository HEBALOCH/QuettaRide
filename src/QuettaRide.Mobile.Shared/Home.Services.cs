using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

public partial class Home
{
    string vehicle = "Bike", service = "Ride";
    int rentalHours = 2;
    int? nearby;
    JsonArray? nearbyZones;

    string VehicleName(string type) => type switch
    {
        "Parcel" => L("Parcel","پارسل"),
        "CarBusiness" => L("Car – Business","بزنس کار"),
        "Cargo" => L("Cargo","کارگو"),
        "Car" => L("Car – Economic","کار"),
        "Rickshaw" => L("Rickshaw","رکشہ"),
        _ => L("Bike","موٹر سائیکل")
    };

    string ServiceName(string type) => type switch
    {
        "Rental" => L("Hourly rental","گھنٹوں کے لیے بکنگ"),
        "Parcel" => L("Parcel delivery","پارسل کی ترسیل"),
        "Shop" => L("Shopping","خریداری"),
        _ => L("Ride","سواری")
    };

    string ServiceSummary(JsonNode? q)
    {
        var type=q.Str("serviceType");
        var label=VehicleName(q.Str("vehicleType"))+" · "+ServiceName(type);
        return type=="Rental"?label+" · "+q.Num("rentalHours")+L(" hours"," گھنٹے"):label;
    }

    async Task<string?> SelectOption(string title, string[] keys, Func<string,string> label)
    {
        var labels=keys.Select(label).ToArray();
        var answer=await DisplayActionSheetAsync(title,L("Back","واپس"),null,labels);
        var index=Array.IndexOf(labels,answer);
        return index<0?null:keys[index];
    }

    bool FeatureOn(string name) => info["features"]?[name]?.GetValue<bool>() ?? true;

    async Task LoadAvailability()
    {
        nearby=null;
        nearbyZones=null;
        if(info["vehicleRates"]==null||pickup==null)return;
        var path=FormattableString.Invariant($"customer/availability?lat={pickup.Num("lat")}&lng={pickup.Num("lng")}&vehicleType={vehicle}");
        var result=await api.Call(path);
        nearby=(int)result.Num("available");
        nearbyZones=result["zones"] as JsonArray;
    }

    void ShowAvailability()
    {
        if(!nearby.HasValue)return;
        Section(L("Available nearby now","اس وقت قریب دستیاب"));
        if(nearby==0){Body.Add(Caption(L("No matching vehicles nearby right now.","اس وقت قریب مطلوبہ گاڑی دستیاب نہیں۔")));return;}
        var map=BookingMap.Create(DevelopmentMap,api.Address,pickup,null,zones:nearbyZones);
        SemanticProperties.SetDescription(map,nearby.Value+" "+L("available vehicles in nearby areas","قریبی علاقوں میں دستیاب گاڑیاں"));
        Body.Add(Panel(map,0));
        Body.Add(Caption(nearby.Value+" · "+L("Approximate locations by area","علاقے کے لحاظ سے تخمینی مقامات")));
    }
}
