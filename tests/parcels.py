"""Verify parcel handover, recipient privacy and COD accounting on a disposable API."""
import datetime as dt
import os
import pathlib
import subprocess
import sys
import tempfile
import uuid

import journey as j
from transport import TestHost


def run(folder, dll):
    env = dict(os.environ, ASPNETCORE_ENVIRONMENT="Development", Development__Simulation="true",
               Development__UsePostgres="false", DataDirectory=folder, Dispatch__OfferSeconds="75",
               Dispatch__PickupSeconds="90", Dispatch__SearchSeconds="90")
    proc = subprocess.Popen(["dotnet", str(dll)], cwd=j.ROOT, env=env, stdin=subprocess.PIPE,
                            stdout=subprocess.PIPE, stderr=sys.stderr, text=True, encoding="utf-8")
    j.host = TestHost(proc)
    try:
        assert j.api("info")[1]["development"]
        sender = j.session("03000000001", "Customer")
        rider = j.session("03000000002", "Partner")
        other = j.session("03000000003", "Partner")
        places = j.api("places?q=", token=sender)[1]
        route = dict(pickup=places[0], destination=places[1], serviceType="Parcel", vehicleType="Bike")
        parcel = dict(recipientName="Test recipient", recipientPhone="03155555555",
                      description="Sealed shirt", codPaisa=25000)
        quote = j.api("customer/quotes", route, sender)[1]
        booking = dict(quoteId=quote["id"], operation=str(uuid.uuid4()), note="Gate")
        for invalid in [None, dict(parcel, recipientPhone="invalid"), dict(parcel, codPaisa=-1),
                        dict(parcel, codPaisa=10_000_001), dict(parcel, description=" ")]:
            j.api("customer/book", dict(booking, parcel=invalid), sender, ok=(400,))
        normal_quote = j.api("customer/quotes", dict(route, serviceType="Ride"), sender)[1]
        j.api("customer/book", dict(booking, quoteId=normal_quote["id"], parcel=parcel), sender, ok=(400,))
        j.api("partner/location", dict(lat=30.1943, lng=67.0001, accuracy=8,
              observed=dt.datetime.now(dt.timezone.utc).isoformat()), rider)
        j.api("partner/online", {"online": True}, rider)
        booking["parcel"] = parcel
        trip = j.api("customer/book", booking, sender)[1]
        assert j.api("customer/book", booking, sender)[1] == trip
        j.api("customer/book", dict(booking, parcel=dict(parcel, codPaisa=0)), sender, ok=(409,))
        path = "trips/" + trip["id"]
        j.api(path, token=rider, ok=(404,))
        j.api(path, token=other, ok=(404,))
        offer = j.poll(lambda: j.api("partner/offers", token=rider)[1])[0]
        assert "recipientPhone" not in str(offer) and "deliveryCode" not in str(offer)
        j.api("partner/offers/" + offer["id"], {"accept": True}, rider)
        private = j.api(path, token=rider)[1]["parcel"]
        assert private["recipientPhone"] == "+923155555555" and private["deliveryCode"] is None
        j.api(path, {"action":"arrive"}, rider)
        j.api(path, {"action":"start", "pin":j.api(path, token=sender)[1]["pin"]}, rider)
        initial = j.api(path, token=sender)[1]["parcel"]["deliveryCode"]
        wrong = "000000" if initial != "000000" else "999999"
        confirm = dict(action="complete", deliveryCode=initial, codCollectedPaisa=parcel["codPaisa"])
        j.api(path, confirm, sender, ok=(409,))
        j.api(path, confirm, other, ok=(404,))
        j.api(path, {"action":"complete"}, rider, ok=(400,))
        j.api(path, dict(confirm, codCollectedPaisa=1), rider, ok=(400,))
        for _ in range(5):
            j.api(path, dict(confirm, deliveryCode=wrong), rider, ok=(400,))
        j.api(path, confirm, rider, ok=(409,))
        assert j.api(path, token=sender)[1]["state"] == "InProgress"
        j.api(path, {"action":"reset-delivery-code"}, rider, ok=(409,))
        j.api(path, {"action":"reset-delivery-code"}, sender)
        confirm["deliveryCode"] = j.api(path, token=sender)[1]["parcel"]["deliveryCode"]
        assert j.api(path, confirm, rider)[1]["state"] == "Completed"
        assert j.api(path, confirm, rider)[1]["state"] == "Completed"
        result = j.api(path, token=rider)[1]
        assert result["cash"] is None and result["parcel"]["collectedPaisa"] == parcel["codPaisa"]
        assert result["parcel"]["deliveredAt"] and not result["parcel"]["recipientPhone"]
        assert not j.api(path, token=sender)[1]["parcel"]["deliveryCode"]
        before = j.api("partner/earnings", token=rider)[1]
        assert before["goodsCollected"] == parcel["codPaisa"] and before["held"] == before["commission"] == before["net"] == 0
        cash = dict(action="cash", amount=quote["fare"], operation=str(uuid.uuid4()))
        j.api(path, dict(cash, amount=quote["fare"] + parcel["codPaisa"]), rider, ok=(400,))
        j.api(path, cash, rider)
        after = j.api("partner/earnings", token=rider)[1]
        assert after["goodsCollected"] == parcel["codPaisa"] and after["held"] == quote["fare"]
        assert after["net"] == quote["fare"] - quote["commission"]
        assert after["commission"] == after["due"] == quote["commission"]
        print("PASS parcel booking, private recipient contact, handover proof and lockout, duplicate completion, separate fare and COD")
    finally:
        proc.stdin.close()
        proc.wait(timeout=30)
        j.host = None


if __name__ == "__main__":
    dll = pathlib.Path(sys.argv[1]).resolve() if len(sys.argv)>1 else j.ROOT/"tests/QuettaRide.TestHost/bin/Debug/net10.0/QuettaRide.TestHost.dll"
    with tempfile.TemporaryDirectory(prefix="qr-parcel-") as directory:
        run(directory, dll)
