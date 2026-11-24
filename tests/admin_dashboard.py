"""Exercise delegated staff access and live service controls against an isolated API."""
from contextlib import closing, contextmanager
import pathlib
import subprocess
import sys
import re
import sqlite3
import tempfile
import uuid

import journey as j
import transport
from local_api import local_api
from operations import Forms, Operator


def check_switch_catalogue(admin):
    prefix = "/admin/features/"
    def switch_forms():
        return {path[len(prefix):]: fields for path, fields in Forms(admin.page("/admin/features")).forms
                if path.startswith(prefix)}

    initial = j.api("info")[1]["features"]
    assert len(initial) == 21 and all(initial.values())
    for enabled in (False, True):
        forms = switch_forms()
        assert forms.keys() == initial.keys()
        for code, fields in forms.items():
            assert fields["enabled"] == str(enabled).lower()
            admin.page(prefix + code, fields, 302)
        assert j.api("info")[1]["features"] == dict.fromkeys(initial, enabled)
    first = admin.page("/admin/activity?q=Updated+service+switch")
    second = admin.page("/admin/activity?q=Updated+service+switch&page=1")
    assert "rel=next" in first and "rel=prev" in second


def check_vehicle_rates(owner, limited, customer, route):
    action = "/admin/settings/rates/Car"
    rental = dict(pickup=route["pickup"], vehicleType="Car", serviceType="Rental", rentalHours=2)
    initial_rates = {r["vehicleType"]: r for r in j.api("info")[1]["vehicleRates"]}
    old_quote = j.api("customer/quotes", rental, customer)[1]
    form = Forms(owner.page("/admin/settings")).fields(action)
    update = dict(form, percent="175.25", hourly="620.50", reason="Revised car tariff")
    limited.page(action, update, 302)
    assert Forms(owner.page("/admin/settings")).fields(action)["version"] == form["version"]
    owner.page(action, dict(update, hourly="10.001"), 400)
    owner.page(action, dict(update, percent="1001"), 400)
    owner.page(action, update, 302)
    owner.page(action, update, 409)
    rates = {r["vehicleType"]: r for r in j.api("info")[1]["vehicleRates"]}
    assert rates["Bike"] == initial_rates["Bike"] and rates["Rickshaw"] == initial_rates["Rickshaw"]
    assert rates["Car"]["hourlyRatePaisa"] == 62050 and rates["Car"]["fareMultiplierBps"] == 17525
    assert j.api("customer/quotes", rental, customer)[1]["fare"] == 124100
    ride = j.api("customer/quotes", dict(route, vehicleType="Car"), customer)[1]
    assert ride["fareDetails"]["vehicleMultiplierBps"] == 17525
    booked = j.api("customer/book", {"operation":uuid.uuid4().hex, "quoteId":old_quote["id"]}, customer)[1]
    snapshot = j.api("trips/"+booked["id"], token=customer)[1]["quote"]
    assert snapshot["fare"] == old_quote["fare"] and snapshot["hourlyRatePaisa"] == old_quote["hourlyRatePaisa"]
    current = Forms(owner.page("/admin/settings")).fields(action)
    owner.page(action, dict(current, hourly="0", reason="Pause car rentals"), 302)
    j.api("customer/quotes", rental, customer, ok=(422,))
    j.api("customer/quotes", dict(route, vehicleType="Car"), customer)
    assert "Published vehicle rates" in owner.page("/admin/activity?q=Revised+car+tariff")


@contextmanager
def in_process_api(folder):
    import sqlite3
    env=transport.local_environment(ASPNETCORE_ENVIRONMENT="Development",Development__Simulation="true",DataDirectory=folder,
                                    StaffLogin__PasswordOnlyUsername="test-operator")
    password="Qr!"+uuid.uuid4().hex
    with open(pathlib.Path(folder)/"host.log","wb") as log:
        subprocess.run([transport.apphost(j.DLL),"--bootstrap"],cwd=j.ROOT/"src/QuettaRide.Api",
                       env=dict(env,Bootstrap__User="test-operator",Bootstrap__Password=password),
                       stdout=log,stderr=log,check=True,timeout=60)
        host=j.ROOT/"tests/QuettaRide.TestHost/bin"/j.CONFIGURATION/"net10.0/QuettaRide.TestHost.dll"
        process=subprocess.Popen([transport.apphost(host)],cwd=j.ROOT,env=env,stdin=subprocess.PIPE,
                                 stdout=subprocess.PIPE,stderr=log,text=True,encoding="utf-8")
        j.host=transport.TestHost(process)
        try:
            admin=Operator(j.send)
            db_path = pathlib.Path(folder) / "development.db"
            with sqlite3.connect(db_path) as db:
                db.execute("UPDATE AspNetUsers SET TwoFactorEnabled=1 WHERE UserName='test-operator'")
            db.close()
            assert "name=code" not in admin.page("/admin/login")
            assert "Sign-in failed" in admin.page("/admin/login", {"user": "test-operator", "password": "incorrect"})
            admin.login("test-operator",password)
            peer_password = "Qr!" + uuid.uuid4().hex
            admin.page("/admin/access/new", {"name":"mfa-peer", "password":peer_password, "grant.riders":"on"}, 302)
            with sqlite3.connect(db_path) as db:
                db.execute("UPDATE AspNetUsers SET TwoFactorEnabled=1 WHERE UserName='mfa-peer'")
            db.close()
            peer = Operator(j.send)
            peer.page("/admin/login")
            challenge = peer.page("/admin/login", {"user":"mfa-peer", "password":peer_password})
            assert "name=code" in challenge and "qr.ops" not in peer.cookies
            yield admin
        finally:
            j.host=None
            process.stdin.close()
            process.wait(timeout=30)


def check_support_backlog(owner, folder):
    case_id, booking_id = uuid.uuid4(), uuid.uuid4()
    rows = [(case_id, booking_id, "Earlier open incident", "Open", "2026-01-01")]
    rows.extend((uuid.uuid4(), uuid.uuid4(), "Archived support fixture", "Resolved", "2026-01-02")
                for _ in range(80))
    with closing(sqlite3.connect(pathlib.Path(folder)/"development.db")) as db:
        db.executemany("INSERT INTO Ticket (Id, AccountId, TripId, Message, Status, AssignedTo, Created) "
                       "VALUES (?, ?, ?, ?, ?, '', ?)",
                       [(str(i).upper(), str(uuid.uuid4()).upper(), str(t).upper(), m, s, d)
                        for i,t,m,s,d in rows])
        db.commit()
    first = owner.page("/admin/support")
    assert "Earlier open incident" in first and "rel=next" in first
    archived = owner.page("/admin/support?q=Archived&page=2")
    assert archived.count("Archived support fixture") == 20 and "rel=prev" in archived
    for identifier in (case_id, booking_id):
        case = owner.page("/admin/support?q="+str(identifier))
        fields = Forms(case).fields("/admin/support")
        assert fields["id"].lower() == str(case_id)
    owner.page("/admin/support", dict(fields, status="Resolved", note="Verified backlog resolution"), 302)
    assert "Verified backlog resolution" in owner.page("/admin/support?q="+str(case_id))


def main():
    server=in_process_api if "--in-process" in sys.argv else local_api
    with tempfile.TemporaryDirectory() as folder, server(folder) as owner:
        password = "Qr!" + uuid.uuid4().hex
        owner.page("/admin/access/new")
        owner.page("/admin/access/new", {"name": "fleet-manager", "password": password, "grant.riders": "on"}, 302)
        directory = owner.page("/admin/access")
        fleet_row = re.search(r"<tr><td><a [^>]*>fleet-manager</a>.*?</tr>", directory)[0]
        assert "1 assigned" in fleet_row and "Rider approvals" in fleet_row and "Wallet transfers" not in fleet_row
        assert "No matching accounts" in owner.page("/admin/access?q=unmatched-record")
        edit = re.search(r"href='(/admin/access/[^']+)'>fleet-manager", directory)[1]
        staff = Operator(j.send)
        home = staff.login("fleet-manager", password)
        assert "/admin/riders" in home and "/admin/finance" not in home and "/admin/access" not in home
        staff.page("/admin/riders")
        for route in ("/admin/features", "/admin/access", "/admin/activity", "/admin/operations", "/admin/settings", "/admin/finance", "/admin/dispatch"):
            staff.page(route, expected=302)
        assert "Back to overview" in staff.page("/admin/access-denied",expected=403)
        staff.page("/admin/access/new", {"name":"forbidden","password":password},302)
        staff.page("/admin/features/Ride",{"enabled":"false","version":"0"},302)
        assert "forbidden" not in owner.page("/admin/access")
        original = Forms(owner.page(edit)).fields(edit)
        def change(code, enabled=True):
            version = Forms(owner.page(edit)).fields(edit)["version"]
            fields = {"version":version,"reason":"Coverage change","grant."+code:"on"}
            if enabled:
                fields["enabled"]="on"
            owner.page(edit,fields,302)
        change("features")
        staff.page("/admin/riders", expected=302)
        staff.login("fleet-manager",password)
        staff.page("/admin/riders",expected=302)
        owner.page(edit, {"version":original["version"], "reason":"Stale change"},409)
        action="/admin/features/Ride"
        form=Forms(staff.page("/admin/features")).fields(action)
        customer=j.session("03000000001","Customer")
        _, places=j.api("places?q=",token=customer)
        route={"pickup":places[0],"destination":places[1]}
        _, quote=j.api("customer/quotes",route,customer)
        staff.page(action, form,302)
        staff.page(action, form,409)
        assert not j.api("info")[1]["features"]["Ride"]
        off=Forms(staff.page("/admin/features?state=off"))
        assert [path for path,_ in off.forms if path.startswith("/admin/features/")]==[action]
        j.api("customer/quotes",route,customer,ok=(409,))
        j.api("customer/ride-searches",{"quoteId":quote["id"],"operation":uuid.uuid4().hex},customer,ok=(409,))
        j.api("customer/book",{"quoteId":quote["id"],"operation":uuid.uuid4().hex},customer,ok=(409,))
        on=Forms(staff.page("/admin/features")).fields(action)
        staff.page(action,on,302)
        j.api("customer/quotes",route,customer)
        assert "No paused services" in staff.page("/admin/features?state=off")
        check_vehicle_rates(owner,staff,customer,route)
        change("support",enabled=False)
        staff.page("/admin/features",expected=302)
        denied=Operator(j.send)
        denied.page("/admin/login")
        denied.page("/admin/login",{"user":"fleet-manager","password":password})
        denied.page("/admin",expected=302)
        assert "Changed administrator access" in owner.page("/admin")
        history=owner.page("/admin/activity?q=Coverage")
        assert "Changed administrator access" in history and "Updated service switch" not in history
        assert "No activity found" in owner.page("/admin/activity?q=unmatched-record")
        action="/admin/operations"
        fields=Forms(owner.page(action)).fields(action)
        contact=dict(fields,phone="+12025550109",hours="Test hours",whatsapp="+12025550108",
                     jazzcash="JazzCash test instructions",easypaisa="Easypaisa test instructions",bank="Bank test instructions")
        owner.page(action,dict(contact,whatsapp="invalid"),400)
        owner.page(action,contact,302)
        public=j.api("info")[1]
        assert public["supportPhone"]==contact["phone"] and public["supportWhatsApp"]==contact["whatsapp"]
        assert public["paymentChannels"]=={"jazzCash":contact["jazzcash"],"easypaisa":contact["easypaisa"],"bank":contact["bank"]}
        check_switch_catalogue(owner)
        check_support_backlog(owner,folder)
    print("PASS: permission summaries, revocation, 21 switches, vehicle prices, quote preservation and audit history.")


if __name__=="__main__":
    main()

