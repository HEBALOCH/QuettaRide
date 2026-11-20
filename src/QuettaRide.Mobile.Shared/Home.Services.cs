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
        "Car" => L("Car","کار"),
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

    string[] BookingServices()
    {
        var rates = info["vehicleRates"]?.AsArray().OfType<JsonNode>().ToList() ?? [];
        return new[] { "Ride", "Rental", "Parcel" }.Where(s => FeatureOn(s) && (s switch
        {
            "Rental" => rates.Any(r => r.Num("hourlyRatePaisa") > 0),
            "Parcel" => rates.Any(r => r.Str("vehicleType") == "Bike"),
            _ => rates.Count > 0
        })).ToArray();
    }

    void BookingOptions()
    {
        var rates=info["vehicleRates"]?.AsArray().OfType<JsonNode>().ToArray()??[];
        if(rates.Length==0)return;
        var active=rates.Where(r=>service!="Rental"||r.Num("hourlyRatePaisa")>0).ToList();
        if(service=="Parcel")vehicle="Bike";
        else if(!active.Any(x=>x.Str("vehicleType")==vehicle))vehicle=active.FirstOrDefault()?.Str("vehicleType")??"Bike";
        Link(L("Service","سروس"),ServiceName(service),async ()=>
        {
            var choices=BookingServices();
            var selected=await SelectOption(L("Choose a service","سروس منتخب کریں"),choices,ServiceName);
            if(selected==null)return;
            service=selected;
            await Dashboard();
        });
        if (service != "Parcel")
            VehiclePicker(active.Select(rate => rate.Str("vehicleType")));
        if(service=="Rental")
        {
            var rate=active.FirstOrDefault(r=>r.Str("vehicleType")==vehicle);
            Link(L("Rental duration","بکنگ کا دورانیہ"),rentalHours+L(" hours"," گھنٹے"),async ()=>
            {
                var selected=await SelectOption(L("Choose hours","گھنٹے منتخب کریں"),Enumerable.Range(2,9).Select(n=>n.ToString()).ToArray(),n=>n+L(" hours"," گھنٹے"));
                if(selected!=null){rentalHours=int.Parse(selected);await Dashboard();}
            });
            if(rate!=null)
                Body.Add(Caption(rate.Money("hourlyRatePaisa")+L(" per hour"," فی گھنٹہ")+
                    (rate["exampleRates"]?.GetValue<bool>()==true?L(" · development rate"," · آزمائشی کرایہ"):"")));
        }
    }

    void MoreBookingServices()
    {
        Link(L("Scheduled commutes","مقررہ سفر"),L("Reserve a seat for one or more dates","ایک یا زیادہ تاریخوں کے لیے نشست محفوظ کریں"),()=>CommuteHome(), "service_calendar");
        if (info["vehicleRates"]?.AsArray().Count is not > 0) return;
        if(FeatureOn("Batch") && FeatureOn("Parcel") && FeatureOn("Bike") && service=="Parcel")
            Link(L("Bulk deliveries","متعدد ڈیلیوریاں"), L("Save recipients and dispatch each parcel","وصول کنندگان محفوظ کریں اور ہر پارسل الگ بھیجیں"),BatchHome, "service_parcel");
        if(FeatureOn("Shop") && FeatureOn("Bike")) Link(L("Shop from local stores","مقامی دکانوں سے خریداری"),L("Browse items and order delivery","اشیا دیکھیں اور ترسیل کا آرڈر دیں"),ShopHome, "service_shop");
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
