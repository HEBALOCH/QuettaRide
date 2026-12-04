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
        "CarBusiness" => L("Car-AC","کار اے سی"),
        "Cargo" => L("Cargo","کارگو"),
        "Car" => L("Car-Eco","کار اکو"),
        "Rickshaw" => L("Rickshaw","رکشہ"),
        _ => L("Bike","بائیک")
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

    List<string> CustomerVehicleTypes()
    {
        var rates = info["vehicleRates"]?.AsArray().OfType<JsonNode>().Select(r => r.Str("vehicleType")).ToHashSet() ?? [];
        var types = new List<string>();
        if (FeatureOn("Ride"))
            types.AddRange(new[] { "Bike", "Rickshaw", "Car", "CarBusiness", "Cargo" }.Where(type => rates.Contains(type) && VehicleEnabled(type)));
        if (FeatureOn("Parcel") && rates.Contains("Bike") && VehicleEnabled("Bike")) types.Add("Parcel");
        return types;
    }

    bool VehicleEnabled(string type)
    {
        var flag = info["features"]?[type];
        return flag == null || flag.GetValue<bool>();
    }

    List<string> VehicleChoices()
    {
        var bookable = CustomerVehicleTypes();
        var shown = new List<string>();
        if (FeatureOn("Ride"))
        {
            foreach (var type in new[] { "Bike", "Rickshaw", "Car", "CarBusiness" })
                if (bookable.Contains(type) || VehicleEnabled(type)) shown.Add(type);
            if (bookable.Contains("Cargo") && !shown.Contains("Cargo")) shown.Add("Cargo");
        }
        if (bookable.Contains("Parcel")) shown.Add("Parcel");
        return shown;
    }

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
