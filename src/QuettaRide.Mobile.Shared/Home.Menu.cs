using System.Text.Json.Nodes;
namespace QuettaRide.Mobile;
public partial class Home
{
    void OpenMenu(object? sender,EventArgs _)
    {
        MenuItems.Clear();MenuItems.Add(Copy(profile.Str("name"),23,true));
        void Item(string title,Func<Task> act){MenuItems.Add(ActionButton(title,async()=>{Drawer.IsVisible=false;await act();},true));}
        Item(L("Home","گھر"),()=>Dashboard());Item(L("Bookings","بکنگ"),History);
        Item(L("Wallet","والیٹ"),WalletHome);Item(L("Account","اکاؤنٹ"),Account);
        if(!Partner)Item(L("Saved places","محفوظ مقامات"),SavedPlaces);
        Item(L("Contact us","ہم سے رابطہ کریں"),ContactUs);
        Item(L("Notification settings","اطلاع کی ترتیبات"),()=>{
            var intent=new Android.Content.Intent(Android.Provider.Settings.ActionAppNotificationSettings);
            intent.PutExtra(Android.Provider.Settings.ExtraAppPackage,Android.App.Application.Context.PackageName);
            Platform.CurrentActivity?.StartActivity(intent);return Task.CompletedTask;
        });
        Item(L("Close menu","مینو بند کریں"),()=>Task.CompletedTask);
        Drawer.IsVisible=true;
    }
    void CloseMenu(object? sender,TappedEventArgs _)=>Drawer.IsVisible=false;
    readonly Queue<string> seenNotices=[];
    string alertTrip="",alertKind="";
    int alertGeneration;
    async Task OnLiveNotice(string id,string kind,string tripId)
    {
        if(!visible || !api.LoggedIn)return;
        if(id.Length>0){
            if(seenNotices.Contains(id))return;
            seenNotices.Enqueue(id);if(seenNotices.Count>180)seenNotices.Dequeue();
        }
        string message=kind switch{
            "Offer"=>L("New ride request","سواری کی نئی درخواست"),"FareChanged"=>L("Fare offer updated","کرایے کی پیشکش تبدیل ہوگئی"),
            "Assigned"=>L("Ride confirmed","سواری کی تصدیق ہوگئی"),"ProposalReceived" or "ResponseAccepted"=>L("Rider accepted the offer","رائیڈر نے پیشکش قبول کر لی"),
            "OfferDeclined" or "ResponseDeclined" or "ProposalWithdrawn"=>L("Rider declined or withdrew","رائیڈر نے پیشکش واپس لے لی"),
            "RideMessage"=>L("New ride message","سفر کا نیا پیغام"),"Cancelled"=>L("Ride cancelled","سواری منسوخ ہوگئی"),_=>""};
        int revision=message.Length==0?alertGeneration:++alertGeneration;
        await Poll();
        if(message.Length==0 || revision!=alertGeneration || !visible || !api.LoggedIn || kind=="RideMessage" && screen=="chat" && chatId==tripId)return;
        if(Partner && (kind is "Offer" or "FareChanged")){
            try{
                var rows=screen=="home"&&!busy?offers:await api.Call("partner/offers");
                var list=rows.AsArray();var match=list.FirstOrDefault(x=>x.Str("tripId")==tripId);
                if(match!=null)message+=" · "+match.Str("customerName")+"\n"+match.Str("pickup")+" → "+match.Str("destination")+" · "+match.Money("fare");
                if(list.Count>1)message+=" ("+list.Count+")";
            }catch(HttpRequestException){}
        }
        if(revision!=alertGeneration || !visible || !api.LoggedIn)return;
        alertKind=kind;alertTrip=tripId;RideAlert.Text=message;RideAlert.IsVisible=true;
        await Task.Delay(6000);if(revision==alertGeneration)RideAlert.IsVisible=false;
    }
    async void OpenAlert(object? sender,EventArgs e)
    {
        RideAlert.IsVisible=false;
        if(alertKind=="RideMessage" && alertTrip.Length>0)await Run(()=>OpenChat(alertTrip));
        else await Run(()=>Dashboard());
    }
}
