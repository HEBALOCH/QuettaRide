"""Run the bonus approval and wallet-credit journey in a disposable local API."""
import datetime as dt
import os
import pathlib
import re
import secrets
import socket
import subprocess
import tempfile
import time
import uuid

import journey
from corporate import check_corporate
from operations import Forms, Operator


def check_bonuses(api, admin, customer, riders, route, location, poll):
    def progress():
        return api("partner/bonuses", token=riders[0])[1]

    assert progress() == {"program":None, "upcoming":None, "receipts":[]}
    today = dt.datetime.now(dt.timezone(dt.timedelta(hours=5))).date()
    monday = (today - dt.timedelta(days=today.weekday())).isoformat()
    fields = {"week":monday, "threshold":"1", "reward":"125.75"}
    admin.page("/admin/bonuses")
    admin.page("/admin/bonuses", fields, 302)
    admin.page("/admin/bonuses", fields, 409)
    index = admin.page("/admin/bonuses")
    url, = re.findall(r"href='(/admin/bonuses/[a-f0-9-]+)'", index)
    admin.page(url)
    admin.page(url+"/edit", {"threshold":"2","reward":"130"}, 302)
    assert progress()["program"]["requiredTrips"] == 2 and progress()["program"]["rewardPaisa"] == 13000
    admin.page(url+"/edit", fields, 302)
    assert progress()["program"] == {"week":monday,"requiredTrips":1,"rewardPaisa":12575,"completed":0,"posted":False}
    check_corporate(api,admin,customer,riders,route,location,poll)
    assert progress()["program"]["completed"] == 0
    api("partner/bonuses",token=customer,ok=(403,))
    for i in range(len(riders)):
        location(i)
    quote = api("customer/quotes",route,customer)[1]
    booking = {"quoteId":quote["id"],"operation":str(uuid.uuid4()),"note":""}
    trip = api("customer/book",booking,customer)[1]["id"]
    ride = "trips/" + trip
    offer = poll(lambda:api("partner/offers",token=riders[0])[1])[0]
    api("partner/offers/"+offer["id"],{"accept":True},riders[0])
    api(ride,{"action":"arrive"},riders[0])
    api(ride,{"action":"start","pin":api(ride,token=customer)[1]["pin"]},riders[0])
    api(ride,{"action":"complete"},riders[0])
    assert progress()["program"]["completed"] == 0
    api(ride,{"action":"cash","operation":trip,"amount":quote["fare"]-1},riders[0])
    assert progress()["program"]["completed"] == 0
    receipt_url = "/admin/trip/"+trip
    correction = Forms(admin.page(receipt_url)).fields(receipt_url+"/correct")
    admin.page(receipt_url+"/correct",dict(correction,after=quote["fare"],reason="Verified remaining balance"),302)
    assert progress()["program"]["completed"] == 1
    credit = Forms(admin.page(url)).fields(url+"/post")
    admin.page(url+"/post",{"partner":str(uuid.uuid4())},409)
    before = api("wallet",token=riders[0])[1]["available"]
    for _ in range(2):
        admin.page(url+"/post",{"partner":credit["partner"]},302)
    result = progress()
    assert result["program"]["posted"] and len(result["receipts"]) == 1 and result["receipts"][0]["amount"] == 12575
    assert api("wallet",token=riders[0])[1]["available"] == before + 12575
    admin.page(url+"/edit", {"threshold":"2","reward":"130"}, 409)
    assert api("partner/bonuses",token=riders[1])[1]["receipts"] == []
    next_monday = (dt.date.fromisoformat(monday) + dt.timedelta(days=7)).isoformat()
    admin.page("/admin/bonuses", dict(fields, week=next_monday, threshold="3"), 302)
    assert progress()["upcoming"] == {"week":next_monday,"requiredTrips":3,"rewardPaisa":12575}
    print("PASS: opt-in weekly program, PKR threshold, invoice and underpayment exclusions, partner progress, idempotent wallet award.")


def run():
    with socket.socket() as sock:
        sock.bind(("127.0.0.1",0))
        journey.PORT = sock.getsockname()[1]
    with tempfile.TemporaryDirectory(prefix="qr-bonus-") as data:
        env = dict(os.environ,ASPNETCORE_ENVIRONMENT="Development",Development__Simulation="true",
                   Development__UsePostgres="false",DataDirectory=data,ASPNETCORE_URLS=f"http://127.0.0.1:{journey.PORT}")
        password = "Qr!" + secrets.token_urlsafe(24)
        api_dir = journey.ROOT / "src/QuettaRide.Api"
        dll = pathlib.Path(os.environ.get("QR_TEST_API_DLL",str(journey.DLL))).resolve()
        with open(os.devnull,"wb") as log:
            subprocess.run(["dotnet",str(dll),"--bootstrap"],cwd=api_dir,env=dict(env,Bootstrap__User="bonus-test",
                Bootstrap__Password=password),check=True,timeout=45,stdout=log,stderr=log)
            server = subprocess.Popen(["dotnet",str(dll)],cwd=api_dir,env=env,stdout=log,stderr=log)
            try:
                for _ in range(100):
                    try:
                        if journey.api("info")[0]==200: break
                    except OSError: time.sleep(.2)
                else: raise RuntimeError("Disposable API did not become ready")
                admin = Operator(journey.send)
                admin.login("bonus-test",password)
                customer = journey.session("03000000001","Customer")
                riders = [journey.session(n,"Partner") for n in ("03000000002","03000000003")]
                places = journey.api("places?q=",token=customer)[1]
                def location(index):
                    journey.api("partner/location",{"lat":30.194+index*.001,"lng":67.002,"accuracy":8,
                        "observed":dt.datetime.now(dt.timezone.utc).isoformat()},riders[index])
                check_bonuses(journey.api,admin,customer,riders,dict(pickup=places[0],destination=places[1]),location,journey.poll)
            finally:
                server.terminate()
                server.wait(timeout=15)


if __name__=="__main__":
    run()
