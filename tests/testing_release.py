"""Exercise the two APK roles against the isolated device-testing API."""
import datetime
import hashlib
import hmac
from decimal import Decimal, ROUND_CEILING
import json
import os
import secrets
import sys
import time
import urllib.error
import urllib.request
import uuid

base = sys.argv[1].rstrip("/")
assert base in ("http://127.0.0.1:5291", "https://ride.sarpadi.com")
headers = {"Content-Type": "application/json"}
if base.startswith("http://"):
    headers.update({"Host": "ride.sarpadi.com", "X-Forwarded-Proto": "https"})

def request(path, data=None, token=None, expected=200):
    req = urllib.request.Request(base + path, headers=dict(headers),
                                 data=None if data is None else json.dumps(data).encode())
    if token:
        req.add_header("Authorization", "Bearer " + token)
    try:
        response = urllib.request.urlopen(req, timeout=20)
    except urllib.error.HTTPError as exc:
        response = exc
    with response:
        if (expected is None and not 200 <= response.status < 300) or (expected is not None and response.status != expected):
            raise RuntimeError(f"{path}: expected {expected}, got {response.status}")
        payload = response.read()
        return json.loads(payload) if 200 <= response.status < 300 and payload else None

def api(path, data=None, token=None):
    return request("/testing/api/" + path, data, token, expected=None)

for attempt in range(45):
    try:
        if api("info")["development"] is True:
            break
    except (OSError, RuntimeError):
        if attempt == 44:
            raise
    time.sleep(2)
assert request("/api/info")["development"] is False
request("/api/testing/device", {"role": "Customer", "secret": secrets.token_hex(32)}, expected=404)
request("/testing/admin/login", expected=404)
request("/testing/api/auth/request", {"role": "Customer", "phone": "03000000001"}, expected=400)

def login(role, invite):
    proof = {"role": role, "secret": secrets.token_hex(32), "invite": invite}
    session = api("testing/device", proof)
    again = api("testing/device", proof)
    assert session["accountId"] == again["accountId"]
    request("/testing/api/testing/device", dict(proof, secret=secrets.token_hex(32)), expected=403)
    return again["accessToken"]

request("/testing/api/testing/device", {"role": "Partner", "secret": secrets.token_hex(32), "invite": "invalid"}, expected=403)
request("/testing/api/testing/device", {"role": "Partner", "secret": secrets.token_hex(32), "invite": os.environ["QR_TEST_CUSTOMER_INVITE"]}, expected=403)
owner_customer = os.environ["QR_TEST_CUSTOMER_INVITE"]
owner_rider = os.environ["QR_TEST_RIDER_INVITE"]
login("Customer", owner_customer)
login("Partner", owner_rider)

with urllib.request.urlopen(urllib.request.Request(base + "/test", headers=headers)) as page:
    html = page.read().decode()
    for name in ("Customer", "Rider"):
        assert f'/downloads/QuettaRide-{name}-Test.apk' in html
    assert owner_customer not in html and owner_rider not in html

key = b"".join(hashlib.sha256(code.encode()).digest() for code in (owner_customer, owner_rider))
share = hmac.digest(key, b"QuettaRide/pilot-share/v1", "sha256").hex()
guest_request = {"share": share, "browser": secrets.token_hex(12)}
request("/api/testing/guest", guest_request, expected=404)
request("/testing/api/testing/guest", dict(guest_request, share="0"*64), expected=403)
first = api("testing/guest", guest_request)
assert first == api("testing/guest", guest_request)
friend = api("testing/guest", dict(guest_request, browser=secrets.token_hex(12)))
assert len({first["customer"], first["rider"], friend["customer"], friend["rider"]}) == 4
request("/testing/api/testing/device", {"role": "Partner", "secret": secrets.token_hex(32), "invite": first["customer"]}, expected=403)
customer = login("Customer", first["customer"])
rider = login("Partner", friend["rider"])
places = api("places?q=", token=customer)
station = next(p for p in places if p["name"] == "Quetta Railway Station")
market = next(p for p in places if p["name"] == "Liaquat Bazaar")
api("partner/location", dict(lat=station["lat"], lng=station["lng"], accuracy=6,
    observed=datetime.datetime.now(datetime.timezone.utc).isoformat()), rider)
api("partner/online", {"online": True}, rider)
try:
    quote = api("customer/quotes", {"pickup": station, "destination": market}, customer)
    details = quote["fareDetails"]
    step = details["roundingPaisa"]
    def rounded(value):
        return int((value / step).to_integral_value(rounding=ROUND_CEILING)) * step
    charge = Decimal(details["basePaisa"]) + Decimal(details["perKmPaisa"]) * quote["metres"] / 1000 + Decimal(details["perMinutePaisa"]) * quote["seconds"] / 60
    metered = rounded(max(Decimal(details["minimumPaisa"]), charge))
    assert details["meteredFarePaisa"] == metered
    assert quote["fare"] == rounded(Decimal(metered) * details["vehicleMultiplierBps"] / 10000)
    ride = api("customer/ride-searches", {"quoteId": quote["id"], "operation": str(uuid.uuid4()), "note": "Testing release"}, customer)["id"]
    for attempt in range(40):
        offer = next((o for o in api("partner/offers", token=rider) if o["tripId"] == ride), None)
        if offer:
            break
        time.sleep(1)
    assert offer, "Test rider did not receive the matching request"
    api("partner/offers/" + offer["id"], {"accept": True}, rider)
    selection = "customer/ride-searches/" + ride
    bids = api(selection + "/offers", token=customer)["offers"]
    assert any(b["offerId"] == offer["id"] for b in bids)
    api(selection + "/select", {"offerId": offer["id"]}, customer)
    path = "trips/" + ride
    api(path, {"action": "arrive"}, rider)
    pin = api(path, token=customer)["pin"]
    api(path, {"action": "start", "pin": pin}, rider)
    api(path, {"action": "complete"}, rider)
    cash = {"action": "cash", "amount": quote["fare"], "operation": str(uuid.uuid4())}
    for wrong in (quote["fare"] - 100, quote["fare"] + 100):
        request("/testing/api/" + path, dict(cash, amount=wrong), rider, expected=400)
    api(path, cash, rider)
    api(path, cash, rider)
    receipt = api(path, token=customer)
    assert receipt["state"] == "Completed" and receipt["cash"]["collected"] == quote["fare"]
    assert receipt["quote"]["fareDetails"] == details
    assert receipt["cash"]["commission"] == quote["commission"]
    print(f"Verified booking and receipt PKR {quote['fare']/100:.2f}, commission PKR {quote['commission']/100:.2f}.")
    print("PASS device sign-in, production isolation, fare quote, booking, rider response, customer selection, trip PIN, completed ride and simulated cash receipt.")
finally:
    api("partner/online", {"online": False}, rider)
