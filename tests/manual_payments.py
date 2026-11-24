"""Exercise manual ride payment and commission against a disposable API."""
import datetime as dt
import json
import struct
import tempfile
import uuid
import zlib
from urllib.parse import urlencode

import journey as j
from local_api import local_api


def check(admin):
    customer = j.session("03000000001", "Customer")
    rider = j.session("03000000002", "Partner")
    receiving = "+923001234567"
    rider_number = "+923002345678"
    j.api("partner/receiving", {"jazzCash": rider_number, "easypaisa": rider_number}, rider, ok=(204,))
    assert j.api("partner/commission", token=rider)[1]["limit"] == 200_000

    def policy(mode, limit="2000", jazzcash=True):
        fields = {
            "mode": mode, "limit": limit, "jazzcash": receiving, "easypaisa": receiving,
            "riderEasypaisa": "on"
        }
        if jazzcash:
            fields["riderJazzCash"] = "on"
        admin.page("/admin/commission/settings", fields, 302)

    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))

    slip_image = (b"\x89PNG\r\n\x1a\n"
        + chunk(b"IHDR", struct.pack(">IIBBBBB", 1, 1, 8, 2, 0, 0, 0))
        + chunk(b"IDAT", zlib.compress(b"\x00\x10\x20\x30"))
        + chunk(b"IEND", b""))

    def slip(mode, amount, reference, method="JazzCash"):
        path = "/api/partner/commission/slip?" + urlencode(dict(
            method=method, mode=mode, amount=amount, reference=reference, receiver=receiving))
        status, body, _ = j.send(path, slip_image, {"Authorization": "Bearer " + rider, "Content-Type": "image/png"})
        assert status == 200, (status, body)
        return json.loads(body)["id"]

    def review(id, decision):
        url = "/admin/commission/review/" + id
        assert admin.page("/admin/commission/slip/" + id)
        admin.page(url, {"decision": decision, "verified": "on", "reason": "Receipt mismatch"}, 302)

    j.api("partner/location", {"lat": 30.1942, "lng": 67.002, "accuracy": 6,
        "observed": dt.datetime.now(dt.timezone.utc).isoformat()}, rider, ok=(204,))
    j.api("partner/online", {"online": True}, rider, ok=(204,))

    def book(method):
        quote = j.api("customer/quotes", {
            "pickup": {"name": "Station entrance", "lat": 30.194, "lng": 67.002},
            "destination": {"name": "Destination gate", "lat": 30.201, "lng": 67.018},
            "vehicleType": "Bike", "serviceType": "Ride"
        }, customer)[1]
        trip = j.api("customer/book", {"quoteId": quote["id"], "operation": str(uuid.uuid4()),
            "paymentChoice": method, "note": ""}, customer)[1]
        return "trips/" + trip["id"], quote

    def assigned(path):
        offer = j.poll(lambda: next((o for o in j.api("partner/offers", token=rider)[1]
            if path.endswith(o["tripId"])), None))
        assert j.api("partner/offers/" + offer["id"], {"accept": True}, rider)[1]["state"] == "Assigned"

    def pay(path, quote, method):
        assert j.api(path, token=customer)[1]["manualPayment"]["receiver"] is None
        j.api(path, {"action": "arrive"}, rider)
        pin = j.api(path, token=customer)[1]["pin"]
        j.api(path, {"action": "start", "pin": pin}, rider)
        assert j.api(path, token=customer)[1]["manualPayment"]["receiver"] is None
        j.api(path, {"action": "request-payment"}, rider)
        payment = j.api(path, token=customer)[1]["manualPayment"]
        assert payment == {"method": method, "ready": True, "receiver": "" if method == "Cash" else rider_number}
        j.api(path, {"action": "complete"}, rider, ok=(409,))
        request = {"action": "confirm-payment", "amount": quote["fare"], "operation": str(uuid.uuid4())}
        j.api(path, request, customer, ok=(409,))
        j.api(path, dict(request, amount=quote["fare"] + 1), rider, ok=(400,))
        j.api(path, request, rider)
        j.api(path, request, rider)
        view = j.api(path, token=customer)[1]
        assert view["state"] == "Completed" and view["cash"]["collected"] == quote["fare"]
        assert view["manualPayment"]["receiver"] is None

    policy("Before")
    rejected = slip("Before", 20_000, "Rejected-slip")
    review(rejected, "Rejected")
    transfer = slip("Before", 20_000, "Prepaid-slip")
    assert slip("Before", 20_000, "PREPAID-SLIP") == transfer
    assert j.api("partner/commission", token=rider)[1]["credit"] == 0
    path, quote = book("JazzCash")
    # The active search starts receiving offers only after approval makes the rider eligible.
    assert j.api("partner/offers", token=rider)[1] == []
    review(transfer, "Approved")
    review(transfer, "Approved")
    assigned(path)
    policy("After", "1", jazzcash=False)
    assert j.api("info")[1]["manualRideMethods"] == ["Cash", "Easypaisa"]
    pay(path, quote, "JazzCash")
    account = j.api("partner/commission", token=rider)[1]
    assert account["credit"] == 20_000 - quote["commission"] and account["due"] == 0

    path, quote = book("Cash")
    assigned(path)
    pay(path, quote, "Cash")
    assert j.api("partner/commission", token=rider)[1]["due"] == quote["commission"]
    assert j.api("me", token=rider)[1]["commissionBlocked"]
    j.api("partner/online", {"online": True}, rider, ok=(409,))
    next_ride, _ = book("Easypaisa")
    assert not any(next_ride.endswith(offer["tripId"]) for offer in j.api("partner/offers", token=rider)[1])
    repayment = slip("After", quote["commission"], "Dues-slip", "Easypaisa")
    review(repayment, "Approved")
    assert j.api("partner/commission", token=rider)[1]["due"] == 0
    assert not j.api("me", token=rider)[1]["commissionBlocked"]
    assert j.api("partner/online", {"online": True}, rider, ok=(204,))[0] == 204
    assigned(next_ride)
    j.api(next_ride, {"action": "cancel", "reason": "End of test scenario"}, customer)
    print("PASS manual slips, duplicate review, prepaid deduction, direct fare, dues limit and reinstatement", flush=True)


if __name__ == "__main__":
    with tempfile.TemporaryDirectory(prefix="qr-manual-") as folder:
        with local_api(folder) as operator:
            check(operator)
