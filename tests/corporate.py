"""Exercise company approvals, explicit billing, completion and a monthly invoice."""
import csv
import datetime as dt
import io
import re
import uuid
from decimal import Decimal


def check_corporate(api, admin, customer, riders, route, location, poll):
    name = "Quetta Journey Logistics " + uuid.uuid4().hex[:6]
    admin.page("/admin/companies")
    admin.page("/admin/companies", {"name": name}, 302)
    listing = admin.page("/admin/companies")
    company, = re.findall(r"href='/admin/companies/([a-f0-9-]+)'>" + name, listing)
    url = "/admin/companies/" + company
    profile = api("me", token=customer)[1]
    quote = api("customer/quotes", route, customer)[1]
    booking = {"quoteId": quote["id"], "operation": str(uuid.uuid4()), "note": "", "companyId": company}
    api("customer/book", booking, customer, ok=(403,))
    admin.page(url)
    admin.page(url + "/members", {"phone": profile["phone"]}, 302)
    assert {"id": company, "name": name} in api("customer/companies", token=customer)[1]
    admin.page(url + "/status", {"approved": "false"}, 302)
    assert all(x["id"] != company for x in api("customer/companies", token=customer)[1])
    api("customer/book", booking, customer, ok=(403,))
    admin.page(url + "/status", {"approved": "true"}, 302)
    for i, rider in enumerate(riders):
        location(i)
        api("partner/online", {"online": True}, rider)
    trip = api("customer/book", booking, customer)[1]["id"]
    assert api("customer/book", booking, customer)[1]["id"] == trip
    api("customer/book", dict(booking, companyId=None), customer, ok=(409,))
    path = "trips/" + trip
    assert api(path, token=customer)[1]["payment"] == {
        "method":"Company", "companyName":name, "charged":False, "amount":None, "partnerNet":None}
    rider = riders[0]
    offer = poll(lambda: api("partner/offers", token=rider)[1])[0]
    api("partner/offers/" + offer["id"], {"accept":True}, rider)
    api(path, {"action":"arrive"}, rider)
    pin = api(path, token=customer)[1]["pin"]
    api(path, {"action":"start", "pin":pin}, rider)
    before = api("partner/earnings", token=rider)[1]
    for _ in range(2):
        api(path, {"action":"complete"}, rider)
    api(path, {"action":"cash", "amount":quote["fare"], "operation":trip}, rider, ok=(409,))
    for role in (customer, rider):
        receipt = api(path, token=role)[1]
        assert receipt["cash"] is None and receipt["payment"]["charged"]
        assert receipt["payment"]["amount"] == quote["fare"]
    after = api("partner/earnings", token=rider)[1]
    net = quote["fare"] - quote["commission"]
    assert after["companyNet"] - before["companyNet"] == net
    assert after["net"] - before["net"] == net
    assert after["held"] == before["held"] and after["due"] == before["due"]
    raw = receipt["completed"].rstrip("Z")
    if "." in raw:
        head, frac = raw.split(".", 1)
        raw = head + "." + "".join(ch for ch in frac if ch.isdigit())[:6]
    month = dt.datetime.fromisoformat(raw).replace(tzinfo=dt.timezone.utc)
    month = month.astimezone(dt.timezone(dt.timedelta(hours=5))).strftime("%Y-%m")
    rows = list(csv.DictReader(io.StringIO(admin.page(url + "/invoice.csv?month=" + month))))
    assert len(rows) == 2 and rows[0]["TripId"] == trip and rows[1]["CompletedPKT"] == "Total"
    assert Decimal(rows[0]["FarePKR"]) == Decimal(rows[1]["FarePKR"]) == Decimal(quote["fare"]) / 100
    admin.page(url + "/remove", {"customer": rows[0]["EmployeeId"]}, 302)
    assert all(x["id"] != company for x in api("customer/companies", token=customer)[1])
    assert len(list(csv.DictReader(io.StringIO(admin.page(url + "/invoice.csv?month=" + month))))) == 2
    print("PASS: company membership and approval, explicit billing, booking retries, earned fare, single monthly invoice charge, blocked cash.")
