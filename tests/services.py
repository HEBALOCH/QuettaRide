"""Exercise vehicle matching and hourly rental fares against a disposable API/database."""
import base64
import datetime as dt
import os
from pathlib import Path
import socket
import subprocess
import sys
import tempfile
import time
import uuid

import journey as j
from operations import Forms, Operator
from transport import TestHost


def verify(host_dll, folder):
    password = "Qr!" + uuid.uuid4().hex
    env = dict(os.environ, ASPNETCORE_ENVIRONMENT="Development", Development__Simulation="true",
               Development__UsePostgres="false", DataDirectory=str(folder),
               ServicePricing__Car__FareMultiplierBps="20000", ServicePricing__Car__HourlyRatePaisa="62000",
               Dispatch__OfferSeconds="90", Dispatch__SearchSeconds="150")
    with (folder / "service-test.log").open("wb") as log:
        subprocess.run(["dotnet", str(host_dll.with_name("QuettaRide.Api.dll")), "--bootstrap"],
                       cwd=j.ROOT/"src/QuettaRide.Api", env=dict(env, Bootstrap__User="vehicle-review", Bootstrap__Password=password),
                       stdout=log, stderr=log, check=True, timeout=90)
        if "--http" in sys.argv:
            with socket.socket() as sock:
                sock.bind(("127.0.0.1",0))
                j.PORT = sock.getsockname()[1]
            env["ASPNETCORE_URLS"] = f"http://127.0.0.1:{j.PORT}"
            proc = subprocess.Popen(["dotnet",str(host_dll.with_name("QuettaRide.Api.dll"))],cwd=j.ROOT/"src/QuettaRide.Api",
                                    env=env,stdout=log,stderr=log)
        else:
            proc = subprocess.Popen(["dotnet", str(host_dll)], cwd=j.ROOT, env=env, stdin=subprocess.PIPE,
                                    stdout=subprocess.PIPE, stderr=log, text=True, encoding="utf-8")
            j.host = TestHost(proc)
        try:
            if not j.host:
                for attempt in range(120):
                    if proc.poll() is not None:
                        raise AssertionError("Vehicle test API stopped during startup")
                    try:
                        if j.send("/health/ready")[0] == 200:
                            break
                    except OSError:
                        pass
                    time.sleep(.25)
                else:
                    raise AssertionError("Vehicle test API did not become ready")
            info = {r["vehicleType"]:r for r in j.api("info")[1]["vehicleRates"]}
            assert set(info) == {"Bike", "Car", "Rickshaw", "Cargo"}
            assert info["Car"]["exampleRates"] is False and info["Bike"]["exampleRates"] is True
            assert info["Cargo"]["fareMultiplierBps"] == 22000 and info["Cargo"]["hourlyRatePaisa"] == 90000
            buyer = j.session("03000000001", "Customer")
            bike = j.session("03000000002", "Partner")
            car = j.session("03000000003", "Partner")
            admin = Operator(j.send)
            admin.login("vehicle-review", password)
            pickup, drop, *_ = j.api("places?q=", token=buyer)[1]
            route = dict(pickup=pickup, destination=drop)

            def quote(**fields):
                return j.api("customer/quotes", dict(route, **fields), buyer)[1]

            base = quote()
            assert base["serviceType"] == "Ride" and base["vehicleType"] == "Bike"
            assert quote(vehicleType="Car")["fare"] == 2 * base["fare"]
            assert base["fare"] < quote(vehicleType="Rickshaw")["fare"] < 2 * base["fare"]
            for values, status in [(dict(vehicleType="Plane"),400),(dict(serviceType="Other"),400),
                    (dict(serviceType="Rental",rentalHours=1),422),(dict(serviceType="Rental",rentalHours=11),422),
                    (dict(rentalHours=3),422),(dict(serviceType="Parcel",vehicleType="Car"),422)]:
                j.api("customer/quotes", dict(route, **values), buyer, ok=(status,))
            assert quote(serviceType="Rental",vehicleType="Rickshaw",rentalHours=10)["fare"] == 10*info["Rickshaw"]["hourlyRatePaisa"]
            j.api("me", {"name":"QA Car", "vehicleType":"Car", "plate":"QA-123"}, car)
            assert j.api("me",token=car)[1]["approved"] is False
            registration = Forms(admin.page("/admin/riders?q=QA%20Car")).fields("/admin/review")["id"]
            wrong = Forms(admin.page("/admin/riders?q=Demo%20Rider%20A")).fields("/admin/review")["id"]
            admin.page("/admin/review", dict(id=registration,decision="Approve",reason="Incomplete paperwork"),409)
            image = base64.b64decode("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGMQUDAAAACkAGE0Zn1yAAAAAElFTkSuQmCC")
            for kind in ("identity","licence","bike"):
                status, body, _ = j.send("/api/partner/documents/"+kind,image,
                    {"Authorization":"Bearer "+car,"Content-Type":"application/octet-stream"})
                assert status == 200, (kind, status, body)
            admin.page("/admin/review", dict(id=registration,decision="Approve",reason="Verified current vehicle"),302)
            for token in (bike,car):
                j.api("partner/location",dict(lat=pickup["lat"],lng=pickup["lng"],accuracy=6,
                      observed=dt.datetime.now(dt.timezone.utc).isoformat()),token)
                j.api("partner/online",{"online":True},token)
            url = f'customer/availability?lat={pickup["lat"]}&lng={pickup["lng"]}&vehicleType='
            for vehicle, expected in (("Bike",1),("Car",1),("Rickshaw",0)):
                availability = j.api(url+vehicle, token=buyer)[1]
                assert availability["available"] == expected == sum(z["count"] for z in availability["zones"])
                for zone in availability["zones"]:
                    assert set(zone) == {"lat","lng","count"}
                    assert zone["lat"] == round(pickup["lat"],2) and zone["lng"] == round(pickup["lng"],2)

            rental = j.api("customer/quotes",dict(pickup=pickup, serviceType="Rental", vehicleType="Car", rentalHours=2),buyer)[1]
            assert rental["fare"] == 124000 and rental["destination"] == pickup["name"]
            order = dict(quoteId=rental["id"],operation=str(uuid.uuid4()),note="Meet at station")
            j.api("customer/book",dict(order,offeredFarePaisa=rental["fare"]+500),buyer,ok=(400,))
            trip = j.api("customer/book",order,buyer)[1]["id"]
            assert j.api("customer/book",order,buyer)[1]["id"] == trip
            offer = j.poll(lambda:j.api("partner/offers",token=car)[1],seconds=35)[0]
            assert offer["vehicleType"] == "Car" and offer["rentalHours"] == 2
            assert not j.api("partner/offers",token=bike)[1]
            page = admin.page("/admin/trip/"+trip)
            assert "Car" in page and "Rental" in page
            admin.page("/admin/trip/"+trip+"/offer",dict(rider=wrong,reason="Wrong vehicle"),409)
            j.api("partner/offers/"+offer["id"],{"accept":True},car)
            assert j.api(url+"Car", token=buyer)[1]["available"] == 0
            j.api("me", {"name":"QA Car","vehicleType":"Bike"}, car, ok=(409,))
            soon = dt.datetime.now(dt.timezone(dt.timedelta(hours=5))) + dt.timedelta(minutes=30)
            schedule = dict(series=str(uuid.uuid4()), rider=registration, pickup="Station",destination="University",
                            first=soon.date().isoformat(),last=soon.date().isoformat(),time=soon.strftime("%H:%M"),
                            repeat="Once",duration=30,capacity=2,fare="120")
            admin.page("/admin/commutes",schedule,409)
            path = "trips/"+trip
            j.api(path,dict(action="arrive"),car)
            j.api(path,dict(action="start",pin=j.api(path, token=buyer)[1]["pin"]),car)
            j.api(path,dict(action="complete"),car)
            j.api(path,dict(action="cash",amount=124000,operation="rental-cash"),car)
            receipt = j.api(path,token=buyer)[1]
            assert receipt["quote"]["hourlyRatePaisa"] == 62000 and receipt["cash"]["expected"] == 124000
            assert j.api("history",token=buyer)[1][0]["serviceType"] == "Rental"
            admin.page("/admin/commutes",schedule,302)
            departure = j.api("customer/commutes",token=buyer)[1][0]["id"]
            j.api("me", {"name":"QA Car","vehicleType":"Bike"},car,ok=(409,))
            j.api("customer/commutes/"+departure+"/reserve",{"series":False},buyer)
            admin.page("/admin/review",dict(id=registration,decision="Suspend",reason="Review required"),302)
            j.api("customer/commutes/"+departure+"/reserve",{"series":False},buyer,ok=(409,))
            j.api("partner/commutes/"+departure+"/manifest",token=car,ok=(403,))
            j.api("customer/commutes/"+departure+"/cancel",{"series":False},buyer)
            admin.page("/admin/commutes/"+departure+"/cancel",dict(scope="This departure",reason="Cancelled for review"),302)
            j.api("me", {"name":"QA Car","vehicleType":"Rickshaw"}, car)
            admin.page("/admin/review",dict(id=registration,decision="Approve",reason="Old paperwork"),409)
        finally:
            if proc.stdin:
                proc.stdin.close()
            else:
                proc.terminate()
            try:
                proc.wait(timeout=20)
            except subprocess.TimeoutExpired:
                proc.terminate()
                proc.wait(timeout=10)
            j.host = None


if __name__ == "__main__":
    default = j.ROOT/"tests/QuettaRide.TestHost/bin/Debug/net10.0/QuettaRide.TestHost.dll"
    with tempfile.TemporaryDirectory(prefix="qr-services-") as temp:
        verify(Path(os.environ.get("QR_TESTHOST_DLL", default)).resolve(),Path(temp))
    print("PASS vehicle fares, hourly bookings, approval, live availability, automatic/manual matching, receipt and history")
